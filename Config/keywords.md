# 키워드 그룹

RSS 데스크톱 앱의 피드 트리에서, 제목에 아래 키워드가 들어간 글을 피드 밑에 그룹으로 묶어 보여줍니다.

- `## 그룹 이름` 아래에 `- 키워드`를 한 줄에 하나씩 적습니다. 한 그룹에 키워드를 여러 개 둘 수 있습니다.
- 키워드는 제목에 포함되면 맞는 것으로 봅니다(대소문자 무시). 영문·숫자로만 된 키워드는 단어 단위로만 맞춥니다(`AI`는 "said"에 걸리지 않음). 한 글이 여러 그룹에 들어갈 수 있습니다.
- `/패턴/`처럼 슬래시로 감싸면 정규식입니다(대소문자 무시). 예: `- /삼성(전자|SDI)/`, `- /GPT-?\d/`. 문법이 틀린 정규식은 무시합니다.
- 파일을 저장하면 앱이 다음에 피드 목록을 다시 읽을 때 반영합니다.
- `## @이름`은 그룹이 아니라 변수입니다. 그 아래 항목들을 정규식 안에서 `{@이름}`으로 꺼내 씁니다(항목 중 하나와 맞음). 일반 항목은 글자 그대로, `/패턴/` 항목은 정규식으로 들어갑니다. 예: `- /{@시도} ?(지사|시장|교육감)/`. 없는 변수를 쓴 키워드는 무시합니다.

## @시도-서울/제주 제외

흔한 낱말과 겹치는 이름은 문맥을 붙였습니다(경기 → 경기도, 세종 → 세종시, 세계대전의 대전 제외).

- 부산
- 대구
- 인천
- 광주
- /(?<!세계 ?)대전(?!차)/
- 울산
- /세종(?:시|특별자치시)/
- /경기(?:도|남부|북부)|경기 ?(?:남부|북부)/
- 강원
- 충북
- 충남
- 전북
- 전남
- 경북
- 경남
- /충청|전라|경상(?:도|권|남|북)/
- /수도권|호남|영남/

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
- /(?<![a-z0-9])(gemini|antigravity)(?![a-z0-9])|제미니/
- /openai|오픈ai|chatgpt|chat gpt|챗지피티|샘 알트먼/
- /anthropic|앤스로픽|claude|클로드|다리오 아모데이/
- /(?<![a-z0-9])opus[ -]?\d+(\.\d+)?/
- /kimi|키미|deep ?seek|딥시크|qwen|큐웬/

## 서울

- /seoul|서울/

## 제주
- /jeju|제주/

## 지역
- /{@시도-서울/제주 제외}/

## 중국, 일본

- 시진핑
- 다카이치
- /중국|中|chin(a|ese)/
- /일본|日|japan(ese)?/

## 북한

- /北|north ?korea|북한/

## 유럽, 중동
- /유럽|europe/
- EU
- /russia|러시아/
- /ukraine|우크라이나/
- /중동|saudi|사우디|iraq|이라크|중앙아시아/
- 호르무즈

## 국내 게임업계

- /nexon|넥슨|돈슨/
- /nc ?soft|ncsoft|엔씨/
- /netmarble|넷마블/
- /krafton|크래프톤/
- /shiftup|시프트업/
- /epid ?games|에피드/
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

- 李대통령
- 李정부
- 한준호
- 조희대
- 탄핵
- 청문회
- /선관위|법무부/
- 계엄
- /시사 이슈|시사이슈/
- /(?<![a-z0-9])국정 ?지지율(?![a-z0-9])|(?<![a-z0-9])대통령 ?지지율(?![a-z0-9])/
- /학생 ?총회/

## 단독

- /\[단독\]/

## 속보

- /\[속보\]/
- /\[1보\]/

## 날씨

- /일기예보|날씨|기상(?!\w)|기온(?!\w)/
- /태풍|호우|강풍|강수량|풍랑주의보/
- 엘니뇨

## 신간

- /\d+ ?주년[^.…]{0,20}(음악회|연주회|독주회|독창회|콘서트|리사이틀|공연|뮤지컬|연극|오페라|발레|무용제|전시|특별전|기획전|페스티벌)/
- [신간]
- /(?<![a-z0-9])신간(?![a-z0-9])/
- /새 ?책|출간|신간 ?도서|개정판|완역본/
- /(?<![가-힣])신작(?!로)|차기작|후속작/
- /(?<![가-힣])신곡(?!동|수중보)|새 ?앨범|신보 ?발매|(정규|미니|싱글) ?(\d+집 ?)?앨범|음원 ?(발매|공개)|컴백/
- /(영화|극장|국내|전 ?세계|단독|재)[^,.…]{0,10}개봉|개봉(일|박두| ?예정| ?확정)|\d+일 ?개봉/
- /(콘서트|공연|뮤지컬|연극|내한|팬미팅|페스티벌|전시)[^.…]{0,20}(예매|티켓 ?(오픈|예매)|개최 ?확정)/
- /티켓 ?오픈|선예매|내한 ?(공연|콘서트)|(전국|월드) ?투어/
- /(드라마|예능|시리즈|애니메이션|웹툰|웹소설)[^.…]{0,20}(첫 ?방송|첫 ?공개|공개 ?확정|방영 ?확정|연재 ?시작|제작 ?확정)/
- /(티저|예고편|메인 ?포스터)[^.…]{0,10}공개/
- /\b(new (book|novel|memoir)|book (release|launch)|(revised|expanded|anniversary) edition)\b/
- /\b(sequel|prequel|spin-?off|follow-up (film|movie|game|novel|album|series))\b/
- /\b(new (album|single|song|EP)|(album|single|EP) (release|drop)|comeback (album|single|stage))\b/
- /\b(hits? (theaters|theatres|cinemas)|(theatrical|movie|film) release|release date|(movie|film) premieres?)\b/
- /\b(tickets? (go(es)? )?on sale|pre-?sale|(world|arena|stadium|concert) tour|tour dates)\b/
- /\b(series premiere|season \d+ (premiere|release)|renewed for|greenlit|(premieres|streaming) (on|this) )/
- /\b(teaser|trailer|(official|main) poster)\b[^.…]{0,20}\b(released?|revealed?|unveiled|drops?|dropped)\b|\b(releases?|reveals?|unveils?|drops?)\b[^.…]{0,20}\b(teaser|trailer|poster)\b/

## 사건사고

- /사고|사건|(?<!문)화재(?!단)|범죄|흉기|폭행|살해|방화|사망|성폭행|도박|산사태|홍수|숨져|숨진 ?채|징역|집행 ?유예/
- /(?<![a-z0-9가-힣])벌금형?(?![a-z0-9])/
- /(?<![a-z0-9가-힣])\d+년(?: ?\d+개월)? 구형(?![a-z0-9])/
- /(?<![a-z0-9가-힣])참사/
- /해킹 ?피해/
- /Incident|cyberattack/

## 트럼프

- 트럼프
- Trumph

## 스포츠

- /축구|농구|야구/
- /(?<![a-z0-9])배구/
- /월드컵|올림픽/

## CVE

- /(?<![a-z0-9])CVE/

## 프로그래밍 언어 관련

- /(?<![a-z0-9])c\+\+/
- Rust
- Python
- /golang|go ?언어|(?<![a-z0-9])go ?1\.\d+/

## .NET

- .NET
- C#
- F#

## 전자기기

- /(?<![a-z0-9])mac ?(os|book|mini)?(?![a-z])|맥북|맥 ?미니|아이폰|(?<![a-z0-9])iphone(?![a-z])/

## 연합뉴스 단신·고정 코너

- /\[(?:인사|부고|게시판|연합뉴스 이 시각 헤드라인|[가-힣]+(?:소식|스냅))\]/
