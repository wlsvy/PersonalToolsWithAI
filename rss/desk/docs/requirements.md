# Desk 요구사항 기록 (2026-12-10 세션부터)

상세: [requirements.ai.md](requirements.ai.md)

RSS 클라이언트(`rss/desktop`)와 Google 화면(`gcal/desktop`)을 한 창에 합친 Desk에 대한 요청과 처리 상태입니다. 번호는 요청한 순서이고, 새 요청은 다음 번호를 붙여 맞는 주제 아래에 적습니다. Google 화면 자체의 요구사항은 [gcal/docs/requirements.md](../../../gcal/docs/requirements.md)에 있습니다.

## 1. 구성

| # | 요구사항 | 상태 |
|---|----------|------|
| 1 | 지금 상태로 rss 클라이언트와 합치기, 디렉토리를 따로 파서 | 완료: `rss/desktop`은 그대로 두고 소스를 링크해서 빌드. 복사한 파일은 창 파일 두 개뿐 |
| 4 | 이름을 Desk로 | 완료: `rss/desk`, 창 제목·실행 파일 `desk` |

## 2. 화면

| # | 요구사항 | 상태 |
|---|----------|------|
| 2 | 한글이 되는 깔끔한 폰트, 너무 얇지 않게 | 완료: Pretendard Medium. gcal 샘플과 같음(gcal 25번) |
| 3 | 상위 분류 셋: RSS / 일정·할 일 / 메일, `Ctrl+Tab`·`Ctrl+Shift+Tab`으로 이동 | 완료: 상단 탭 세 개, 입력칸에서도 동작 |
| 5 | 단축키 안내 팝업(gcal 20번)을 Desk에도 | 완료: RSS 탭은 새로고침 옆 키보드 버튼과 `?`·`F1`, `Esc`로 닫기. 일정·메일 탭은 Google 화면의 안내에 Desk 탭 키가 함께 나옴 |
| 6 | 배경 조정(gcal 22번)을 Desk에도. RSS 탭은 날씨 배경 그대로, 일정·할 일·메일 탭은 아크릴 | 완료: Google 탭으로 가면 OS 아크릴과 gcal의 번짐 배경, 팔레트 버튼으로 조정. RSS 탭으로 오면 날씨 배경으로 돌아감. 조정값은 gcal 샘플과 같이 씀 |
| 7 | Desk 옆 RSS 아이콘은 빼고, 탭(RSS / 일정·할 일 / 메일)마다 아이콘 | 완료 |
