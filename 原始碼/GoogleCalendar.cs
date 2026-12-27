using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DeskNotes;

/// <summary>Google Calendar API v3。</summary>
internal sealed class GoogleCalendar(HttpClient http, GoogleAuth auth, string root = "https://www.googleapis.com/calendar/v3") : ICalendarService
{
    public string SeriesMoveError => "";
    public bool SilentGuests => true;

    public async Task<SyncResult> SyncAsync(DateTime from, DateTime to, IReadOnlyCollection<string> hidden, CancellationToken ct = default)
    {
        var cals = await GetCalendarsAsync(ct);
        // 單一行事曆讀取失敗時，其他行事曆照常更新；登入或 API 的問題則整個停止
        var results = await Task.WhenAll(cals.Where(c => !hidden.Contains(c.Id)).Select(async c =>
        {
            try { return (c.Id, events: await GetEventsAsync(c.Id, from, to, ct)); }
            catch (FriendlyException e) when (e.Reason is FriendlyException.Kind.Other or FriendlyException.Kind.Changed) { return (c.Id, events: (List<EventItem>?)null); }
        }));
        return new(cals, [.. results.SelectMany(r => r.events ?? [])], [.. results.Where(r => r.events == null).Select(r => r.Id)]);
    }

    static string Esc(string s) => Uri.EscapeDataString(s);
    static string Rfc(DateTime local) => new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), TimeZoneInfo.Local.GetUtcOffset(local)).ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
    static string Day(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    static readonly string Zone = TimeZoneInfo.TryConvertWindowsIdToIanaId(TimeZoneInfo.Local.Id, out var z) ? z : TimeZoneInfo.Local.HasIanaId ? TimeZoneInfo.Local.Id : "Asia/Taipei";

    async Task<JsonNode?> SendAsync(HttpMethod method, string path, JsonNode? body = null, string etag = "", CancellationToken ct = default)
    {
        for (int attempt = 0; ; attempt++)
        {
            using var req = new HttpRequestMessage(method, root + path);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await auth.AccessTokenAsync(attempt > 0, ct));
            if (etag != "") req.Headers.TryAddWithoutValidation("If-Match", etag);
            if (body != null) req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            using var res = await http.SendAsync(req, ct);
            string text = await res.Content.ReadAsStringAsync(ct);
            if (res.IsSuccessStatusCode) return text == "" ? null : JsonNode.Parse(text);
            if (res.StatusCode == HttpStatusCode.Unauthorized && attempt == 0) continue;
            throw Explain(res.StatusCode, text);
        }
    }

    static FriendlyException Explain(HttpStatusCode code, string text)
    {
        string all = "";
        try { all = JsonNode.Parse(text)?["error"]?.ToJsonString() ?? ""; } catch { }
        if (all.Contains("accessNotConfigured") || all.Contains("SERVICE_DISABLED")) return new("這個 Google 專案還沒有啟用 Calendar API。請按「重新連結」，完成第 3 步。剛啟用的話請等幾分鐘。", FriendlyException.Kind.ApiDisabled);
        return code switch
        {
            HttpStatusCode.Unauthorized => new("Google 登入已失效，請重新連結帳號。", FriendlyException.Kind.NeedLogin),
            HttpStatusCode.PreconditionFailed => new("這個活動剛剛在別的地方被修改過。已重新讀取，請確認後再改一次。", FriendlyException.Kind.Changed),
            HttpStatusCode.NotFound or HttpStatusCode.Gone => new("找不到這個活動，可能已經在別的地方刪除。", FriendlyException.Kind.Changed),
            HttpStatusCode.TooManyRequests => new("Google 暫時限制了讀取次數，請稍後再試。"),
            HttpStatusCode.Forbidden when all.Contains("rateLimit", StringComparison.OrdinalIgnoreCase) => new("Google 暫時限制了讀取次數，請稍後再試。"),
            HttpStatusCode.Forbidden => new("你的帳號沒有修改這個活動或行事曆的權限。"),
            HttpStatusCode.BadRequest => new("Google 不接受這個活動的內容，請檢查日期和時間。"),
            _ => new($"Google 行事曆沒有正常回應（{(int)code}），請稍後再試。"),
        };
    }

    async Task<List<JsonNode>> PagesAsync(string path, CancellationToken ct)
    {
        var all = new List<JsonNode>(); string token = "";
        do
        {
            var page = await SendAsync(HttpMethod.Get, path + (token == "" ? "" : "&pageToken=" + Esc(token)), ct: ct);
            foreach (var i in page?["items"]?.AsArray() ?? []) if (i != null) all.Add(i);
            token = page?["nextPageToken"]?.GetValue<string>() ?? "";
        } while (token != "");
        return all;
    }

    static string Str(JsonNode? n, string key) => n?[key]?.GetValue<string>() ?? "";
    static bool Flag(JsonNode? n, string key) => n?[key]?.GetValue<bool>() ?? false;

    async Task<List<CalendarInfo>> GetCalendarsAsync(CancellationToken ct = default) =>
        [.. (await PagesAsync("/users/me/calendarList?maxResults=250", ct))
            .Where(c => Str(c, "accessRole") != "freeBusyReader")
            .Select(c => new CalendarInfo(Str(c, "id"), Str(c, "summaryOverride") is { Length: > 0 } s ? s : Str(c, "summary"), Str(c, "backgroundColor"), Str(c, "accessRole") is "owner" or "writer", Flag(c, "primary")))
            .OrderByDescending(c => c.Primary).ThenByDescending(c => c.CanWrite)];

    async Task<List<EventItem>> GetEventsAsync(string calendarId, DateTime from, DateTime to, CancellationToken ct = default)
    {
        var items = await PagesAsync($"/calendars/{Esc(calendarId)}/events?singleEvents=true&orderBy=startTime&maxResults=250&timeMin={Esc(Rfc(from))}&timeMax={Esc(Rfc(to))}", ct);
        return [.. items.Where(i => Str(i, "status") != "cancelled" && Str(i, "eventType") != "workingLocation" && i["start"] != null).Select(i => Read(i, calendarId))];
    }

    static (DateTime time, bool allDay) When(JsonNode? n) => Str(n, "date") is { Length: > 0 } d
        ? (DateTime.ParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture), true)
        : (Local(DateTimeOffset.Parse(Str(n, "dateTime"), CultureInfo.InvariantCulture)), false);
    static DateTime Local(DateTimeOffset t) => DateTime.SpecifyKind(TimeZoneInfo.ConvertTime(t, TimeZoneInfo.Local).DateTime, DateTimeKind.Unspecified);

    internal static EventItem Read(JsonNode i, string calendarId)
    {
        var (start, allDay) = When(i["start"]);
        var end = i["end"] != null ? When(i["end"]).time : start;
        return new EventItem
        {
            Id = Str(i, "id"), CalendarId = calendarId, Title = Str(i, "summary"), Location = Str(i, "location"), Notes = Str(i, "description"),
            AllDay = allDay, Start = start, End = end, SeriesId = Str(i, "recurringEventId"), ETag = Str(i, "etag"), Link = Str(i, "htmlLink"),
            HasGuests = i["attendees"] is JsonArray { Count: > 0 }, Locked = Str(i, "eventType") is "birthday" or "fromGmail",
        };
    }

    static JsonObject Time(DateTime t, bool allDay) => allDay
        ? new() { ["date"] = Day(t), ["dateTime"] = null, ["timeZone"] = null }
        : new() { ["dateTime"] = Rfc(t), ["timeZone"] = Zone, ["date"] = null };

    static string EventPath(string calendar, string id) => $"/calendars/{Esc(calendar)}/events/{Esc(id)}";

    public Task AddAsync(EventItem e) => SendAsync(HttpMethod.Post, $"/calendars/{Esc(e.CalendarId)}/events", new JsonObject
    {
        ["summary"] = e.Title, ["location"] = e.Location, ["description"] = e.Notes, ["start"] = Time(e.Start, e.AllDay), ["end"] = Time(e.End, e.AllDay),
    });

    public async Task UpdateAsync(EventItem a, EventItem b, bool series)
    {
        var p = new JsonObject();
        if (a.Title != b.Title) p["summary"] = b.Title;
        if (a.Location != b.Location) p["location"] = b.Location;
        if (a.Notes != b.Notes) p["description"] = b.Notes;
        bool moved = a.Start != b.Start || a.End != b.End || a.AllDay != b.AllDay;
        if (!series || !a.IsSeries)
        {
            if (moved) { p["start"] = Time(b.Start, b.AllDay); p["end"] = Time(b.End, b.AllDay); }
            if (p.Count > 0) await SendAsync(HttpMethod.Patch, EventPath(a.CalendarId, a.Id), p, a.ETag);
            return;
        }
        // 整個系列：把這一次的時間差套到系列的第一次。換日期會和重複規則衝突，所以只允許改時間。
        if (moved && (a.AllDay || b.AllDay || a.Start.Date != b.Start.Date)) throw new FriendlyException("修改整個系列時只能調整時間，不能更換日期或改成全天。請選「只改這一次」，或到 Google 行事曆修改。");
        var master = await SendAsync(HttpMethod.Get, EventPath(a.CalendarId, a.SeriesId));
        if (moved)
        {
            JsonObject Shift(DateTimeOffset t) => new() { ["dateTime"] = t.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture), ["timeZone"] = Str(master!["start"], "timeZone") is { Length: > 0 } s ? s : Zone };
            var first = DateTimeOffset.Parse(Str(master!["start"], "dateTime"), CultureInfo.InvariantCulture) + (b.Start - a.Start);
            p["start"] = Shift(first); p["end"] = Shift(first + (b.End - b.Start));
        }
        if (p.Count > 0) await SendAsync(HttpMethod.Patch, EventPath(a.CalendarId, a.SeriesId), p, Str(master, "etag"));
    }

    public Task DeleteAsync(EventItem e, bool series) => series && e.IsSeries
        ? SendAsync(HttpMethod.Delete, EventPath(e.CalendarId, e.SeriesId))
        : SendAsync(HttpMethod.Delete, EventPath(e.CalendarId, e.Id), etag: e.ETag);
}
