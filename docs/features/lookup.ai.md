# 라벨 번역 — 구현 (AI용)

사람용 문서: [lookup.md](lookup.md)

## 파일

| 파일 | 역할 |
|---|---|
| `mytools/features/lookup/lookup.js` | content script입니다. 포인터 위치를 따라가고, ``Alt+` ``(`e.code === 'Backquote'`)에서 선택 글 또는 포인터 밑 단어를 `{ type: 'lookup', text }`로 background에 보내 라벨을 그립니다. 라벨이 떠 있을 때 `Ctrl/Cmd+C`는 `{ type: 'lookup-copy', text }`를 보냅니다 |
| `mytools/features/lookup/translate.js` | `translate(text)`(fetch + 메모리 캐시), 순수 함수 `formatTranslation(json)`입니다 |
| `mytools/background.js` | `lookup` 메시지에 `sendResponse({ text } | { error })`로 비동기 응답합니다. `lookup-copy`는 `copyText`로 복사합니다 |

## 결정

- rss/desktop의 `Translator.cs`, `MainWindow.Lookup.cs`(R59, R60)를 옮겼습니다. 엔드포인트, 응답 형식, 단어 규칙(영문자 + 단어 안의 `'` `’` `-`), 닫히는 조건이 같습니다.
- 번역은 background에서 합니다. MV3 content script의 fetch는 페이지 CORS를 따르기 때문입니다. `host_permissions: <all_urls>`가 있어 background는 막히지 않습니다.
- 포인터 밑 단어는 `caretPositionFromPoint`(없으면 `caretRangeFromPoint`)로 찾고, 단어 Range의 rect가 포인터를 포함하는지 다시 확인합니다. 캐럿은 가장 가까운 글자에 붙기 때문입니다.
- 단축키는 `chrome.commands`가 아닌 페이지 keydown(capture)으로 받습니다. commands로는 포인터 위치를 알 수 없습니다.
- 선택 글은 `clip-history/capture.js`의 `copiedText()`로 읽습니다. 같은 isolated world라 전역 함수를 그대로 씁니다. manifest에서 capture.js가 먼저 로드되어야 합니다. 전역 이름은 `lk`로 시작합니다.
- 라벨과 점선 테두리는 `all:initial` + `position:fixed` div입니다. 스크롤하면 위치가 어긋나므로 닫습니다.

## 테스트

`node mytools/features/lookup/lookup.test.mjs`로 `lkWordAt`와 `formatTranslation`을 검사합니다. 나머지는 수동으로 확인합니다. 단어 위에서 누르기, 선택 후 누르기, 화면 가장자리 위치, 입력창 선택, 라벨 Ctrl+C, GitHub에서 `t` 단축키와 부딪히지 않는지를 봅니다.
