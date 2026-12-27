using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace EditorDesktop;

/// Shortcut guide (rss/desk: one popup on ? / F1). Keep in step with docs/vim.md and the palette commands.
public partial class ProbeWindow
{
    static readonly (string Group, (string Keys, string What)[] Rows)[] HelpSections =
    [
        ("모드", [
            ("i a I A o O", "입력 모드로 (커서 앞 · 뒤 · 줄 처음 · 줄 끝 · 아래 줄 · 위 줄)"),
            ("Esc · Ctrl+[", "normal 모드로"),
            ("v · V", "비주얼 (글자 · 줄)  —  선택 후 d x y c, o 반대쪽 끝"),
        ]),
        ("이동", [
            ("h j k l", "왼쪽 · 아래 · 위 · 오른쪽 (j k는 화면 줄 단위, 줄바꿈된 긴 줄도 한 줄씩)"),
            ("Ctrl+d · Ctrl+u", "반 화면 아래 · 위로 (화면과 커서가 같이 움직여요)"),
            ("zz · zt · zb", "현재 줄을 화면 중앙 · 맨 위 · 맨 아래로 (문서 끝에서도 화면 하단을 비우고 올려요)"),
            ("Space vw", "줄바꿈 켜기 · 끄기 (기본은 꺼짐)"),
            ("w W b B e E", "다음 단어 · 이전 단어 · 단어 끝 (대문자는 공백 기준)"),
            ("0 ^ $", "줄 처음 · 첫 글자 · 줄 끝"),
            ("gg G", "문서 처음 · 마지막 줄"),
        ]),
        ("편집", [
            ("d c y + 이동", "지우기 · 바꾸기 · 복사 (dw, cw, y$ …)"),
            ("dd cc yy", "줄 지우기 · 바꾸기 · 복사"),
            ("x X D C", "글자 지우기 · 앞 글자 · 줄 끝까지 지우기 · 바꾸기"),
            ("p P", "뒤 · 앞에 붙여넣기"),
            ("J", "아래 줄 합치기"),
            ("i · a + 대상", "텍스트 오브젝트 (diw, cab, yi\", vip …)  —  w W 단어, b ( ) 소괄호, B { } 중괄호, [ ] , < > , \" ' ` 따옴표, p 문단, s 문장, t 태그"),
            ("u · Ctrl+r", "실행 취소 · 다시 실행"),
            ($"Space su · {(OperatingSystem.IsMacOS() ? "Cmd+Shift+U" : "Ctrl+Shift+U")}", "특수문자 · 유니코드 검색 삽입 (예: u2026, 말줄임표, ellipsis)"),
        ]),
        ("hop (leader = Space)", [
            ("Space W", "화면의 단어로"),
            ("Space w", "현재 줄의 단어로"),
            ("Space l", "각 줄의 첫 글자로"),
            ("Space P", "패턴을 입력하고 Enter → 일치하는 곳으로"),
        ]),
        ("버퍼 · 파일", [
            ("Space ff", "파일 찾기 (작업 디렉터리, 퍼지 검색)"),
            ("Space fb", "버퍼 찾기 (퍼지 검색)"),
            ("Space e", "왼쪽 버퍼 목록 접기 · 펴기 (접으면 아이콘 줄, 다음 실행에도 유지)"),
            ("Space cd","작업 디렉터리 설정 (폴더 고르기, 다음 실행에도 유지)"),
            ("Ctrl+Tab · Ctrl+Shift+Tab", "다음 · 이전 버퍼 (왼쪽 목록 클릭도 됨)"),
            (OperatingSystem.IsMacOS() ? "Cmd+S" : "Ctrl+S", "저장"),
            ("Space e (편집 패널 밖에서)", "편집 패널로 포커스 (편집 패널 안에서는 목록 접기 · 펴기)"),
            (OperatingSystem.IsMacOS() ? "Cmd+1" : "Ctrl+1", "편집 패널로 포커스 (어디서든)"),
            ("팔레트", "파일 열기 · 새 파일 · 버퍼 닫기 · 파일 지우기"),
        ]),
        ("세션", [
            ("Space ss", "세션 저장 (이름을 물어요, 같은 이름은 덮어써요 · AI 대화도 함께 저장)"),
            ("Space sl", "세션 불러오기 (목록에서 고르기)"),
            ("Space sd", "세션 지우기"),
            ("last", "앱을 끄면 last로 자동 저장하고, 켜면 last를 열어요"),
        ]),
        ("AI 채팅 · QuickChat", [
            (OperatingSystem.IsMacOS() ? "Cmd+K" : "Ctrl+K", "QuickChat 열기 (선택 있으면 편집, 없으면 질문 모드 · Tab으로 모드 전환)"),
            ("Space aa · Space ae", "QuickChat 질문 모드 · 편집 모드 (스니펫 퍼지 선택 또는 직접 입력, u로 편집 취소)"),
            ("Space ac", "우측 별도 AI 채팅 패널 열기 · 닫기"),
            ("Space am", "AI 모델 · Effort 선택 (에이전트별 허용 범위 내에서 선택)"),
            ("Space as", "선택한 영역을 AI 채팅 컨텍스트 칩으로 첨부하고 입력창으로"),
            (OperatingSystem.IsMacOS() ? "Cmd+2 · Cmd+Shift+I" : "Ctrl+2 · Ctrl+Shift+I", "AI 채팅 입력창 포커스 (이미 포커스면 패널 닫기)"),
            (OperatingSystem.IsMacOS() ? "Cmd+B · Cmd+O · Cmd+M (채팅창)" : "Ctrl+B · Ctrl+O · Ctrl+M (채팅창)", "현재 파일 첨부 · 파일 골라 첨부 · 모델/Effort 선택 (Enter 전송, Shift+Enter 줄바꿈, Esc 편집기로)"),
        ]),
        ("앱", [
            ("E 아이콘 (상단 바)", "자주 쓰는 명령 메뉴"),
            ("이미지 패널", "오른쪽 칸: md 파일의 웹 이미지, 커서와 가까운 것이 가운데 (팔레트로 로그와 바꾸기, 이미지를 누르면 그 줄로)"),
            (OperatingSystem.IsMacOS() ? "Cmd+Shift+P" : "Ctrl+Shift+P", "명령어 팔레트 (한글·영문 이름 퍼지 검색)"),
            ("↑↓ · Ctrl+N/P · Enter", "팔레트·찾기 목록에서 고르기 · 실행"),
            ("칸 사이 드래그", "버퍼 목록 · 로그 창 폭 조정 (다음 실행에도 유지)"),
            ("F1 · ? (normal)", "이 안내"),
            ("F2", "IME 입력 전략 바꾸기 (디버그)"),
        ]),
    ];

    void InitHelp()
    {
        foreach (var (group, rows) in HelpSections)
        {
            HelpBody.Children.Add(new TextBlock { Text = group, FontWeight = FontWeight.Bold, Margin = new Thickness(0, 10, 0, 2) });
            foreach (var (keys, what) in rows)
            {
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("200,*") };
                row.Children.Add(new TextBlock { Text = keys, FontFamily = new FontFamily("Menlo, Consolas, monospace"), FontWeight = FontWeight.SemiBold });
                var desc = new TextBlock { Text = what, TextWrapping = TextWrapping.Wrap };
                Grid.SetColumn(desc, 1);
                row.Children.Add(desc);
                HelpBody.Children.Add(row);
            }
        }
        Help.AddHandler(KeyDownEvent, (_, e) =>
        {
            var key = KeyNormalizer.ResolveKey(e);
            if (key is Key.Escape or Key.Q or Key.F1 || e.KeySymbol == "?" || (key == Key.OemQuestion && e.KeyModifiers == KeyModifiers.Shift))
            {
                CloseHelp();
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
    }

    void OpenHelp()
    {
        ClosePalette(focusEditor: false);
        CloseQuickChat(focusEditor: false);
        SearchBar.IsVisible = false;
        _vim.SearchPreview = null;
        SettingsBox.IsVisible = false;
        Help.IsVisible = true;
        Help.Focus();
    }

    void CloseHelp()
    {
        Help.IsVisible = false;
        Editor.TextArea.Focus();
    }

    void ToggleHelp()
    {
        if (Help.IsVisible) CloseHelp();
        else OpenHelp();
    }
}
