# Markdown rendering (AI)

요약: [rendering.md](rendering.md)

Stage 6, E24 test version (2026-12-15). User asked to put it in directly as a test ("테스트로 넣어줘"); no syntax highlighting inside code blocks (user: skip if it needs a highlighter). Next steps planned in plan.ai.md stage 6: conceal + anti-conceal on the caret line, link conceal, highlight/underline (`==…==`, `<u>…</u>`, open questions in chat 2026-12-15: colors, syntax, keys).

## Layers
| file | role |
|---|---|
| `core/MarkdownSyntax.cs` | `Parse(text) -> IReadOnlyList<MdLine>`; `MdLine(Spans, InCode, Guides)`, `MdSpan(Start, Length, MdStyle, Level)` line-relative. Styles: HeadingMarker/Heading (level), Bold, Italic, BoldItalic, Marker, InlineCode, CodeFence, CodeBlock, ListMarker (depth = guide count). `IndentUnit(lines)` = smallest leading-space count > 1, default 2, max 8. `Guides(line, unit)` = char index of each full indent level (tab = one level); whitespace-only → none. |
| `core.tests/MarkdownSyntaxTests.cs` | headings, emphasis + markers, snake_case / `2 * 3` not styled, code spans (incl. ``` ``a`b`` ```), list depth, fences (no inline inside), indent unit + guides. |
| `desktop/MarkdownRendering.cs` | `MarkdownModel` (cache by `TextDocument.Version`, whole reparse — `shortcut:` comment), `MarkdownColorizer : DocumentColorizingTransformer` (`SetFontRenderingEmSize`, `SetTypeface`, `SetForegroundBrush`, `SetBackgroundBrush`; revealed `HeadingMarker` uses `Heading` brush scaled by `MarkerAlpha`), `MarkdownConcealer : VisualLineElementGenerator` (off-caret `HeadingMarker` collapses to uniform `"  "` so all heading levels align cleanly beside the left bar), `MarkdownBackground : IBackgroundRenderer` (KnownLayer.Background: single-tone `Heading` left vertical pill bar graded by level width/alpha/inset + left-to-right fading bottom rule on H1/H2 only (E34), full-width code band, 1px guides at `VisualLine.GetVisualPosition(column)`). |
| `desktop/ProbeWindow.Markdown.cs` | wiring; enabled = `_markdownOn && IsMarkdown(_current)`; palette "마크다운 꾸밈 끄기/켜기"; redraw on theme change. |
| `ProbeWindow.axaml` | resources `MdHeading`, `MdCode`, `MdCodeBg`, `MdGuide`, `MdBold` (red; Bold + BoldItalic foreground), `Heading` (single-tone accent shared by heading indicator bars, links, list markers, and current-row selection) (Light/Dark). |

## E25 link conceal (user 2026-12-15: caret line shows the source)
- core: `LinkRe` `(?<!!)\[text\](url | <url>)( "title")?`; spans `LinkHidden` ("[" and "](…)") + `LinkText`. Hidden parts are claimed (no emphasis/code inside); the title stays free (emphasis inside works). Runs after code spans, before emphasis.
- desktop: `MarkdownConcealer : VisualLineElementGenerator` replaces each `LinkHidden` span with `ConcealedElement` = `FormattedTextElement("​", length)` (empty text throws in AvaloniaEdit 12). Skipped on revealed lines: `MarkdownModel.Revealed(line)` = caret line or a line under `TextArea.Selection`. Redraw: caret line change → `TextView.Redraw(oldLine)` + `(newLine)`; `SelectionChanged` → full redraw.
- `LinkText` = `Heading` + underline; `LinkHidden` on revealed lines = `Muted`.
- Hop: `VimEngine.IsHidden` (`Func<int,bool>`, new) removes targets; host passes `MarkdownModel.IsConcealed(document, offset)`. Test: `VimEngineTests.HopSkipsHiddenOffsets`.
- Risk: if a font draws U+200B with width, a thin gap shows where the URL was (check by eye).

## Tables
- `core/MarkdownTable.cs`: `Find(text, syntax)` → one `TableRow?` per line (Header / Delimiter / Body, Cells, Aligns, First/Last 0-based). Header needs `|`, next line a delimiter row (`:?-+:?` cells, `|` present) with the same cell count; body = following lines containing `|` until a blank/non-pipe line; never inside `InCode`. `\|` is a literal pipe. Tests: `MarkdownTableTests`.
- `desktop/MarkdownTableRendering.cs` `MarkdownTableGenerator` (inserted at index 0 of `ElementGenerators`): one `InlineObjectElement(line.Length, control)` per table line while `MarkdownModel.RevealedRange(First+1, Last+1)` is false. Column widths measured from `TextBlock`s over the whole table, cached per (version, view width, font); scaled down to the view width (min 48px) with wrapping. Delimiter line = 2px rule. Control `IsHitTestVisible=false` so clicks land on the text view.
- Reveal is per table: `ProbeWindow.Markdown.cs` redraws first..last lines of the old/new table when the caret enters/leaves; `view.SizeChanged` redraws when tables exist.
- Not verified by eye on either OS (build + parser tests only).

## Rules
- Inline order: code spans claim their range first, then `***`, `**`, `*`/`_`; a later match overlapping a claimed range is dropped (no nesting). `_` needs non-word neighbours; emphasis needs non-space just inside the delimiters.
- Heading needs `#{1,6}` then space/tab or end of line, at column 0.
- List marker `[-*+]` or `\d{1,9}[.)]` followed by space/tab.
- Fence `` ``` `` or `~~~` (after leading spaces) opens; the same 3 chars close; fence lines = CodeFence, inner lines = CodeBlock; `InCode` true for all of them.

## Verify
`dotnet test editor/core.tests`, `dotnet build editor/desktop`; open scratchpad `markdown-test.md` (headings 1–4, emphasis, snake_case, nested lists, fenced code). macOS only.
