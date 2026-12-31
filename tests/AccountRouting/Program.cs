using DeskNotes;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
var a = new StoredGoogleAccount("a", "a@example.com", null);
var b = new StoredGoogleAccount("b", "b@example.com", null);
var first = new FakeCalendar("A");
var second = new FakeCalendar("B");
var service = new MultiGoogleCalendar([(a, first), (b, second)], [], (_, _) => { });
var r = await service.SyncAsync(DateTime.Today, DateTime.Today.AddDays(7), ["a:shared"]);
Check(r.Calendars.Select(c => c.Id).SequenceEqual(["a:shared", "b:shared"]), "IDs must be namespaced");
Check(first.Hidden.SequenceEqual(["shared"]) && second.Hidden.Count == 0, "Hidden calendars must route per account");
var e = new EventItem { CalendarId = "b:shared", Id = "event" };
await service.AddAsync(e);
await service.UpdateAsync(e, e with { Title = "updated" }, false);
await service.DeleteAsync(e, false);
Check(first.Writes == 0 && second.Writes == 3 && second.LastId == "shared", "Writes must use the owning account");
second.Fail = true;
var partial = await service.SyncAsync(DateTime.Today, DateTime.Today.AddDays(7), []);
Check(partial.Failed.Contains("b:shared") && partial.Errors?.Count == 1 && partial.Calendars.Count == 2, "Failed account must retain cached calendars");
Config.SaveSecret("google.dat", new GoogleSession(new ClientInfo(), "token"));
var cfg = new Config { HiddenCalendars = ["shared"] };
var accounts = new GoogleAccounts(); accounts.Load(cfg);
Check(accounts.Items.Count == 1 && accounts.Items[0].Key == "primary" && cfg.HiddenCalendars[0] == "primary:shared", "Legacy migration");
Console.WriteLine("Account routing and migration tests passed.");

sealed class FakeCalendar(string name) : ICalendarService
{
    public List<string> Hidden = [];
    public int Writes;
    public string LastId = "";
    public bool Fail;
    public string SeriesMoveError => "";
    public bool SilentGuests => true;
    public Task<SyncResult> SyncAsync(DateTime f, DateTime t, IReadOnlyCollection<string> h, CancellationToken ct = default)
    {
        Hidden = [.. h];
        if (Fail) throw new FriendlyException("Login expired");
        return Task.FromResult(new SyncResult([new("shared", name, "", true, true)], [], []));
    }
    Task Write(EventItem e) { Writes++; LastId = e.CalendarId; return Task.CompletedTask; }
    public Task AddAsync(EventItem e) => Write(e);
    public Task UpdateAsync(EventItem a, EventItem b, bool s) => Write(a);
    public Task DeleteAsync(EventItem e, bool s) => Write(e);
}
