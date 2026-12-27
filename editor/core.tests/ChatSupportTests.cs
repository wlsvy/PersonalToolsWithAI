using EditorCore;

public class ChatSupportTests
{
    [Fact]
    public void SnippetsParseModesAndExpandSelection()
    {
        var list = ChatSnippets.Parse("""
            설명 줄
            ## [ask] 뜻 풀이
            "{selection}" 설명해줘

            ## [edit] 다듬기
            간결하게 고쳐줘

            ## 빈 스니펫

            ## 일반 항목
            요약해줘
            """);

        Assert.Equal(3, list.Count);
        Assert.Equal(new ChatSnippet("뜻 풀이", "\"{selection}\" 설명해줘", QuickChatMode.Ask), list[0]);
        Assert.Equal(new ChatSnippet("다듬기", "간결하게 고쳐줘", QuickChatMode.Edit), list[1]);
        Assert.Equal(new ChatSnippet("일반 항목", "요약해줘", null), list[2]);

        var (inlined, hadPlaceholder) = ChatSnippets.Expand(list[0].Prompt, "비동기");
        Assert.True(hadPlaceholder);
        Assert.Equal("\"비동기\" 설명해줘", inlined);

        var (plain, hadPlaceholder2) = ChatSnippets.Expand(list[1].Prompt, "원문");
        Assert.False(hadPlaceholder2);
        Assert.Equal("간결하게 고쳐줘", plain);
    }

    [Fact]
    public void ClipboardTokenIsReplacedAndNeverReExpanded()
    {
        var (text, inlined) = ChatSnippets.Expand("번역: {clipboard} / {selection}", "{clipboard}", "클립 {selection}");
        Assert.True(inlined);
        Assert.Equal("번역: 클립 {selection} / {clipboard}", text);

        var (noClip, _) = ChatSnippets.Expand("요약: {clipboard}", null, "");
        Assert.Equal("요약: {clipboard}", noClip);
    }

    [Fact]
    public void DefaultSnippetsCoverAskAndEdit()
    {
        var defaults = ChatSnippets.Parse(ChatSnippets.DefaultMarkdown);
        Assert.Contains(defaults, s => s.Mode == QuickChatMode.Ask);
        Assert.Contains(defaults, s => s.Mode == QuickChatMode.Edit);
    }

    [Fact]
    public void AskAndEditPromptsWrapSectionsCleanly()
    {
        var ask = ChatPrompt.BuildAskInput(
            [("plan.md", "# 제목")],
            [("첫 질문", "첫 답변")],
            "다음 질문");
        Assert.Contains("<item source=\"plan.md\">", ask);
        Assert.Contains("<q>첫 질문</q>", ask);
        Assert.Contains("<question>\n다음 질문\n</question>", ask);

        var edit = ChatPrompt.BuildEditInput("notes.md:4-6", "원래 문장", "앞뒤 맥락", "다듬어줘");
        Assert.Contains("<file>notes.md:4-6</file>", edit);
        Assert.Contains("<target>\n원래 문장\n</target>", edit);
        Assert.Contains("<instruction>\n다듬어줘\n</instruction>", edit);
    }

    [Fact]
    public void SplitBlocksSeparatesProseAndCodeFences()
    {
        var blocks = ChatMarkdown.SplitBlocks("설명 문단\n\n```csharp\nvar x = 1;\n```\n\n마무리");
        Assert.Equal(3, blocks.Count);
        Assert.Equal(new ChatBlock(false, "", "설명 문단"), blocks[0]);
        Assert.Equal(new ChatBlock(true, "csharp", "var x = 1;"), blocks[1]);
        Assert.Equal(new ChatBlock(false, "", "마무리"), blocks[2]);
    }

    [Fact]
    public void UnwrapEditOutputStripsAccidentalOuterFenceOnly()
    {
        Assert.Equal("고친 문장\n둘째 줄", ChatMarkdown.UnwrapEditOutput("```markdown\n고친 문장\n둘째 줄\n```", "원래 문장"));
        // Keep fences when the original selection itself was a fenced code block.
        Assert.Equal("```cs\nx\n```", ChatMarkdown.UnwrapEditOutput("```cs\nx\n```", "```cs\ny\n```"));
        // Keep mixed prose + multiple fences untouched.
        var multi = "```a\n1\n```\n중간\n```b\n2\n```";
        Assert.Equal(multi, ChatMarkdown.UnwrapEditOutput(multi, "원문"));
    }

    [Fact]
    public void ExtractAgyResponseReadsFinalResultEvent()
    {
        var ndjson = """
            {"event":"assistant","message":{"content":"진행 중"}}
            {"event":"result","result":{"status":"SUCCESS","response":"  최종 답변입니다.  "}}
            """;
        Assert.Equal("최종 답변입니다.", ChatMarkdown.ExtractAgyResponse(ndjson));
    }

    [Fact]
    public void ToInlineRunsStripsMarkersAndStylesMarkdown()
    {
        var runs = ChatMarkdown.ToInlineRuns("## 제목 `코드`\n- **굵게**와 [링크](https://example.com)\n> 인용");

        Assert.Contains(runs, r => r.Text == "제목 " && r.HeadingLevel == 2 && r.Bold);
        Assert.Contains(runs, r => r.Text == "코드" && r.HeadingLevel == 2 && r.Code);
        Assert.Contains(runs, r => r.Text == "•" && r.ListMarker);
        Assert.Contains(runs, r => r.Text == "굵게" && r.Bold);
        Assert.Contains(runs, r => r.Text == "링크" && r.Link);
        Assert.Contains(runs, r => r.Text == "인용" && r.Quote);
        Assert.DoesNotContain(runs, r => r.Text.Contains("##") || r.Text.Contains("**") || r.Text.Contains("https://"));
    }

    [Fact]
    public void ChatTurnAgentRoundTripsAndLegacyJsonDefaultsToNull()
    {
        var turn = new ChatTurn { Question = "안녕", Answer = "반가워요", Agent = "antigravity", ModelBadge = "Neon · high" };
        var json = System.Text.Json.JsonSerializer.Serialize(turn);
        var restored = System.Text.Json.JsonSerializer.Deserialize<ChatTurn>(json);
        Assert.NotNull(restored);
        Assert.Equal("antigravity", restored.Agent);
        Assert.Equal("Neon · high", restored.ModelBadge);

        var legacy = System.Text.Json.JsonSerializer.Deserialize<ChatTurn>("""{"Question":"질문","Answer":"답변"}""");
        Assert.NotNull(legacy);
        Assert.Null(legacy.Agent);
        Assert.Null(legacy.ModelBadge);
    }

    [Fact]
    public void AgentCatalogClampsUnsupportedEffortsAndResolvesCliFlags()
    {
        var carbon = ChatAgentCatalog.ResolveModel("antigravity", "gemini-4-carbon");
        Assert.Equal("high", ChatAgentCatalog.ClampEffort(carbon, "xhigh"));
        Assert.Equal("high", ChatAgentCatalog.ClampEffort(carbon, "max"));
        Assert.Null(ChatAgentCatalog.ClampEffort(carbon, "default"));

        var orch = ChatAgentCatalog.ResolveModel("antigravity", "orchestrator-neon");
        Assert.Null(ChatAgentCatalog.ClampEffort(orch, "high"));

        var (heliumCli, heliumEff, heliumBadge) = ChatAgentCatalog.ResolveInvocation("antigravity", "gemini-helium", "xhigh");
        Assert.Equal("gemini-helium-xhigh", heliumCli);
        Assert.Null(heliumEff);
        Assert.Equal("Helium · xhigh", heliumBadge);

        var (neonDef, _, neonBadge) = ChatAgentCatalog.ResolveInvocation("antigravity", null, null);
        Assert.Equal("gemini-4-neon-medium", neonDef);
        Assert.Equal("Neon", neonBadge);

        var (opusCli, opusEff, opusBadge) = ChatAgentCatalog.ResolveInvocation("claude", "opus", "xhigh");
        Assert.Equal("opus", opusCli);
        Assert.Equal("xhigh", opusEff);
        Assert.Equal("Opus · xhigh", opusBadge);

        var (editModel, editEffort, editBadge) = ChatAgentCatalog.ResolveInvocation("claude", "opus", "max", forEdit: true);
        Assert.Equal("sonnet", editModel);
        Assert.Null(editEffort);
        Assert.Equal("Sonnet", editBadge);
    }
}
