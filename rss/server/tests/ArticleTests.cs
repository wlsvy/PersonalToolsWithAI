using System.Text;

namespace RssServer.Tests;

public class ArticleTests
{
    static string Extract(string html) => Article.Extract(new MemoryStream(Encoding.UTF8.GetBytes(html)));

    [Fact]
    public void PrefersArticleBodyThenLargestArticleThenBody()
    {
        // schema.org articleBody wins even when another block is longer.
        Assert.Equal("<p>본문</p>", Extract("""
            <html><body><nav>메뉴 메뉴 메뉴 메뉴</nav><div class="side">아주 긴 사이드 텍스트 아주 긴 사이드 텍스트</div>
            <div itemprop="articleBody"><p>본문</p><script>x()</script></div></body></html>
            """));
        Assert.Equal("<p>long long long</p>", Extract("<body><article><p>short</p></article><article><p>long long long</p></article></body>"));
        // Korean news body id beats an <article> that also holds the headline and share buttons.
        Assert.Equal("<p>기사</p>", Extract("""<body><article><h1>제목</h1><div>기사 스크랩 로그인하고 이용해 보세요</div><div id="articletxt"><p>기사</p></div></article></body>"""));
        Assert.StartsWith(Article.PaywallTop, Extract("""<body><div id="articletxt"><p>앞부분</p><break></break></div><div class="paywall paywall-login">구독하세요</div></body>"""));
        Assert.Equal("<p>plain</p>", Extract("<body><header>top</header><p>plain</p><footer>bottom</footer></body>"));
    }
}
