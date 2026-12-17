# 키워드 그룹

RSS 데스크톱 앱의 피드 트리에서, 제목에 아래 키워드가 들어간 글을 피드 밑에 그룹으로 묶어 보여줍니다.

- `## 그룹 이름` 아래에 `- 키워드`를 한 줄에 하나씩 적습니다. 한 그룹에 키워드를 여러 개 둘 수 있습니다.
- 키워드는 제목에 포함되면 맞는 것으로 봅니다(대소문자 무시). 영문·숫자로만 된 키워드는 단어 단위로만 맞춥니다(`AI`는 "said"에 걸리지 않음). 한 글이 여러 그룹에 들어갈 수 있습니다.
- `/패턴/`처럼 슬래시로 감싸면 정규식입니다(대소문자 무시). 예: `- /삼성(전자|SDI)/`, `- /GPT-?\d/`. 문법이 틀린 정규식은 무시합니다.
- 파일을 저장하면 앱이 다음에 피드 목록을 다시 읽을 때 반영합니다.

## 반도체
- 반도체
- /삼성전자|SK하이닉스|삼전닉스/
- /HBM|DRAM/
- /nvidia|엔비디아/

## 금리, 유가, 금
- /금리|연준/
- Fed
- /유류비/
- /유가(?!\w)/
- /gold|금값|silver|은값/
 
## AI
- /AI|인공지능|LLM/
- /gemini|antigravity|제미니/
- /openai|오픈ai|chatgpt|chat gpt|챗지피티|샘 알트먼/
- /anthropic|앤스로픽|claude|클로드|다리오 아모데이/
- /kimi|키미|deepseek|deep seek|딥시크|qwen|큐웬/

## 제주
- /제주|jeju/

## 중국, 일본

- 시진핑
- 다카이치
- /중국|china|chinese|中/
- /일본|japan|japanese|日/

## 북한

- /北|north korea|북한/

## 유럽, 중동
- /유럽|europe/
- EU
- /russia|러시아/
- /ukraine|우크라이나/
- /중동|saudi|사우디|iraq|이라크|중앙아시아/

## 국내 게임업계

- /nexon|넥슨|돈슨/
- /nc ?soft|ncsoft|엔씨/
- /netmarble|넷마블/
- /krafton|크래프톤/
- /shiftup|시프트업/
- /epid games|에피드/
- /pearl ?abyss|펄어비스|펄없/
- /smilegate|스마일게이트|스마일 게이트|스마게/
- /kakao ?games|카카오게임즈/
- /wemade|위메이드/
- /line ?games|라인게임즈/
- /컴투스/

## 해외 게임업계

스팀 단독은 다리미, 청소기가 걸려서 문맥 단어가 붙은 것만

- /(?<![a-z])steam ?(deck|machine|frame|os|store|sale|next ?fest|workshop|charts?|reviews?|wishlist)(?![a-z])/
- /(?<![a-z])on steam(?![a-z])/
- /스팀 ?(덱|머신|프레임|컨트롤러|스토어|상점|세일|할인|넥스트 ?페스트|창작마당|동접|동시 ?접속|평가|리뷰|페이지|위시리스트|찜)/
- /스팀(에서|에|으로) ?(출시|판매|공개|무료|1위)/
- /valve ?(software|corp)|밸브 ?(코퍼레이션|소프트웨어)|gabe newell|게이브 ?뉴웰/

- /gta|rockstar ?games|락스타/
- /blizzard ?entertainment|블리자드/
- /nintendo|닌텐도|zelda|젤다|super ?mario|슈퍼마리오|pokemon|포켓몬/
- /cd ?project ?red|witcher|위쳐|cyberpunk ?2077|사이버펑크 ?2077/

## 시사 정치

- 한준호
- 조희대
- 탄핵
- /시사 이슈|시사이슈/

## 단독

- /\[단독\]/

## 속보

- /\[속보\]/

## 날씨

- /일기예보|날씨|기상(?!\w)|기온(?!\w)/
- /태풍|호우|강풍|강수량|풍랑주의보/

## 사건사고

- /사고|사건|화재|범죄|흉기|폭행|살해|방화|사망|숨져| 숨진 채 /
- /Incident/