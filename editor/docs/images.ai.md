# Image panel (AI)

요약: [images.md](images.md)

Request E23 (2026-12-15). Answers (2026-12-15): MemoryCap **15**, DiskCap **100**, FlushInterval **5 min**, **no leader key** (palette + icon menu only), disk dir **kept across runs** (no delete on exit). User decisions: web images first; separate right-side panel instead of inline rendering (AvaloniaEdit has no virtual lines, sticky column jumps); default right pane = images instead of the debug log; vertical list, not a grid; center the image whose link line is nearest the caret; count-capped cache with periodic flush.

Status: implemented 2026-12-15. Deviations from the plan below: `Settings.LogVisible` was dropped (no migration; old value ignored, right pane defaults to images); decode = full size unless wider than `DecodeWidth` 1000 px, then `Bitmap.DecodeToWidth` (no per-panel-width decode); flush trims memory/disk only on the 5-min timer (a file with more than 15 images can exceed the memory cap until then, since shown images are never evicted). Test file used: scratchpad `images-test.md` (PNG, large JPEG, broken URL, WebP, fenced link).

## Files
| file | role |
|---|---|
| `core/MarkdownImages.cs` | `public sealed record ImageLink(int Line, string Url, string Alt);` `static IReadOnlyList<ImageLink> Find(string text)` — `![alt](url)` and `![alt](url "title")`, `<url>` form, 1-based line, skips fenced code blocks (```` ``` ```` / `~~~`) and inline code spans. Only `http`/`https` kept for now (filter in the caller, so local paths can be added later). `static int Nearest(IReadOnlyList<ImageLink>, int caretLine)` — index of min `|Line - caretLine|`, tie → the one above; -1 when empty. |
| `core.tests/MarkdownImagesTests.cs` | alt/title/angle-bracket forms, several per line, code fence + inline code skipped, reference-style `![a][id]` ignored, Nearest ties/empty. |
| `desktop/ImageCache.cs` | download + disk + memory cache (below). |
| `desktop/ProbeWindow.Images.cs` | panel build, refresh, caret follow. |
| `ProbeWindow.axaml` | `ImagePanel` DockPanel in column 4 next to `LogPanel` (same column, one visible). |

## ImageCache
- Disk dir: `Path.Combine(Path.GetTempPath(), "editor-images")`; file = `SHA256(url)` hex (no extension; decode sniffs). Write via temp + `File.Move(overwrite)`.
- Download: one static `HttpClient` (timeout 15 s, `User-Agent: editor-desktop`, no cookies), `SemaphoreSlim(4)`, reject non-`image/*` content type, cap 20 MB (read with a counting stream → abort). In-flight dedupe: `Dictionary<string, Task<Bitmap?>>`.
- Decode: `Bitmap.DecodeToWidth(stream, targetWidth)` where targetWidth = panel width × render scaling, max 1600; on `Task.Run`. Failure → `null` + reason string for the row.
- Memory: LRU `Dictionary<url, (Bitmap, DateTime LastUsed)>`, cap **MemoryCap** (default 30, open question). Evicted bitmaps are `Dispose()`d only when not shown (panel holds a set of shown URLs).
- Disk cap **DiskCap** (default 200) by `LastAccessTime`/our own touch.
- Flush: `DispatcherTimer` every **FlushInterval** (default 5 min): trim memory to cap (LRU, skip shown), trim disk to cap (oldest first). Exit (`Closed`): delete the dir or keep it (open question 4).
- Caps/interval are constants in one place (`ImageCache.Options` record) so a later settings.json entry can override them — do not add the setting now.

## Panel
- Column 4 holds `LogPanel` and `ImagePanel`; `Settings.RightPanel` string `"images" | "log" | "none"` replaces `LogVisible` (read old `LogVisible == false` → `"none"` once; default `"images"`). `ToggleLog` becomes `ShowRightPanel(kind)`; palette: "이미지 패널", "디버그 로그 창", "오른쪽 칸 닫기"; leader `i` toggles images↔log if the user agrees (open question 3; no clash with hop W/w/l/P or `e`).
- Layout: `TextBlock.paneTitle` "Images" + muted count; `ScrollViewer` → `StackPanel` (vertical, Spacing 14, Margin 12). Row = `Border` (CornerRadius 6, padding 6, `.current` → `Heading` 2px left bar + light fill) containing `Image` (`Stretch=Uniform`, MaxWidth = panel width − 24, MaxHeight 480) or a placeholder (loading spinner text "불러오는 중…" / error text), plus caption `alt · 줄 N` (muted 11). Tapping a row moves the caret to that line (`Editor.CaretOffset = line start`, `BringCaretToView`) — small, keeps the panel useful.
- Refresh: on `ShowBuffer` and on `Document.Changed` debounced 400 ms → `MarkdownImages.Find(Document.Text)` (only for `.md`/`.markdown`; others → "이미지 링크가 없어요"). Rebuild rows only if the link list changed (compare `Line,Url` sequence); start fetches for new URLs.
- Caret follow: `Editor.TextArea.Caret.PositionChanged` debounced 120 ms → `Nearest(links, caret line)` → mark `.current`, then center: `offset = row.Bounds.Y + row.Bounds.Height/2 − viewport.Height/2`, clamp, `ScrollViewer.Offset = new Vector(0, offset)`. Recenter again when that row's image finishes loading (height changed).
- Panel hidden → no downloads started (lazy); showing it triggers a refresh.

## Cross-OS
`Path.GetTempPath()` (macOS `$TMPDIR`, Windows `%TEMP%`), `Path.Combine`; no P/Invoke. Avalonia/Skia decodes PNG/JPEG/GIF(first frame)/BMP/WebP on both OS (WebP to verify).

## Verify
- `dotnet test editor/core.tests` (MarkdownImagesTests), `dotnet build editor/desktop` 0 warnings.
- macOS run: md with 5+ web images → vertical list, caret moves → nearest centered; broken URL row shows error; restart after cap test → disk trimmed. Windows untested.

## Not doing
Inline rendering, local files, `![[…]]`, SVG, animated GIF, zoom/save/copy, HTML `<img>` tags.
