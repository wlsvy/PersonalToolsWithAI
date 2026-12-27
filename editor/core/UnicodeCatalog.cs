using System.Globalization;

namespace EditorCore;

/// A Unicode character entry shown in the special-character picker (E39).
public sealed record UnicodeEntry(
    int CodePoint,
    string Char,
    string DisplayChar,
    string EnglishName,
    string KoreanName,
    string Keywords = "")
{
    public string Code => $"U+{CodePoint:X4}";
    public string CompactCode => $"u{CodePoint:x4}";
    public string SearchText => $"{Char} {Code} {CompactCode} {CodePoint:x4} {KoreanName} {EnglishName} {Keywords}";
}

/// Curated Unicode symbol catalog + direct code-point parser (`u2026`, `U+2026`, `0x2026`, `\u2026`, `2026`)
/// + fuzzy search across English name, Korean name, code point, and actual character.
public static class UnicodeCatalog
{
    static UnicodeEntry E(int cp, string english, string korean, string keywords = "", string? display = null)
    {
        var ch = char.ConvertFromUtf32(cp);
        return new UnicodeEntry(cp, ch, display ?? ch, english, korean, keywords);
    }

    public static readonly IReadOnlyList<UnicodeEntry> All =
    [
        // ---- Punctuation & Typography
        E(0x2026, "Horizontal Ellipsis", "말줄임표", "점세개 ellipsis dots"),
        E(0x22EF, "Midline Horizontal Ellipsis", "가운데 말줄임표", "ellipsis dots math"),
        E(0x22EE, "Vertical Ellipsis", "세로 말줄임표", "ellipsis vertical"),
        E(0x2025, "Two Dot Leader", "두 점 말줄임표", "ellipsis dots"),
        E(0x2024, "One Dot Leader", "한 점 리더", "dot leader"),
        E(0x00B7, "Middle Dot", "가운뎃점", "interpunct dot 중점"),
        E(0x2022, "Bullet", "불릿 (글머리 기호)", "dot circle bullet"),
        E(0x25E6, "White Bullet", "빈 글머리 기호", "bullet circle hollow"),
        E(0x2023, "Triangular Bullet", "삼각형 글머리 기호", "bullet triangle"),
        E(0x2014, "Em Dash", "엠 대시 (긴 줄표)", "dash long line"),
        E(0x2013, "En Dash", "엔 대시 (중간 줄표)", "dash range line"),
        E(0x2015, "Horizontal Bar", "수평 막대 (대시)", "dash quote bar"),
        E(0x2010, "Hyphen", "하이픈", "dash"),
        E(0x2011, "Non-Breaking Hyphen", "줄바꿈 방지 하이픈", "hyphen nb"),
        E(0x2012, "Figure Dash", "숫자 대시", "dash figure"),
        E(0x2018, "Left Single Quotation Mark", "여는 작은따옴표", "quote single"),
        E(0x2019, "Right Single Quotation Mark", "닫는 작은따옴표 (아포스트로피)", "quote single apostrophe"),
        E(0x201C, "Left Double Quotation Mark", "여는 큰따옴표", "quote double"),
        E(0x201D, "Right Double Quotation Mark", "닫는 큰따옴표", "quote double"),
        E(0x201A, "Single Low-9 Quotation Mark", "아래 작은따옴표", "quote single low"),
        E(0x201E, "Double Low-9 Quotation Mark", "아래 큰따옴표", "quote double low"),
        E(0x2039, "Single Left-Pointing Angle Quotation Mark", "여는 홑화살괄호", "quote angle guillemet"),
        E(0x203A, "Single Right-Pointing Angle Quotation Mark", "닫는 홑화살괄호", "quote angle guillemet"),
        E(0x00AB, "Left-Pointing Double Angle Quotation Mark", "여는 겹화살괄호", "guillemet quote angle"),
        E(0x00BB, "Right-Pointing Double Angle Quotation Mark", "닫는 겹화살괄호", "guillemet quote angle"),
        E(0x300C, "Left Corner Bracket", "여는 낫표", "bracket quote cjk"),
        E(0x300D, "Right Corner Bracket", "닫는 낫표", "bracket quote cjk"),
        E(0x300E, "Left White Corner Bracket", "여는 겹낫표", "bracket quote cjk"),
        E(0x300F, "Right White Corner Bracket", "닫는 겹낫표", "bracket quote cjk"),
        E(0x3008, "Left Angle Bracket", "여는 홑화살괄호 (전각)", "bracket angle cjk"),
        E(0x3009, "Right Angle Bracket", "닫는 홑화살괄호 (전각)", "bracket angle cjk"),
        E(0x300A, "Left Double Angle Bracket", "여는 겹화살괄호 (책 제목)", "bracket angle cjk book"),
        E(0x300B, "Right Double Angle Bracket", "닫는 겹화살괄호 (책 제목)", "bracket angle cjk book"),
        E(0x3010, "Left Black Lenticular Bracket", "여는 검은 렌즈괄호", "bracket cjk"),
        E(0x3011, "Right Black Lenticular Bracket", "닫는 검은 렌즈괄호", "bracket cjk"),
        E(0x3014, "Left Tortoise Shell Bracket", "여는 거북등괄호", "bracket cjk"),
        E(0x3015, "Right Tortoise Shell Bracket", "닫는 거북등괄호", "bracket cjk"),
        E(0x2032, "Prime", "프라임 (분·피트)", "minute foot prime"),
        E(0x2033, "Double Prime", "더블 프라임 (초·인치)", "second inch prime"),
        E(0x2034, "Triple Prime", "트리플 프라임", "prime"),
        E(0x203B, "Reference Mark", "참고표 (당구장표)", "note reference asterisk"),
        E(0x2020, "Dagger", "칼표 (각주 기호)", "footnote dagger"),
        E(0x2021, "Double Dagger", "이중 칼표 (각주 기호)", "footnote dagger"),
        E(0x00A7, "Section Sign", "절 기호", "section legal"),
        E(0x00B6, "Pilcrow Sign", "문단 기호", "paragraph pilcrow"),
        E(0x00A1, "Inverted Exclamation Mark", "뒤집힌 느낌표", "spanish"),
        E(0x00BF, "Inverted Question Mark", "뒤집힌 물음표", "spanish"),
        E(0x203D, "Interrobang", "물음느낌표", "punctuation"),
        E(0x2116, "Numero Sign", "번호 기호 (No.)", "number numero"),
        E(0x00B0, "Degree Sign", "도 기호", "angle temperature"),
        E(0x2103, "Degree Celsius", "섭씨 도", "temperature celsius"),
        E(0x2109, "Degree Fahrenheit", "화씨 도", "temperature fahrenheit"),
        E(0x2030, "Per Mille Sign", "퍼밀 (천분율)", "percent permille"),
        E(0x2031, "Per Ten Thousand Sign", "베이시스 포인트 (만분율)", "bps"),
        E(0x00A9, "Copyright Sign", "저작권 기호", "copyright c"),
        E(0x00AE, "Registered Sign", "등록상표 기호", "registered trademark r"),
        E(0x2122, "Trade Mark Sign", "상표 기호", "trademark tm"),
        E(0x2120, "Service Mark", "서비스표 기호", "servicemark sm"),
        E(0x2117, "Sound Recording Copyright", "음반 저작권 기호", "phonogram p"),
        E(0x2042, "Asterism", "별표 삼각형 (구분표)", "divider scene break"),
        E(0xFF5E, "Fullwidth Tilde", "전각 물결표", "tilde wave range"),
        E(0x301C, "Wave Dash", "물결표 (범위)", "wave dash range"),

        // ---- Arrows
        E(0x2190, "Leftwards Arrow", "왼쪽 화살표", "arrow left"),
        E(0x2192, "Rightwards Arrow", "오른쪽 화살표", "arrow right"),
        E(0x2191, "Upwards Arrow", "위쪽 화살표", "arrow up"),
        E(0x2193, "Downwards Arrow", "아래쪽 화살표", "arrow down"),
        E(0x2194, "Left Right Arrow", "양방향 가로 화살표", "arrow both horizontal"),
        E(0x2195, "Up Down Arrow", "양방향 세로 화살표", "arrow both vertical"),
        E(0x2196, "North West Arrow", "좌상단 화살표", "arrow diagonal"),
        E(0x2197, "North East Arrow", "우상단 화살표", "arrow diagonal external"),
        E(0x2198, "South East Arrow", "우하단 화살표", "arrow diagonal"),
        E(0x2199, "South West Arrow", "좌하단 화살표", "arrow diagonal"),
        E(0x21D0, "Leftwards Double Arrow", "왼쪽 이중 화살표", "arrow double"),
        E(0x21D2, "Rightwards Double Arrow", "오른쪽 이중 화살표 (함의)", "arrow double implies"),
        E(0x21D1, "Upwards Double Arrow", "위쪽 이중 화살표", "arrow double"),
        E(0x21D3, "Downwards Double Arrow", "아래쪽 이중 화살표", "arrow double"),
        E(0x21D4, "Left Right Double Arrow", "양방향 이중 화살표 (동치)", "arrow double iff"),
        E(0x21D5, "Up Down Double Arrow", "상하 이중 화살표", "arrow double"),
        E(0x21A9, "Leftwards Arrow with Hook", "되돌아가기 화살표", "arrow hook return"),
        E(0x21AA, "Rightwards Arrow with Hook", "오른쪽 꺾인 화살표", "arrow hook"),
        E(0x21B5, "Downwards Arrow with Corner Leftwards", "줄바꿈 화살표 (엔터)", "enter return newline"),
        E(0x21BA, "Anticlockwise Open Circle Arrow", "반시계 회전 화살표", "undo rotate"),
        E(0x21BB, "Clockwise Open Circle Arrow", "시계 회전 화살표", "redo refresh rotate"),
        E(0x21C4, "Rightwards Arrow Over Leftwards Arrow", "맞교환 화살표", "swap exchange"),
        E(0x21C5, "Upwards Arrow Leftwards of Downwards Arrow", "상하 교차 화살표", "sort swap"),
        E(0x21A6, "Rightwards Arrow from Bar", "사상 화살표 (맵핑)", "mapsto function"),
        E(0x27F6, "Long Rightwards Arrow", "긴 오른쪽 화살표", "arrow long right"),
        E(0x27F5, "Long Leftwards Arrow", "긴 왼쪽 화살표", "arrow long left"),
        E(0x27F7, "Long Left Right Arrow", "긴 양방향 화살표", "arrow long both"),
        E(0x27F9, "Long Rightwards Double Arrow", "긴 오른쪽 이중 화살표", "arrow long implies"),
        E(0x2794, "Heavy Wide-Headed Rightwards Arrow", "굵은 오른쪽 화살표", "arrow bold"),
        E(0x279C, "Heavy Round-Tipped Rightwards Arrow", "둥근 굵은 화살표", "arrow bold"),

        // ---- Math, Logic & Comparison
        E(0x00B1, "Plus-Minus Sign", "플러스마이너스", "math plus minus"),
        E(0x2213, "Minus-or-Plus Sign", "마이너스플러스", "math minus plus"),
        E(0x00D7, "Multiplication Sign", "곱하기 기호", "times multiply x"),
        E(0x00F7, "Division Sign", "나누기 기호", "divide"),
        E(0x2260, "Not Equal To", "같지 않음", "neq not equal"),
        E(0x2248, "Almost Equal To", "거의 같음 (약)", "approx"),
        E(0x2261, "Identical To", "항등 (합동)", "equiv identical"),
        E(0x2262, "Not Identical To", "항등 아님", "not equiv"),
        E(0x2264, "Less-Than or Equal To", "작거나 같음 (이하)", "le lte"),
        E(0x2265, "Greater-Than or Equal To", "크거나 같음 (이상)", "ge gte"),
        E(0x226A, "Much Less-Than", "훨씬 작음", "ll"),
        E(0x226B, "Much Greater-Than", "훨씬 큼", "gg"),
        E(0x221D, "Proportional To", "비례", "proportional"),
        E(0x221E, "Infinity", "무한대", "inf infinity"),
        E(0x2211, "N-Ary Summation", "시그마 (합계)", "sum sigma"),
        E(0x220F, "N-Ary Product", "파이 (곱)", "prod product"),
        E(0x221A, "Square Root", "제곱근 (루트)", "sqrt root"),
        E(0x221B, "Cube Root", "세제곱근", "cbrt root"),
        E(0x222B, "Integral", "적분", "integral int"),
        E(0x2202, "Partial Differential", "편미분", "partial d"),
        E(0x2207, "Nabla", "나블라 (기울기)", "nabla gradient"),
        E(0x2206, "Increment", "변화량 (델타)", "delta increment"),
        E(0x2208, "Element Of", "원소임 (속함)", "in element"),
        E(0x2209, "Not an Element Of", "원소가 아님", "notin"),
        E(0x2282, "Subset Of", "부분집합", "subset"),
        E(0x2283, "Superset Of", "상위집합", "superset"),
        E(0x2286, "Subset of or Equal To", "부분집합 (같음 포함)", "subseteq"),
        E(0x2287, "Superset of or Equal To", "상위집합 (같음 포함)", "supseteq"),
        E(0x222A, "Union", "합집합", "union cup"),
        E(0x2229, "Intersection", "교집합", "intersection cap"),
        E(0x2205, "Empty Set", "공집합", "empty null void"),
        E(0x2200, "For All", "모든 (전칭 기호)", "forall"),
        E(0x2203, "There Exists", "존재함 (존재 기호)", "exists"),
        E(0x2204, "There Does Not Exist", "존재하지 않음", "nexists"),
        E(0x00AC, "Not Sign", "부정 (NOT)", "not negation"),
        E(0x2227, "Logical And", "논리곱 (AND)", "and"),
        E(0x2228, "Logical Or", "논리합 (OR)", "or"),
        E(0x2295, "Circled Plus", "원 안의 더하기 (XOR)", "xor oplus"),
        E(0x2297, "Circled Times", "원 안의 곱하기 (텐서곱)", "otimes tensor"),
        E(0x2234, "Therefore", "그러므로", "therefore"),
        E(0x2235, "Because", "왜냐하면", "because"),
        E(0x223C, "Tilde Operator", "닮음 (물결 연산자)", "tilde similar"),
        E(0x2245, "Approximately Equal To", "합동", "cong"),
        E(0x2243, "Asymptotically Equal To", "점근적으로 같음", "simeq"),
        E(0x22A5, "Up Tack (Perpendicular)", "수직 (직교)", "perp orthogonal"),
        E(0x2225, "Parallel To", "평행", "parallel"),
        E(0x2220, "Angle", "각도", "angle"),

        // ---- Greek Letters
        E(0x03B1, "Greek Small Letter Alpha", "알파 (소문자)", "greek alpha"),
        E(0x03B2, "Greek Small Letter Beta", "베타 (소문자)", "greek beta"),
        E(0x03B3, "Greek Small Letter Gamma", "감마 (소문자)", "greek gamma"),
        E(0x03B4, "Greek Small Letter Delta", "델타 (소문자)", "greek delta"),
        E(0x03B5, "Greek Small Letter Epsilon", "엡실론 (소문자)", "greek epsilon"),
        E(0x03B6, "Greek Small Letter Zeta", "제타 (소문자)", "greek zeta"),
        E(0x03B7, "Greek Small Letter Eta", "에타 (소문자)", "greek eta"),
        E(0x03B8, "Greek Small Letter Theta", "세타 (소문자)", "greek theta"),
        E(0x03B9, "Greek Small Letter Iota", "이오타 (소문자)", "greek iota"),
        E(0x03BA, "Greek Small Letter Kappa", "카파 (소문자)", "greek kappa"),
        E(0x03BB, "Greek Small Letter Lambda", "람다 (소문자)", "greek lambda"),
        E(0x03BC, "Greek Small Letter Mu", "뮤 (마이크로)", "greek mu micro"),
        E(0x03BD, "Greek Small Letter Nu", "뉴 (소문자)", "greek nu"),
        E(0x03BE, "Greek Small Letter Xi", "크시 (소문자)", "greek xi"),
        E(0x03BF, "Greek Small Letter Omicron", "오미크론 (소문자)", "greek omicron"),
        E(0x03C0, "Greek Small Letter Pi", "파이 (원주율)", "greek pi"),
        E(0x03C1, "Greek Small Letter Rho", "로 (소문자)", "greek rho"),
        E(0x03C3, "Greek Small Letter Sigma", "시그마 (소문자)", "greek sigma"),
        E(0x03C4, "Greek Small Letter Tau", "타우 (소문자)", "greek tau"),
        E(0x03C5, "Greek Small Letter Upsilon", "입실론 (소문자)", "greek upsilon"),
        E(0x03C6, "Greek Small Letter Phi", "파이 (황금비, 소문자)", "greek phi"),
        E(0x03C7, "Greek Small Letter Chi", "카이 (소문자)", "greek chi"),
        E(0x03C8, "Greek Small Letter Psi", "프시 (소문자)", "greek psi"),
        E(0x03C9, "Greek Small Letter Omega", "오메가 (소문자)", "greek omega"),
        E(0x0393, "Greek Capital Letter Gamma", "감마 (대문자)", "greek Gamma"),
        E(0x0394, "Greek Capital Letter Delta", "델타 (대문자)", "greek Delta"),
        E(0x0398, "Greek Capital Letter Theta", "세타 (대문자)", "greek Theta"),
        E(0x039B, "Greek Capital Letter Lambda", "람다 (대문자)", "greek Lambda"),
        E(0x039E, "Greek Capital Letter Xi", "크시 (대문자)", "greek Xi"),
        E(0x03A0, "Greek Capital Letter Pi", "파이 (대문자)", "greek Pi"),
        E(0x03A3, "Greek Capital Letter Sigma", "시그마 (대문자)", "greek Sigma"),
        E(0x03A6, "Greek Capital Letter Phi", "파이 (대문자)", "greek Phi"),
        E(0x03A8, "Greek Capital Letter Psi", "프시 (대문자)", "greek Psi"),
        E(0x03A9, "Greek Capital Letter Omega", "오메가 (대문자, 옴)", "greek Omega ohm"),

        // ---- Currency & Units
        E(0x20A9, "Won Sign", "원 기호 (KRW)", "currency won korea"),
        E(0x20AC, "Euro Sign", "유로 기호 (EUR)", "currency euro"),
        E(0x00A3, "Pound Sign", "파운드 기호 (GBP)", "currency pound"),
        E(0x00A5, "Yen Sign", "엔·위안 기호 (JPY/CNY)", "currency yen yuan"),
        E(0x00A2, "Cent Sign", "센트 기호", "currency cent"),
        E(0x20B9, "Indian Rupee Sign", "루피 기호 (INR)", "currency rupee"),
        E(0x20BD, "Ruble Sign", "루블 기호 (RUB)", "currency ruble"),
        E(0x0E3F, "Thai Baht Sign", "바트 기호 (THB)", "currency baht"),
        E(0x20AB, "Dong Sign", "동 기호 (VND)", "currency dong"),
        E(0x20BF, "Bitcoin Sign", "비트코인 기호 (BTC)", "currency bitcoin crypto"),
        E(0x33A1, "Square M Squared", "제곱미터 (㎡)", "unit area meter"),
        E(0x33A5, "Square M Cubed", "세제곱미터 (㎥)", "unit volume meter"),
        E(0x2113, "Script Small L (Liter)", "리터 (ℓ)", "unit liter"),
        E(0x212B, "Angstrom Sign", "옹스트롬 (Å)", "unit angstrom"),

        // ---- Shapes, Checkmarks & UI Keys
        E(0x2713, "Check Mark", "체크 표시", "check ok done"),
        E(0x2714, "Heavy Check Mark", "굵은 체크 표시", "check bold ok done"),
        E(0x2717, "Ballot X", "엑스 표시 (취소)", "cross x fail no"),
        E(0x2718, "Heavy Ballot X", "굵은 엑스 표시", "cross x bold fail no"),
        E(0x2610, "Ballot Box", "빈 체크박스", "checkbox empty todo"),
        E(0x2611, "Ballot Box with Check", "체크된 체크박스", "checkbox checked done"),
        E(0x2612, "Ballot Box with X", "X 체크박스", "checkbox x cancel"),
        E(0x2605, "Black Star", "채운 별", "star filled"),
        E(0x2606, "White Star", "빈 별", "star empty"),
        E(0x2726, "Black Four Pointed Star", "네 갈래 별", "sparkle star"),
        E(0x2727, "White Four Pointed Star", "빈 네 갈래 별", "sparkle star"),
        E(0x25C6, "Black Diamond", "채운 마름모", "diamond"),
        E(0x25C7, "White Diamond", "빈 마름모", "diamond"),
        E(0x25A0, "Black Square", "채운 네모", "square"),
        E(0x25A1, "White Square", "빈 네모", "square"),
        E(0x25AA, "Black Small Square", "작은 채운 네모", "square small"),
        E(0x25AB, "White Small Square", "작은 빈 네모", "square small"),
        E(0x25CF, "Black Circle", "채운 원", "circle dot"),
        E(0x25CB, "White Circle", "빈 원", "circle"),
        E(0x25CE, "Bullseye", "이중 원", "circle bullseye"),
        E(0x25C9, "Fisheye", "과녁 원", "circle radio"),
        E(0x25B2, "Black Up-Pointing Triangle", "채운 위 삼각형", "triangle up"),
        E(0x25B3, "White Up-Pointing Triangle", "빈 위 삼각형", "triangle up"),
        E(0x25BC, "Black Down-Pointing Triangle", "채운 아래 삼각형", "triangle down"),
        E(0x25BD, "White Down-Pointing Triangle", "빈 아래 삼각형", "triangle down"),
        E(0x25C0, "Black Left-Pointing Triangle", "채운 왼쪽 삼각형", "triangle left"),
        E(0x25C1, "White Left-Pointing Triangle", "빈 왼쪽 삼각형", "triangle left"),
        E(0x25B6, "Black Right-Pointing Triangle", "채운 오른쪽 삼각형 (재생)", "triangle right play"),
        E(0x25B7, "White Right-Pointing Triangle", "빈 오른쪽 삼각형", "triangle right"),
        E(0x2665, "Black Heart Suit", "하트 (채움)", "heart"),
        E(0x2661, "White Heart Suit", "하트 (빔)", "heart"),
        E(0x2660, "Black Spade Suit", "스페이드", "spade card"),
        E(0x2663, "Black Club Suit", "클로버", "club card"),
        E(0x2666, "Black Diamond Suit", "다이아몬드", "diamond card"),
        E(0x266A, "Eighth Note", "8분음표", "music note"),
        E(0x266B, "Beamed Eighth Notes", "연결된 8분음표", "music note"),
        E(0x2318, "Place of Interest Sign (Command)", "커맨드 키 (Cmd)", "mac key command cmd"),
        E(0x2325, "Option Key", "옵션 키 (Alt)", "mac key option alt"),
        E(0x21E7, "Upwards White Arrow (Shift)", "시프트 키 (Shift)", "mac key shift"),
        E(0x2303, "Up Arrowhead (Control)", "컨트롤 키 (Ctrl)", "mac key control ctrl"),
        E(0x232B, "Erase to the Left (Backspace)", "백스페이스 키", "mac key delete backspace"),
        E(0x2326, "Erase to the Right (Forward Delete)", "삭제 키 (Delete)", "mac key delete"),
        E(0x23CE, "Return Symbol", "리턴 키 (Enter)", "mac key return enter"),
        E(0x238B, "Broken Circle with Northwest Arrow (Escape)", "ESC 키", "mac key esc escape"),
        E(0x21E5, "Rightwards Arrow to Bar (Tab)", "탭 키 (Tab)", "mac key tab"),
        E(0x2423, "Open Box (Space)", "스페이스 기호", "space visible"),

        // ---- Spaces & Invisible Format Characters
        E(0x00A0, "No-Break Space", "줄바꿈 방지 공백 (NBSP)", "space nbsp", display: "⍽"),
        E(0x2002, "En Space", "엔 공백 (EN)", "space en", display: "EN"),
        E(0x2003, "Em Space", "엠 공백 (EM)", "space em", display: "EM"),
        E(0x2009, "Thin Space", "좁은 공백", "space thin", display: "TH"),
        E(0x200A, "Hair Space", "아주 좁은 공백", "space hair", display: "HR"),
        E(0x200B, "Zero Width Space", "폭 없는 공백 (ZWSP)", "space invisible zwsp", display: "ZW"),
        E(0x200C, "Zero Width Non-Joiner", "폭 없는 비접합자 (ZWNJ)", "invisible zwnj", display: "NJ"),
        E(0x200D, "Zero Width Joiner", "폭 없는 접합자 (ZWJ)", "invisible zwj", display: "WJ"),
        E(0x00AD, "Soft Hyphen", "소프트 하이픈", "hyphen invisible", display: "SH"),

        // ---- Fractions, Superscripts & Circled Numbers
        E(0x00BD, "Vulgar Fraction One Half", "2분의 1", "fraction 1/2"),
        E(0x2153, "Vulgar Fraction One Third", "3분의 1", "fraction 1/3"),
        E(0x2154, "Vulgar Fraction Two Thirds", "3분의 2", "fraction 2/3"),
        E(0x00BC, "Vulgar Fraction One Quarter", "4분의 1", "fraction 1/4"),
        E(0x00BE, "Vulgar Fraction Three Quarters", "4분의 3", "fraction 3/4"),
        E(0x215B, "Vulgar Fraction One Eighth", "8분의 1", "fraction 1/8"),
        E(0x2070, "Superscript Zero", "위첨자 0", "super 0"),
        E(0x00B9, "Superscript One", "위첨자 1", "super 1"),
        E(0x00B2, "Superscript Two", "위첨자 2 (제곱)", "super 2 square"),
        E(0x00B3, "Superscript Three", "위첨자 3 (세제곱)", "super 3 cube"),
        E(0x2074, "Superscript Four", "위첨자 4", "super 4"),
        E(0x207F, "Superscript Latin Small Letter N", "위첨자 n", "super n"),
        E(0x2460, "Circled Digit One", "원문자 1", "circle number 1"),
        E(0x2461, "Circled Digit Two", "원문자 2", "circle number 2"),
        E(0x2462, "Circled Digit Three", "원문자 3", "circle number 3"),
        E(0x2463, "Circled Digit Four", "원문자 4", "circle number 4"),
        E(0x2464, "Circled Digit Five", "원문자 5", "circle number 5"),
        E(0x2465, "Circled Digit Six", "원문자 6", "circle number 6"),
        E(0x2466, "Circled Digit Seven", "원문자 7", "circle number 7"),
        E(0x2467, "Circled Digit Eight", "원문자 8", "circle number 8"),
        E(0x2468, "Circled Digit Nine", "원문자 9", "circle number 9"),
        E(0x2469, "Circled Number Ten", "원문자 10", "circle number 10"),

        // ---- Box Drawing & Blocks
        E(0x2500, "Box Drawings Light Horizontal", "가로선 (가는)", "box line horizontal"),
        E(0x2501, "Box Drawings Heavy Horizontal", "가로선 (굵은)", "box line horizontal bold"),
        E(0x2502, "Box Drawings Light Vertical", "세로선 (가는)", "box line vertical"),
        E(0x2503, "Box Drawings Heavy Vertical", "세로선 (굵은)", "box line vertical bold"),
        E(0x250C, "Box Drawings Light Down and Right", "모서리 좌상", "box corner"),
        E(0x2510, "Box Drawings Light Down and Left", "모서리 우상", "box corner"),
        E(0x2514, "Box Drawings Light Up and Right", "모서리 좌하", "box corner"),
        E(0x2518, "Box Drawings Light Up and Left", "모서리 우하", "box corner"),
        E(0x251C, "Box Drawings Light Vertical and Right", "분기 좌", "box tee"),
        E(0x2524, "Box Drawings Light Vertical and Left", "분기 우", "box tee"),
        E(0x252C, "Box Drawings Light Down and Horizontal", "분기 상", "box tee"),
        E(0x2534, "Box Drawings Light Up and Horizontal", "분기 하", "box tee"),
        E(0x253C, "Box Drawings Light Vertical and Horizontal", "교차선", "box cross"),
        E(0x2550, "Box Drawings Double Horizontal", "이중 가로선", "box double horizontal"),
        E(0x2551, "Box Drawings Double Vertical", "이중 세로선", "box double vertical"),
        E(0x256D, "Box Drawings Light Arc Down and Right", "둥근 모서리 좌상", "box arc corner"),
        E(0x256E, "Box Drawings Light Arc Down and Left", "둥근 모서리 우상", "box arc corner"),
        E(0x2570, "Box Drawings Light Arc Up and Right", "둥근 모서리 좌하", "box arc corner"),
        E(0x256F, "Box Drawings Light Arc Up and Left", "둥근 모서리 우하", "box arc corner"),
        E(0x2588, "Full Block", "꽉 찬 블록", "block shade"),
        E(0x2593, "Dark Shade", "진한 음영 블록", "block shade"),
        E(0x2592, "Medium Shade", "중간 음영 블록", "block shade"),
        E(0x2591, "Light Shade", "연한 음영 블록", "block shade"),
    ];

    static readonly Dictionary<int, UnicodeEntry> ByCodePoint = All.ToDictionary(e => e.CodePoint);

    /// Parses direct Unicode code-point inputs such as `u2026`, `U+2026`, `0x2026`, `\u2026`, `\U0001F600`, or `2026`.
    /// Bare hex without prefix requires 4–6 hex digits and at least one decimal digit so plain English words (e.g. `cafe`) don't hijack search.
    public static bool TryParseCodePoint(string input, out int codePoint)
    {
        codePoint = 0;
        var s = input.Trim();
        if (s.Length == 0) return false;

        bool prefixed = false;
        if (s.StartsWith("\\U", StringComparison.OrdinalIgnoreCase) || s.StartsWith("\\u", StringComparison.OrdinalIgnoreCase))
        {
            s = s[2..];
            prefixed = true;
        }
        else if (s.StartsWith("U+", StringComparison.OrdinalIgnoreCase) || s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            s = s[2..];
            prefixed = true;
        }
        else if ((s[0] == 'u' || s[0] == 'U') && s.Length >= 2)
        {
            s = s[1..];
            prefixed = true;
        }

        if (s.Length == 0 || s.Length > (prefixed ? 8 : 6)) return false;
        if (!prefixed && (s.Length < 4 || !s.Any(char.IsAsciiDigit))) return false;
        if (!int.TryParse(s, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var cp)) return false;
        if (cp < 0 || cp > 0x10FFFF || (cp >= 0xD800 && cp <= 0xDFFF)) return false;

        codePoint = cp;
        return true;
    }

    /// Searches the curated catalog by Korean name, English name, code point, or actual character,
    /// placing any direct code-point match (`u2026`, `U+2026`, `1f600`, etc.) first.
    public static List<UnicodeEntry> Search(string query, int limit = 200)
    {
        var q = query.Trim();
        if (q.Length == 0) return All.Take(limit).ToList();

        var results = new List<UnicodeEntry>();
        int? exactCp = null;
        if (TryParseCodePoint(q, out var cp))
        {
            exactCp = cp;
            results.Add(ByCodePoint.TryGetValue(cp, out var known) ? known : DynamicEntry(cp));
        }

        // Normalize search to lowercase so `u2026` matches without Fuzzy smart-case surprises.
        var fuzzyQuery = q.ToLowerInvariant();
        var fuzzy = Fuzzy.Filter(fuzzyQuery, All, e => e.SearchText.ToLowerInvariant(), limit);
        foreach (var (item, _) in fuzzy)
        {
            if (item.CodePoint == exactCp) continue;
            results.Add(item);
            if (results.Count >= limit) break;
        }
        return results;
    }

    static UnicodeEntry DynamicEntry(int cp)
    {
        var ch = char.ConvertFromUtf32(cp);
        var category = char.GetUnicodeCategory(ch, 0);
        var control = category is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.SpaceSeparator;
        var display = control ? $"U+{cp:X4}" : ch;
        return new UnicodeEntry(cp, ch, display, $"Unicode Character ({category})", "직접 입력한 유니코드 문자");
    }
}
