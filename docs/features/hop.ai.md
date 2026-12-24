# 문단 골라 선택 (hop) — 구현 (AI용)

사람용 문서: [hop.md](hop.md)

## 파일

| 파일 | 역할 |
|---|---|
| `mytools/features/hop/hop.js` | 주입 스크립트(모듈 아님). `hopLabels(n)`, `paragraphSpan(text)`, `hopRange`, `hopTargets`, `hopStart`; 끝에서 `hopStart()` |
| `mytools/features/hop/hop.test.mjs` | `vm`으로 hop.js를 읽어 라벨·문단 범위 검사 |
| `mytools/background.js` | `MENUS.hop` → `executeScript({ files: ['features/hop/hop.js'] })`. tab 없으면(Dia 단축키) 활성 탭 |
| `mytools/manifest.json` | `commands.hop` 기본 `Alt+Shift+H` |

## 구현

- 대상: `HOP_BLOCKS` 셀렉터 중 안에 다른 HOP_BLOCKS가 없는 가장 안쪽 블록, 뷰포트와 겹치는 것만. 블록의 텍스트 노드를 이어 붙여 `paragraphSpan`으로 앞뒤 공백을 뺀 범위를 구하고 `hopRange`로 텍스트 노드 경계를 넘는 `Range`를 만든다. 라벨은 `range.getClientRects()` 중 뷰포트 안에 든 첫 rect에 단다(위가 잘린 긴 문단도 잡힌다).
- 라벨: `HOP_KEYS`(23자) 기준 고정 길이 → 접두 충돌 없음. closed shadow root 안 `position:fixed` `<b>`.
- 입력: 1px 투명 `<input>`에 포커스해서 받는다 → Vimium·사이트 단축키는 편집 요소 포커스 중 키를 무시. `ev.code`(`KeyA`…)로 읽어 IME 상태와 무관. 일치하면 오버레이 제거 후 `getSelection().addRange(range)` → `sendMessage({ type: 'hop-copy', text })` → background `copyText`(offscreen 경유, `rememberClip` 포함). 페이지 안 `execCommand('copy')`는 실사용에서 복사되지 않아 버렸다.
- 취소: `Escape`, 일치 라벨 없음, input `blur`, capture `scroll`(once).

## 결정·주의

- 같은 탭에 여러 번 주입되고 isolated world가 공유되므로 최상위에 `const`/`let` 금지(재선언 SyntaxError). `var`·함수 선언만.
- 단위는 문단(가장 안쪽 블록 전체, 앞뒤 공백 제외). 예전엔 `Intl.Segmenter`로 문장 단위였다. 문장 단위로 되돌리려면 git 기록의 `sentenceSpans`를 쓴다.
- 블록 셀렉터 방식이라 `div`에 텍스트를 직접 넣는 페이지는 못 잡는다. 필요해지면 TreeWalker로 텍스트 노드를 모아 가장 가까운 block-level 조상(`getComputedStyle().display`)으로 묶는다.

## 테스트

`node mytools/features/hop/hop.test.mjs`. DOM 부분은 수동 확인: 기사 페이지에서 `Alt+Shift+H` → 라벨 입력 → 선택, Vimium 켠 상태에서 라벨 `f`/`j` 입력 시 Vimium이 반응하지 않는지.
