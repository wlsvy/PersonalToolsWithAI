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
    public void DartSearchBecomesFeedItems()
    {
        const string url = "https://dart.fss.or.kr/dsab007/detailSearch.ax?textCrpCik=01506282&maxResults=30";
        Assert.True(HtmlList.Handles(url));
        Assert.False(HtmlList.Handles("https://dart.fss.or.kr/api/companyRSS.xml?crpCd=01506282"));

        var feed = HtmlList.Parse(url, new MemoryStream(Encoding.UTF8.GetBytes("""
            <table class="tbList"><tr><th>번호</th></tr>
            <tr><td>1</td><td class="tL"><a href="javascript:openCorpInfoNew('01506282')">
              데브캣
            </a></td><td class="tL"><a href="/dsaf001/main.do?rcpNo=20261130000434">
              감사보고서
              (2025.12)
            </a></td><td>데브캣</td><td>2026.11.30</td></tr>
            </table>
            """)));

        Assert.Equal("데브캣", feed.Title.Text);
        var item = Assert.Single(feed.Items);
        Assert.Equal("https://dart.fss.or.kr/dsaf001/main.do?rcpNo=20261130000434", item.Id);
        Assert.Equal("감사보고서 (2025.12)", item.Title.Text);
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.FromHours(9)), item.PublishDate);
    }

    [Fact]
    public void MtnReporterPageBecomesFeedItems()
    {
        const string url = "https://news.mtn.co.kr/reporter/%EC%84%9C%EC%A0%95%EA%B7%BC";
        Assert.True(HtmlList.Handles(url));
        Assert.False(HtmlList.Handles("https://news.mtn.co.kr/rss"));

        var feed = HtmlList.Parse(url, new MemoryStream(Encoding.UTF8.GetBytes("""
            <html><head><title>MTN NEWS - 서정근 기자</title></head><body>
            <ul><li><a href="/category-news/all">전체</a></li></ul>
            <ul><li><a href="/article/2026120811551248764"><figure><img src="x.jpg"/></figure>
              <h2>[단독]웹젠 &#x27;메틴2&#x27; IP 신작 개발</h2><p><span>웹젠이 신작 개발에 나섰다.</span></p>
              <time>2026-12-08 12:08:44</time></a></li></ul>
            </body></html>
            """)));

        Assert.Equal("MTN NEWS - 서정근 기자", feed.Title.Text);
        var item = Assert.Single(feed.Items);
        Assert.Equal("https://news.mtn.co.kr/article/2026120811551248764", item.Id);
        Assert.Equal("[단독]웹젠 '메틴2' IP 신작 개발", item.Title.Text);
        Assert.Equal(new DateTimeOffset(2026, 12, 8, 12, 8, 44, TimeSpan.FromHours(9)), item.PublishDate);
    }

    [Fact]
    public void KoreaKrPolicyNewsBecomesFeedItems()
    {
        const string url = "https://www.korea.kr/news/policyNewsList.do?smenu=EDS01";
        Assert.True(HtmlList.Handles(url));
        Assert.False(HtmlList.Handles("https://www.korea.kr/news/policyNewsView.do?newsId=148978419"));

        var feed = HtmlList.Parse(url, new MemoryStream(Encoding.UTF8.GetBytes("""
            <html><head><title>정책뉴스 | 뉴스 | 대한민국 정책브리핑</title></head><body>
            <div class="list_type"><ul><li><a href="/news/policyNewsView.do?newsId=148978419" onclick="goDetailView(); return false;">
              <span class="thumb"><img src="x.jpg"/></span>
              <span class="text"><strong>
                내년 집단기초연구에 4693억 투입…505개 과제 지원
              </strong><span class="lead">정부가 내년 …</span>
              <span class="source"><span>2026-12-21</span><span>과학기술정보통신부</span></span></span>
            </a></li></ul></div>
            <ul class="lst"><li><a href="/news/policyNewsView.do?newsId=148978125&pWise=mostViewNewsSub&pWiseSub=B5">많이 본 뉴스</a></li></ul>
            </body></html>
            """)));

        var item = Assert.Single(feed.Items);
        Assert.Equal("https://www.korea.kr/news/policyNewsView.do?newsId=148978419", item.Id);
        Assert.Equal("내년 집단기초연구에 4693억 투입…505개 과제 지원", item.Title.Text);
        Assert.Equal(new DateTimeOffset(2026, 12, 21, 0, 0, 0, TimeSpan.FromHours(9)), item.PublishDate);
    }

    [Fact]
    public void KasiSkyEventsBecomeOneItemPerEvent()
    {
        const string url = "https://astro.kasi.re.kr/kor/life/pageView/7";
        Assert.True(HtmlList.Handles(url));
        Assert.False(HtmlList.Handles("https://astro.kasi.re.kr/kor/life/pageView/9"));

        var feed = HtmlList.Parse(url, new MemoryStream(Encoding.UTF8.GetBytes("""
            <div class="ephemeris_top_tit">
              2026년 12월 천문현상
            </div>
            <table class="table ephemeris_table_list"><tbody>
            <tr><th><div class="day"><strong>01<span class="sr-only">일</span></strong></div></th>
              <td><ul class="notice"><li>달과 화성의 근접(3.4°) 04:32</li><li>하현 15:08</li></ul></td></tr>
            <tr><th><div class="day"><strong>02<span class="sr-only">일</span></strong></div></th>
              <td><ul class="notice"><li> </li></ul></td></tr>
            <tr><th><div class="day"><strong>14<span class="sr-only">일</span></strong></div></th>
              <td><ul class="notice"><li>쌍둥이자리 유성우 극대기(ZHR=150) (IMO 기준) 23:00</li></ul></td></tr>
            </tbody></table>
            """)));

        var items = feed.Items.ToList();
        Assert.Equal(3, items.Count);
        Assert.Equal("12/1 달과 화성의 근접(3.4°) 04:32", items[0].Title.Text);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 4, 32, 0, TimeSpan.FromHours(9)), items[0].PublishDate);
        Assert.Equal("12/14 쌍둥이자리 유성우 극대기(ZHR=150) (IMO 기준) 23:00", items[2].Title.Text);
        Assert.Equal(new DateTimeOffset(2026, 12, 14, 23, 0, 0, TimeSpan.FromHours(9)), items[2].PublishDate);
        Assert.Equal(url, items[2].Links[0].Uri.AbsoluteUri);
        Assert.Equal(3, items.Select(i => i.Id).Distinct().Count());
    }

    [Fact]
    public void FeedKindFollowsListRules()
    {
        static Feed F(string url) => new(1, url, "", "", "", 0, "", 0, "", "");
        Assert.Equal("html", F("https://news.mtn.co.kr/reporter/%EC%84%9C%EC%A0%95%EA%B7%BC").Kind);
        Assert.Equal("rss", F("https://www.hankyung.com/feed/all-news").Kind);
        Assert.Contains("\"kind\":\"html\"", System.Text.Json.JsonSerializer.Serialize(F("https://www.hankyung.com/mr"), System.Text.Json.JsonSerializerOptions.Web));
    }

    [Fact]
    public void EmptyListIsAnError() =>
        Assert.Throws<FormatException>(() => HtmlList.Parse("https://www.hankyung.com/mr", new MemoryStream("<html><body>바뀐 화면</body></html>"u8.ToArray())));
}
