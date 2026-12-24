# QuickChat — 구현 (AI용)

사람용 문서: [quick-chat.md](quick-chat.md)

## 파일

| 파일 | 역할 |
|---|---|
| `mytools/features/quick-chat/quick-chat.js` | content script. capture keydown `Alt+1`(`e.code === 'Digit1'`) → `qcOpen()`. `qcTarget`(입력창 selectionStart/End · contenteditable Range · 일반 선택), `qcFuzzy`, `qcExpand`, `qcRows`, `qcRender`, `qcRun`, `qcApply`, `qcClose` |
| `mytools/background.js` | `quick-chat` → `quickChat()`: 편집은 `{ action: 'edit', target, instruction }`, 질문은 기존 `{ action: 'chat', markdown, history, question }`(선택 없으면 `clipMarkdown` 본문). `quick-chat-snippets` → `{ action: 'snippets' }`. `copy-text` → `copyText` |
| `native-host/clip_host.mjs` | `snippets`: `parseSnippets(Config/snippets.md)`(BOM·CRLF 처리). `edit`: `prompts/edit.md` + `editInput` → `unwrapFence` |
| `native-host/prompts/edit.md` | 편집 시스템 프롬프트 (editor `ChatPrompt.EditSystemPrompt`와 같은 내용) |

## 결정

- 오버레이는 shadow DOM이 아닌 일반 DOM + 요소마다 `all:initial` 인라인 스타일. shadow DOM이면 키 이벤트 target이 host div로 바뀌어 사이트 단축키(YouTube `k` 등)가 입력 중에 반응한다. 입력창에서 keydown/keyup/keypress `stopPropagation`.
- 편집 적용은 `execCommand('insertText')` — 브라우저 undo 스택에 남는다. 실패 시 입력창만 `setRangeText` + `input` 이벤트, contenteditable이면 결과를 오버레이에 보여 준다.
- 질문 이어가기는 오버레이 안 `history`를 `chat` 액션에 그대로 넘긴다(요약 패널 채팅과 같은 형식). 사이드 패널로 넘기기는 `sidePanel.open`이 사용자 제스처를 요구해 하지 않았다.
- 스니펫은 페이지마다 한 번 읽어 `qcSnippets`에 둔다.
- 우클릭 메뉴 "단축키 목록"(`MENUS.shortcuts`)은 `chrome.commands.getAll()` + `PAGE_KEYS`(content script 키)를 페이지에 표로 띄운다. content script 키를 바꾸면 `PAGE_KEYS`도 고친다.

## 테스트

`node mytools/features/quick-chat/quick-chat.test.mjs`(퍼지·치환·행 구성), `node native-host/clip_host.test.mjs`(스니펫 파싱·펜스 벗기기). 수동: 일반 페이지에서 선택 후 질문·이어서 질문, textarea·contenteditable에서 편집 후 `Ctrl+Z`, YouTube에서 입력 중 `k`가 재생을 멈추지 않는지.
