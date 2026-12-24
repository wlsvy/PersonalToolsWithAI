# 본문 Markdown 복사 — 구현 (AI용)

사람용 문서: [clip-markdown.md](clip-markdown.md)

## 파일

| 파일 | 역할 |
|---|---|
| `mytools/features/clip-markdown/clip-markdown.js` | `export async function clipMarkdown(tabId)` → Markdown 문자열, 못 찾으면 `''`. `appendMarkdown(prev, md)` → 이어 붙이기 결과 문자열입니다 |
| `mytools/features/clip-markdown/extract.js` | 페이지에 주입되는 `extractMarkdown()` |
| `mytools/features/clip-markdown/pdf.js` | `pdfMarkdown(url, title)` (`globalThis.pdfMarkdown`으로도 노출), `pdfToMarkdown(data, title)`, 순수 함수 `pageText(items)` |
| `mytools/features/clip-markdown/vendor/pdf.min.mjs`, `pdf.worker.min.mjs`, `cmaps/` | pdfjs-dist 6.5.438 (일반 빌드, Apache-2.0). cmaps는 한국어(`KSC*`, `UniKS-*`, `Adobe-Korea1-*`)만 |
| `mytools/features/clip-markdown/vendor/Readability.js` | Mozilla Readability (본문 판별) |
| `mytools/features/clip-markdown/vendor/turndown.js` | HTML → Markdown |
| `mytools/popup/popup.js` | `#clip` / `#clip-append` 버튼 → `clip(append)` → `navigator.clipboard.readText/writeText` |
| `mytools/background.js` | `MENUS.clip` / `MENUS['clip-append']` → `copyText(text, { append })` (offscreen 경유). `MENUS.clip`은 `contexts: ['all', 'tab']`: 탭 우클릭이면 `tab` = 우클릭한 탭 |
| `mytools/offscreen/offscreen.{html,js}` | `{ type: 'copy', text }` → `execCommand('copy')`, `{ type: 'paste' }` → `execCommand('paste')` 결과 반환 |

## 추출 흐름

1. `clipMarkdown(tabId)`: `target = { tabId, allFrames: true }`
   - `executeScript({ files: [Readability, turndown, extract] })`로 세 파일을 모든 프레임에 주입.
   - `executeScript({ func: () => extractMarkdown() })` → 프레임별 결과 중 **가장 긴 것**을 반환.
   - allFrames 이유: 네이버 블로그처럼 본문이 iframe 안에 있는 페이지.
2. `extractMarkdown()` (페이지 컨텍스트)
   - `document.cloneNode(true)` — Readability가 넘겨받은 DOM을 직접 고치므로 복제본에서.
   - lazy-load 이미지: `data-src` / `data-lazy-src` / `data-original`을 `src`로.
   - 광고 제거는 좁게: `iframe, ins.adsbygoogle, [id^="google_ads"], [id^="div-gpt-ad"], [class*="sponsor"], [class*="advert"]`. `[class*="ad"]`처럼 넓히면 header/shadow까지 지워진다.
   - `new Readability(doc).parse()` → null이면 `''`.
   - `TurndownService({ headingStyle: 'atx', codeBlockStyle: 'fenced' })` → `# ${title}\n\n${markdown}`.
   - 재주입돼도 재선언 에러가 없도록 `extract.js` 최상위에는 function 선언만 둔다.

## PDF

1. PDF 탭에서도 주입은 되지만 문서가 `<embed>`뿐이라 결과가 `''`다. `clipMarkdown`은 빈 결과나 주입 실패면 탭 주소(`https?|file`)를 `pdfMarkdown`에 넘긴다.
2. `pdfMarkdown`: `fetch(url, { credentials: 'include' })` → `content-type`에 `pdf`가 있거나 주소가 `.pdf`로 끝날 때만 읽고, 아니면 본문을 받지 않고 `''`.
3. `getTextContent()` 조각을 `hasEOL`로 줄, 줄 간격(글자 높이의 1.6배 초과 또는 위로 되돌아감)으로 문단을 나눈다. 줄 끝에서 나뉜 영어 단어는 붙인다.
- service worker: 동적 import와 Worker를 못 쓴다 → `background.js`가 `pdf.js`를 정적으로 부르고, `pdf.worker.min.mjs`를 import해 두면(`globalThis.pdfjsWorker`) 같은 스레드에서 돈다. popup은 필요할 때 `import('./pdf.js')`.
- 형광펜은 PDF에 칠할 수 없어 `toggleHighlight`가 `document.contentType`을 보고 AI 호출 전에 그만둔다.

## 복사 경로

- popup: popup이 포커스를 가진 문서라 `navigator.clipboard.writeText` 직접. 실패/빈 결과는 `#status`에 안내.
- 우클릭(background): service worker에는 `navigator.clipboard`가 없다 → `chrome.offscreen.createDocument({ reasons: ['CLIPBOARD'] })` → `sendMessage({ type: 'copy' })` → `finally`에서 `closeDocument()`.
  - offscreen 문서는 포커스가 없어 `navigator.clipboard` 대신 textarea + `execCommand('copy')`.
  - 빈 결과면 복사하지 않음 (기존 클립보드 보존). 주입 실패는 알릴 UI가 없어 `.catch(() => {})`.
- 이어 붙이기: 기존 클립보드를 읽어 `appendMarkdown(prev, md)`로 합친 뒤 씁니다. `prev`가 공백뿐이면 `md`만, 아니면 `prev.trimEnd() + '\n\n---\n\n' + md`입니다.
  - popup은 `navigator.clipboard.readText()`, background는 같은 offscreen 세션 안에서 `{ type: 'paste' }`로 먼저 읽습니다. 둘 다 manifest의 `clipboardRead` 권한이 필요합니다.

## 주의

- turndown은 링크 title을 `[text](url "title")`로 남긴다. 논문 참고문헌에서 크게 부푼다. 복사 기능은 그대로 두고, 요약 기능에서만 `stripLinkTitles()`로 지운다 ([summarize.ai.md](summarize.ai.md)).
- vendor 파일은 수정하지 않는다. 버전을 올릴 땐 파일을 통째로 교체.

## 테스트

`node mytools/features/clip-markdown/pdf.test.mjs`(문단 나누기, 글꼴 없는 한글 PDF, 글자 없는 PDF). 페이지 추출은 DOM이 필요해 자동 테스트가 없다. 확인: PDF(주소에 `.pdf`가 없는 arXiv 포함), 일반 블로그, 네이버 블로그(iframe), 논문(Nature 등), 빈 페이지에서 popup 안내 문구.
