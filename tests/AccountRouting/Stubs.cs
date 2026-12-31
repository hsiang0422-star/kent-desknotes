namespace DeskNotes;

internal sealed record ClientInfo;
internal sealed record GoogleSession(ClientInfo Client, string RefreshToken);
internal sealed record GasSession(string Url);
internal sealed class GoogleAuth(HttpClient http, GoogleSession session, Action<GoogleSession> changed);
internal sealed class GoogleCalendar(HttpClient http, GoogleAuth auth) : ICalendarService
{
    public string SeriesMoveError => "";
    public bool SilentGuests => true;
    public Task<SyncResult> SyncAsync(DateTime f, DateTime t, IReadOnlyCollection<string> h, CancellationToken ct = default) => throw new NotImplementedException();
    public Task AddAsync(EventItem e) => throw new NotImplementedException();
    public Task UpdateAsync(EventItem a, EventItem b, bool s) => throw new NotImplementedException();
    public Task DeleteAsync(EventItem e, bool s) => throw new NotImplementedException();
}
internal sealed class GasCalendar(HttpClient http, string url) : ICalendarService
{
    public string SeriesMoveError => "";
    public bool SilentGuests => false;
    public Task<SyncResult> SyncAsync(DateTime f, DateTime t, IReadOnlyCollection<string> h, CancellationToken ct = default) => throw new NotImplementedException();
    public Task AddAsync(EventItem e) => throw new NotImplementedException();
    public Task UpdateAsync(EventItem a, EventItem b, bool s) => throw new NotImplementedException();
    public Task DeleteAsync(EventItem e, bool s) => throw new NotImplementedException();
}
internal sealed class Config
{
    static readonly Dictionary<string, object> Data = [];
    public List<string> HiddenCalendars { get; set; } = [];
    public void Save() { }
    public static T? LoadSecret<T>(string key) where T : class => Data.GetValueOrDefault(key) as T;
    public static void SaveSecret<T>(string key, T data) where T : notnull => Data[key] = data;
    public static void DeleteSecret(string key) => Data.Remove(key);
}
