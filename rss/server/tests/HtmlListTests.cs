using System.Text;

namespace RssServer.Tests;

public class HtmlListTests
{
    [Fact]
    public void HankyungListBecomesFeedItems()
    {
        const string url = "https://www.hankyung.com/premium9/0102001";
        Assert.True(HtmlList.Handles(url));
        Assert.True(HtmlList.Handles("https://www.hankyung.com/mr"));
        Assert.False(HtmlList.Handles("https://www.hankyung.com/feed/all-news"));

        var feed = HtmlList.Parse(url, new MemoryStream(Encoding.UTF8.GetBytes("""
            <html><head><title>PREMIUM9 | 한국경제</title></head><body>
            <div class="news-item"><h2 class="news-tit"><a href="/article/1i">첫 글</a></h2><span class="date">2026.12.03 08:21</span></div>
            <div class="news-item"><h2 class="news-tit"><a href="https://www.hankyung.com/article/2">둘째 글</a></h2><span class="date">2026.12.02</span></div>
            <div class="news-item"><h2 class="news-tit"><a href="/article/1i">중복</a></h2><span class="date">수시</span></div>
            </body></html>
            """)));

        Assert.Equal("PREMIUM9 | 한국경제", feed.Title.Text);
        var items = feed.Items.ToList();
        Assert.Equal(2, items.Count);
        Assert.Equal("https://www.hankyung.com/article/1i", items[0].Id);
        Assert.Equal("첫 글", items[0].Title.Text);
        Assert.Equal(new DateTimeOffset(2026, 12, 3, 8, 21, 0, TimeSpan.FromHours(9)), items[0].PublishDate);
        Assert.Equal(new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.FromHours(9)), items[1].PublishDate);
    }

    [Fact]
    public void EmptyListIsAnError() =>
        Assert.Throws<FormatException>(() => HtmlList.Parse("https://www.hankyung.com/mr", new MemoryStream("<html><body>바뀐 화면</body></html>"u8.ToArray())));
}
