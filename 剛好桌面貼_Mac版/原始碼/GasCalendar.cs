using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace DeskNotes;

/// <summary>使用者部署的 Apps Script 網址。</summary>
internal sealed record GasSession(string Url);

/// <summary>透過使用者自己的 Google Apps Script 網頁應用程式讀寫行事曆（伺服器端是 Code.gs）。</summary>
internal sealed partial class GasCalendar(HttpClient http, string url) : ICalendarService
{
    public string SeriesMoveError => "用這種方式連線時，整個系列只能改標題、地點和說明，不能改日期和時間。請選「只改這一次」，或到 Google 行事曆修改。";
    public bool SilentGuests => false;

    [GeneratedRegex(@"^https://script\.google\.com/(a/(macros/)?[^/\s?#]+/)?(macros/)?s/[\w-]+/exec$")] private static partial Regex UrlPattern();

    /// <summary>檢查並整理使用者貼上的網址。</summary>
    public static string CheckUrl(string text)
    {
        string s = text.Trim().Trim('"');
        int cut = s.IndexOfAny(['?', '#']); if (cut > 0) s = s[..cut];
        if (UrlPattern().IsMatch(s)) return s;
        throw new FriendlyException(
            s == "" ? "請先貼上網頁應用程式的網址。" :
            s.EndsWith("/dev") ? "這是測試用的網址。請到「部署」→「管理部署作業」，複製結尾是 /exec 的網址。" :
            s.Contains("script.google.com") ? "這是編輯程式碼的網址。請到「部署」→「管理部署作業」，複製「網頁應用程式」下方結尾是 /exec 的網址。" :
            "網址不正確。應該以 https://script.google.com/macros/s/ 開頭，結尾是 /exec。");
    }

    async Task<JsonNode?> CallAsync(JsonObject body, CancellationToken ct = default)
    {
        // Apps Script 會先回覆 302，再到另一個網址用 GET 取得結果，HttpClient 會自動處理
        using var res = await http.PostAsync(url, new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"), ct);
        string text = await res.Content.ReadAsStringAsync(ct);
        JsonNode? r = null;
        try { r = JsonNode.Parse(text); } catch (System.Text.Json.JsonException) { }
        if (r is not JsonObject || r["ok"] == null)
        {
            int code = (int)res.StatusCode;
            throw new FriendlyException(
                code == 404 ? "找不到這個部署作業，可能已經封存或刪除。請重新部署，再貼上新的網址。" :
                code == 429 || code >= 500 ? "Google 暫時沒有正常回應，請稍後再試。" :
                "Google 沒有回傳行事曆資料。請確認部署時「誰可以存取」選的是「所有人」，而且已經完成授權。",
                code is 429 or >= 500 ? FriendlyException.Kind.Other : FriendlyException.Kind.NeedLogin);
        }
        if (r["ok"]!.GetValue<bool>()) return r["data"];
        string message = r["message"]?.GetValue<string>() ?? "";
        throw (r["code"]?.GetValue<string>()) switch
        {
            "changed" or "gone" => new FriendlyException(message + "已重新讀取，請確認後再改一次。", FriendlyException.Kind.Changed),
            "version" or "series" => new FriendlyException(message),
            _ => new FriendlyException("Google 行事曆沒有完成要求：" + message),
        };
    }

    static long Ms(DateTime local) => new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), TimeZoneInfo.Local.GetUtcOffset(local)).ToUnixTimeMilliseconds();
    static DateTime FromMs(long ms) => DateTime.SpecifyKind(TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(ms), TimeZoneInfo.Local).DateTime, DateTimeKind.Unspecified);
    static JsonNode When(DateTime t, bool allDay) => allDay ? t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : Ms(t);
    static DateTime Read(JsonNode n, bool allDay) => allDay ? DateTime.ParseExact(n.GetValue<string>(), "yyyy-MM-dd", CultureInfo.InvariantCulture) : FromMs(n.GetValue<long>());

    public async Task<SyncResult> SyncAsync(DateTime from, DateTime to, IReadOnlyCollection<string> hidden, CancellationToken ct = default)
    {
        var d = await CallAsync(new() { ["action"] = "sync", ["from"] = Ms(from), ["to"] = Ms(to), ["hidden"] = new JsonArray([.. hidden.Select(h => (JsonNode)h)]) }, ct);
        string S(JsonNode n, string k) => n[k]?.GetValue<string>() ?? "";
        bool B(JsonNode n, string k) => n[k]?.GetValue<bool>() ?? false;
        var cals = d!["calendars"]!.AsArray().Select(c => new CalendarInfo(S(c!, "id"), S(c!, "name"), S(c!, "color"), B(c!, "write"), B(c!, "primary")))
            .OrderByDescending(c => c.Primary).ThenByDescending(c => c.CanWrite).ToList();
        var events = d["events"]!.AsArray().Select(e =>
        {
            bool all = B(e!, "allDay"), series = B(e!, "series"); string id = S(e!, "id"); var start = Read(e!["start"]!, all);
            // 重複活動每一次的 ID 相同，加上開始時間才能區分
            return new EventItem
            {
                Id = series ? $"{id}@{start:yyyyMMddHHmm}" : id, SeriesId = series ? id : "", CalendarId = S(e!, "calendar"), Title = S(e!, "title"), Location = S(e!, "place"), Notes = S(e!, "notes"),
                AllDay = all, Start = start, End = Read(e!["end"]!, all), ETag = e!["stamp"]!.GetValue<long>().ToString(CultureInfo.InvariantCulture), HasGuests = B(e!, "guests"), Locked = B(e!, "locked"),
            };
        }).ToList();
        return new(cals, events, [.. d["failed"]!.AsArray().Select(f => f!.GetValue<string>())]);
    }

    static JsonObject Target(string action, EventItem e, bool series) => new()
    {
        ["action"] = action, ["calendar"] = e.CalendarId, ["series"] = series && e.IsSeries,
        ["event"] = new JsonObject { ["id"] = e.IsSeries ? e.SeriesId : e.Id, ["allDay"] = e.AllDay, ["start"] = When(e.Start, e.AllDay), ["end"] = When(e.End, e.AllDay), ["stamp"] = long.Parse(e.ETag, CultureInfo.InvariantCulture) },
    };

    public Task AddAsync(EventItem e) => CallAsync(new()
    {
        ["action"] = "add", ["calendar"] = e.CalendarId,
        ["event"] = new JsonObject { ["title"] = e.Title, ["place"] = e.Location, ["notes"] = e.Notes, ["allDay"] = e.AllDay, ["start"] = When(e.Start, e.AllDay), ["end"] = When(e.End, e.AllDay) },
    });

    public async Task UpdateAsync(EventItem a, EventItem b, bool series)
    {
        var c = new JsonObject();
        if (a.Title != b.Title) c["title"] = b.Title;
        if (a.Location != b.Location) c["place"] = b.Location;
        if (a.Notes != b.Notes) c["notes"] = b.Notes;
        if (a.Start != b.Start || a.End != b.End || a.AllDay != b.AllDay)
        {
            if (series && a.IsSeries) throw new FriendlyException(SeriesMoveError);
            c["allDay"] = b.AllDay; c["start"] = When(b.Start, b.AllDay); c["end"] = When(b.End, b.AllDay);
        }
        if (c.Count == 0) return;
        var q = Target("update", a, series); q["changes"] = c;
        await CallAsync(q);
    }

    public Task DeleteAsync(EventItem e, bool series) => CallAsync(Target("remove", e, series));
}
