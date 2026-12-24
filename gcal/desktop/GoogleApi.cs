using System.Buffers.Text;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Calendar.v3;
using Google.Apis.Gmail.v1;
using Google.Apis.Gmail.v1.Data;
using Google.Apis.Services;
using Google.Apis.Tasks.v1;
using Google.Apis.Util.Store;
using GTask = Google.Apis.Tasks.v1.Data.Task;

namespace GcalDesktop;

/// Day = date label on the first event of each day (shown above the row), null on the rest.
public sealed record EventRow(string? Day, string Time, string Title, string? Location);
public sealed record TaskRow(string Id, string Title, string? Due, bool Overdue);
public sealed record MailRow(string Id, string ThreadId, string From, string FromFull, string Subject, string Snippet, string When, bool Unread);

/// Google Calendar + Tasks + Gmail for the signed-in user. No UI types here, so the file moves into rss/desktop as is.
/// client_secret.json (OAuth client, type "Desktop app") sits in the project folder, gitignored, found by walking up
/// from the app dir like rss/desktop's Summarizer prompts. The token store stays in %LOCALAPPDATA%/gcal-desktop.
public sealed class GoogleApi
{
    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "gcal-desktop");
    static readonly string TokenDir = Path.Combine(Dir, "token");
    static readonly TimeSpan SignInTimeout = TimeSpan.FromMinutes(3);
    const string SecretFile = "client_secret.json";
    const string TaskList = "@default";
    // Token store key. ponytail: bump it whenever Scopes change so the next run asks for consent again
    // (a stored token keeps its old scopes and calls fail with 403 insufficient scopes).
    const string TokenUser = "user-gmail";
    static readonly string[] Scopes = [CalendarService.Scope.CalendarReadonly, TasksService.Scope.Tasks, GmailService.Scope.GmailModify];
    static readonly CultureInfo Ko = CultureInfo.GetCultureInfo("ko-KR");

    readonly SemaphoreSlim _authLock = new(1, 1);
    int _generation;
    CalendarService _calendar = null!;
    TasksService _tasks = null!;
    GmailService _gmail = null!;

    /// Fired right before opening the browser when an existing token expires or is revoked mid-session.
    public Action? Reauthenticating { get; set; }

    GoogleApi(UserCredential credential) => SetCredential(credential);

    void SetCredential(UserCredential credential)
    {
        var init = new BaseClientService.Initializer { HttpClientInitializer = credential, ApplicationName = "gcal-desktop" };
        _calendar = new CalendarService(init);
        _tasks = new TasksService(init);
        _gmail = new GmailService(init);
    }

    /// First run opens the browser for consent; later runs reuse the stored refresh token, or clear it and re-prompt
    /// automatically if the refresh token expired (e.g. 7-day Testing consent screen) or was revoked (`invalid_grant`).
    public static async Task<GoogleApi> SignIn(CancellationToken ct) =>
        new(await Authorize(ct, clearFirst: false));

    static async Task<UserCredential> Authorize(CancellationToken ct, bool clearFirst)
    {
        var path = SecretPath() ?? throw new FileNotFoundException($"OAuth 클라이언트 파일 {SecretFile}을 프로젝트 폴더(.csproj 옆)에 두세요.");
        var secrets = (await GoogleClientSecrets.FromFileAsync(path, ct)).Secrets;
        var store = new FileDataStore(TokenDir, true);
        if (clearFirst) await store.ClearAsync();
        var credential = await GoogleWebAuthorizationBroker.AuthorizeAsync(secrets, Scopes, TokenUser, ct, store);
        if (!clearFirst && credential.Token.IsStale)
        {
            try
            {
                if (!await credential.RefreshTokenAsync(ct))
                    return await Authorize(ct, clearFirst: true);
            }
            catch (Exception ex) when (IsTokenExpired(ex))
            {
                return await Authorize(ct, clearFirst: true);
            }
        }
        return credential;
    }

    internal static bool IsTokenExpired(Exception ex) => ex switch
    {
        TokenResponseException t => t.Error?.Error is "invalid_grant" or "unauthorized_client",
        Google.GoogleApiException { HttpStatusCode: HttpStatusCode.Unauthorized } => true,
        AggregateException a => a.InnerExceptions.Any(IsTokenExpired),
        _ => ex.InnerException != null && IsTokenExpired(ex.InnerException),
    };

    async Task<T> Call<T>(Func<Task<T>> work, CancellationToken ct)
    {
        var gen = Volatile.Read(ref _generation);
        try
        {
            return await work();
        }
        catch (Exception ex) when (IsTokenExpired(ex))
        {
            await Reauthorize(gen, ct);
            return await work();
        }
    }

    Task CallVoid(Func<Task> work, CancellationToken ct) =>
        Call(async () => { await work(); return 0; }, ct);

    async Task Reauthorize(int failedGen, CancellationToken ct)
    {
        await _authLock.WaitAsync(ct);
        try
        {
            if (_generation != failedGen) return; // a concurrent call already signed in again
            Reauthenticating?.Invoke();
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(SignInTimeout);
            SetCredential(await Authorize(cts.Token, clearFirst: true));
            Interlocked.Increment(ref _generation);
        }
        finally
        {
            _authLock.Release();
        }
    }

    static string? SecretPath()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            foreach (var p in new[] { Path.Combine(d.FullName, SecretFile), Path.Combine(d.FullName, "gcal", "desktop", SecretFile) })
                if (File.Exists(p)) return p; // second form: hosts elsewhere in the repo (rss/desk) share the one secret
        return null;
    }

    /// Primary calendar, today 00:00 through the next `days` days, one flat list (selectable like tasks) labelled by local date.
    public Task<List<EventRow>> Events(int days, CancellationToken ct) => Call(async () =>
    {
        var from = DateTimeOffset.Now.Date;
        var req = _calendar.Events.List("primary");
        req.TimeMinDateTimeOffset = from;
        req.TimeMaxDateTimeOffset = from.AddDays(days);
        req.SingleEvents = true;
        req.OrderBy = EventsResource.ListRequest.OrderByEnum.StartTime;
        req.MaxResults = 250; // ponytail: one page; add PageToken paging if a week ever holds more
        var items = (await req.ExecuteAsync(ct)).Items ?? [];
        return items
            .Select(e =>
            {
                // All-day events have Date ("yyyy-MM-dd") instead of DateTime.
                var at = e.Start.DateTimeDateTimeOffset?.ToLocalTime().DateTime;
                var day = at?.Date ?? DateTime.ParseExact(e.Start.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                return (Day: day, Time: at?.ToString("HH:mm") ?? "종일", Title: e.Summary ?? "(제목 없음)", e.Location);
            })
            .GroupBy(x => x.Day)
            .SelectMany(g => g.Select((x, i) => new EventRow(i == 0 ? g.Key.ToString("M/d (ddd)", Ko) : null, x.Time, x.Title, x.Location)))
            .ToList();
    }, ct);

    static readonly Regex MdLink = new(@"\[[^\]]*\]\((https?://[^\s)]+)\)");
    static readonly Regex BareUrl = new(@"https?://[!-~]+"); // printable ASCII: stops at spaces and Korean ("…/c에서")

    /// URL in a title: a markdown link's target first ("[글](url)"), else the first bare http(s) URL without trailing
    /// punctuation or an unopened ")"/"]". null when there is none.
    internal static string? LinkIn(string text)
    {
        if (MdLink.Match(text) is { Success: true } md) return md.Groups[1].Value;
        if (BareUrl.Match(text) is not { Success: true } bare) return null;
        var url = bare.Value;
        while (url.Length > 0 && (".,;:!?'\"<>".Contains(url[^1])
               || url[^1] == ')' && url.Count(c => c == ')') > url.Count(c => c == '(')
               || url[^1] == ']' && url.Count(c => c == ']') > url.Count(c => c == '[')))
            url = url[..^1];
        return url;
    }

    /// Open tasks of the default list: overdue first (oldest due first), then the list's own order.
    public Task<List<TaskRow>> Tasks(CancellationToken ct) => Call(async () =>
    {
        var req = _tasks.Tasks.List(TaskList);
        req.ShowCompleted = false;
        req.MaxResults = 100; // ponytail: one page; add paging past 100 open tasks
        var items = (await req.ExecuteAsync(ct)).Items ?? [];
        return items
            .Select(t => (Task: t, Due: DueDate(t.Due)))
            .Select(x => (x.Task, x.Due, Group: DueGroup(x.Due, DateTime.Today)))
            .OrderBy(x => x.Group)
            .ThenBy(x => x.Group == 1 ? null : x.Due) // overdue and future: by date; the rest keep Google's order
            .ThenBy(x => x.Task.Position, StringComparer.Ordinal)
            .Select(x => new TaskRow(x.Task.Id, x.Task.Title ?? "", x.Due?.ToString("M/d", Ko), x.Group == 0))
            .ToList();
    }, ct);

    /// Sort group: 0 overdue, 1 due today or no due date, 2 due later (bottom).
    internal static int DueGroup(DateTime? due, DateTime today) => due < today ? 0 : due > today ? 2 : 1;

    /// Tasks API keeps only the date: "2026-12-10T00:00:00.000Z" means Dec 10 whatever the time zone, so read it as UTC.
    internal static DateTime? DueDate(string? due) =>
        due == null ? null : DateTimeOffset.Parse(due, CultureInfo.InvariantCulture).UtcDateTime.Date;

    public Task AddTask(string title, CancellationToken ct) =>
        CallVoid(() => _tasks.Tasks.Insert(new GTask { Title = title }, TaskList).ExecuteAsync(ct), ct);

    public Task Complete(string id, CancellationToken ct) =>
        CallVoid(() => _tasks.Tasks.Patch(new GTask { Status = "completed" }, TaskList, id).ExecuteAsync(ct), ct);

    /// Latest inbox messages, read and unread, newest first.
    public Task<List<MailRow>> Mails(int count, CancellationToken ct) => Call(async () =>
    {
        var gmail = _gmail;
        var req = gmail.Users.Messages.List("me");
        req.LabelIds = "INBOX";
        req.MaxResults = count;
        var ids = (await req.ExecuteAsync(ct)).Messages ?? [];
        // One metadata call per message, 10 at a time: Gmail allows ~50 get calls per second per user.
        var messages = new Message[ids.Count];
        await Parallel.ForEachAsync(Enumerable.Range(0, ids.Count), new ParallelOptions { MaxDegreeOfParallelism = 10, CancellationToken = ct }, async (i, token) =>
        {
            var get = gmail.Users.Messages.Get("me", ids[i].Id);
            get.Format = UsersResource.MessagesResource.GetRequest.FormatEnum.Metadata;
            get.MetadataHeaders = new[] { "From", "Subject" };
            messages[i] = await get.ExecuteAsync(token);
        });
        return messages.Select(ToRow).ToList();
    }, ct);

    static MailRow ToRow(Message m)
    {
        string Header(string name) => m.Payload?.Headers?.FirstOrDefault(h => h.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value ?? "";
        var at = DateTimeOffset.FromUnixTimeMilliseconds(m.InternalDate ?? 0).ToLocalTime();
        var when = at.Date == DateTime.Today ? at.ToString("HH:mm") : at.ToString("M/d", Ko);
        var subject = Header("Subject");
        return new MailRow(m.Id, m.ThreadId, SenderName(Header("From")), Header("From"), subject == "" ? "(제목 없음)" : subject,
            System.Net.WebUtility.HtmlDecode(m.Snippet ?? ""), when, m.LabelIds?.Contains("UNREAD") == true);
    }

    static GoogleApi()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); // euc-kr / ks_c_5601-1987 mail bodies
        System.Diagnostics.Debug.Assert(HtmlToText("<style>x{}</style><p>a&amp;b</p><div>c<br>d</div>") == "a&b\nc\nd");
        System.Diagnostics.Debug.Assert(SenderName("\"Kim, J\" <a@b.c>") == "Kim, J");
        System.Diagnostics.Debug.Assert(SenderName("<a@b.c>") == "a@b.c");
        System.Diagnostics.Debug.Assert(SenderName("a@b.c") == "a@b.c");
        System.Diagnostics.Debug.Assert(DueGroup(new(2026, 1, 1), new(2026, 1, 2)) == 0 && DueGroup(null, new(2026, 1, 2)) == 1
            && DueGroup(new(2026, 1, 2), new(2026, 1, 2)) == 1 && DueGroup(new(2026, 1, 3), new(2026, 1, 2)) == 2);
        System.Diagnostics.Debug.Assert(LinkIn("읽기 [글](https://a.b/c?d=1) 끝") == "https://a.b/c?d=1");
        System.Diagnostics.Debug.Assert(LinkIn("[https://x.y](https://a.b)") == "https://a.b");
        System.Diagnostics.Debug.Assert(LinkIn("읽기 https://a.b/c.") == "https://a.b/c");
        System.Diagnostics.Debug.Assert(LinkIn("(https://en.wikipedia.org/wiki/A_(b))") == "https://en.wikipedia.org/wiki/A_(b)");
        System.Diagnostics.Debug.Assert(LinkIn("https://a.b/c에서 보기") == "https://a.b/c");
        System.Diagnostics.Debug.Assert(LinkIn("링크 없음 [글](없음)") == null);
        System.Diagnostics.Debug.Assert(IsTokenExpired(new TokenResponseException(new TokenErrorResponse { Error = "invalid_grant" })));
        System.Diagnostics.Debug.Assert(IsTokenExpired(new AggregateException(new TokenResponseException(new TokenErrorResponse { Error = "unauthorized_client" }))));
        System.Diagnostics.Debug.Assert(!IsTokenExpired(new TokenResponseException(new TokenErrorResponse { Error = "invalid_client" })));
    }

    /// "Name <a@b.c>" → Name; a bare address stays as is.
    internal static string SenderName(string from)
    {
        var lt = from.IndexOf('<');
        var name = lt >= 0 ? from[..lt].Trim().Trim('"') : from.Trim();
        return name == "" ? from.Trim('<', '>', ' ') : name;
    }

    /// Plain-text body: the text/plain part if any, else the text/html part with tags stripped.
    public Task<string> Body(string id, CancellationToken ct) => Call(async () =>
    {
        var get = _gmail.Users.Messages.Get("me", id);
        get.Format = UsersResource.MessagesResource.GetRequest.FormatEnum.Full;
        var parts = Flatten((await get.ExecuteAsync(ct)).Payload).Where(p => p.Body?.Data != null).ToList();
        if (parts.FirstOrDefault(p => p.MimeType == "text/plain") is { } plain) return Decode(plain).Trim();
        return parts.FirstOrDefault(p => p.MimeType == "text/html") is { } html ? HtmlToText(Decode(html)) : "(본문 없음)";
    }, ct);

    static IEnumerable<MessagePart> Flatten(MessagePart p) => [p, .. (p.Parts ?? []).SelectMany(Flatten)];

    /// Gmail returns the part's raw bytes (base64url), in the charset from its Content-Type; UTF-8 when unknown.
    static string Decode(MessagePart p)
    {
        var bytes = Base64Url.DecodeFromChars(p.Body.Data);
        var type = p.Headers?.FirstOrDefault(h => h.Name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))?.Value ?? "";
        var charset = Regex.Match(type, """charset="?([^";\s]+)""", RegexOptions.IgnoreCase).Groups[1].Value;
        try { return (charset == "" ? Encoding.UTF8 : Encoding.GetEncoding(charset)).GetString(bytes); }
        catch (ArgumentException) { return Encoding.UTF8.GetString(bytes); }
    }

    // ponytail: regex tag stripping, no layout; swap in AngleSharp (rss server already uses it) if mails read badly
    internal static string HtmlToText(string html)
    {
        var s = Regex.Replace(html, @"<(style|script|head)\b.*?</\1>", "", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"<br\s*/?>|</(p|div|tr|li|h[1-6]|table)>", "\n", RegexOptions.IgnoreCase);
        s = WebUtility.HtmlDecode(Regex.Replace(s, "<[^>]+>", ""));
        // Newsletters pad previews with nbsp / zero-width joiners; collapse them with ordinary spaces.
        var lines = s.Split('\n').Select(l => Regex.Replace(l, @"[ \t ‌͏]+", " ").Trim());
        return Regex.Replace(string.Join('\n', lines), @"\n{3,}", "\n\n").Trim();
    }

    /// One batchModify call (up to 1000 ids).
    public Task SetRead(IEnumerable<string> ids, bool read, CancellationToken ct)
    {
        var body = new BatchModifyMessagesRequest { Ids = ids.ToList() };
        if (read) body.RemoveLabelIds = ["UNREAD"];
        else body.AddLabelIds = ["UNREAD"];
        return CallVoid(() => _gmail.Users.Messages.BatchModify(body, "me").ExecuteAsync(ct), ct);
    }

    /// Moves to Trash (Gmail empties it after 30 days), 10 at a time. batchDelete would skip the Trash and
    /// needs the full mail.google.com scope.
    public Task Trash(IEnumerable<string> ids, CancellationToken ct)
    {
        var list = ids.ToList();
        return CallVoid(() =>
        {
            var gmail = _gmail;
            return Parallel.ForEachAsync(list, new ParallelOptions { MaxDegreeOfParallelism = 10, CancellationToken = ct },
                async (id, token) => await gmail.Users.Messages.Trash("me", id).ExecuteAsync(token));
        }, ct);
    }
}
