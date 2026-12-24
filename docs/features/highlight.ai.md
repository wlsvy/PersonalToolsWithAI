# 핵심 문장 형광펜 — 구현 (AI용)

사람용 문서: [highlight.md](highlight.md)

## 파일

| 파일 | 역할 |
|---|---|
| `mytools/features/highlight/highlight.js` | 주입 스크립트(모듈 아님, 최상위 `var`·함수만). `hlKey(line)`, `hlFind(flat, lines)`, `hlPaint(lines)`, `hlClear()`, `hlToast(text, ms)`. 자동 실행 없음 |
| `mytools/features/highlight/highlight.test.mjs` | `vm`으로 읽어 `hlKey`·`hlFind` 검사, `bold.js`의 `boldHighlights` 검사 |
| `mytools/features/highlight/bold.js` | 모듈. `boldHighlights(md, lines)`: 본문 Markdown 전문에 형광펜 부분 `**` |
| `mytools/background.js` | `MENUS.highlight` → `toggleHighlight(tab)`; `MENUS['highlight-copy']` → `boldHighlights(clipMarkdown)` → `copyText` |
| `mytools/manifest.json` | `commands.highlight` 기본 `Alt+Shift+K`, `commands.highlight-copy` 기본 `Alt+Shift+Y` |
| `native-host/clip_host.mjs` | `action: 'highlight'` → `ask(agent, 'highlight.md', markdown)` |
| `native-host/prompts/highlight.md` | 원문 그대로 한 줄에 한 문장, 3~5개. RSS 데스크톱(`rss/desktop/Highlight.cs`)과 같은 프롬프트 |

## 구현

- `toggleHighlight`: highlight.js 주입 → `hlClear()`가 true(칠해져 있었음)면 끝. 아니면 `storage.session`의 `hl:<url>` → 없으면 `hlToast(…, 0)` → `clipMarkdown` + `stripLinkTitles`/`stripCitations`(요약과 같은 입력) → `sendNativeMessage('com.personaltools.clip', { action: 'highlight', markdown: '# 제목\n\n…', agent })` → 결과 저장 → `hlPaint(lines)` → 칠한 곳 수 토스트. 실패는 토스트로 알린다.
- `hlPaint`: `document.body` 텍스트 노드(`script`·`style`·`noscript`·`textarea`·토스트 제외)의 공백 아닌 글자를 이어 붙인 `flat`과 글자별 (노드, 오프셋) 표 → `hlFind` 위치를 `Range`로 → `CSS.highlights.set('mytools-hl', new Highlight(...))`. `::highlight(mytools-hl)` 스타일은 `<style id="mytools-hl-style">`로 한 번 넣는다. DOM 텍스트는 건드리지 않는다.
- `hlKey`: 이미지·링크 표기(`[t](u)` → t), 백슬래시 이스케이프, `**`·`__`·`` ` ``·`*`, 줄 앞 목록·인용·제목 기호, 앞뒤 따옴표, 모든 공백 제거. 8자 미만은 건너뛴다. 같은 문장이 여러 번 나오면 전부 칠한다.
- 복사(`highlight-copy`): 칠해져 있고(`CSS.highlights.has`) `hl:<url>`이 있으면 `clipMarkdown` 전문 → `boldHighlights(md, lines)`(`features/highlight/bold.js`): Markdown 표기(이스케이프, `*`·`_`·`` ` ``, `[`, `](url)`, 이미지)를 건너뛴 보이는 글자로 `hlFind`와 같은 공백 무시 매칭 → 구간 병합 → 빈 줄에서 나눔 → `**` 삽입(안쪽 공백은 밖으로).
