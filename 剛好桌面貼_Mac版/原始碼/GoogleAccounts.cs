namespace DeskNotes;

// Tokens are stored only in the platform's encrypted secret store.
internal sealed record StoredGoogleAccount(string Key, string Label, GoogleSession? Session, GasSession? Gas = null, bool Enabled = true);

internal sealed class GoogleAccounts
{
    const string FileName = "accounts.dat";
    List<StoredGoogleAccount> _items = [];
    public IReadOnlyList<StoredGoogleAccount> Items => _items;

    public void Load(Config config)
    {
        var saved = Config.LoadSecret<List<StoredGoogleAccount>>(FileName);
        if (saved != null) { _items = saved; return; }
        var old = Config.LoadSecret<GoogleSession>("google.dat");
        var gas = Config.LoadSecret<GasSession>("gas.dat");
        if (old == null && gas == null) return;
        var migrated = new List<StoredGoogleAccount> { new("primary", "", old, old == null ? gas : null) };
        // Keep the original until the encrypted replacement was written successfully.
        _items = migrated;
        config.HiddenCalendars = [.. config.HiddenCalendars.Select(id => "primary:" + id)];
        try { Config.SaveSecret(FileName, migrated); }
        catch { return; } // Leave the legacy secret intact if migration cannot be saved.
        config.Save();
        Config.DeleteSecret("google.dat");
        Config.DeleteSecret("gas.dat");
    }

    public void Save(IEnumerable<StoredGoogleAccount> items)
    {
        var next = items.ToList();
        Config.SaveSecret(FileName, next);
        _items = next;
    }

    public void Clear()
    {
        Config.DeleteSecret(FileName);
        Config.DeleteSecret("google.dat");
        Config.DeleteSecret("gas.dat");
        _items = [];
    }

    public GoogleAuth Auth(HttpClient http, StoredGoogleAccount account)
    {
        var current = account.Session ?? throw new InvalidOperationException();
        return new(http, current, session =>
        {
            // Ignore a refresh that completes after this account was removed or replaced.
            if (!_items.Any(a => a.Key == account.Key && a.Session?.RefreshToken == current.RefreshToken)) return;
            try { Save(_items.Select(a => a.Key == account.Key ? a with { Session = session } : a)); current = session; } catch { }
        });
    }

    public void Label(string key, string label)
    {
        if (label.Length == 0 || !_items.Any(a => a.Key == key && a.Label != label)) return;
        Save(_items.Select(a => a.Key == key ? a with { Label = label } : a));
    }

    public static string Display(StoredGoogleAccount a) => a.Label.Length > 0 ? a.Label : "既有 Google 帳號";
    public ICalendarService Service(HttpClient http, StoredGoogleAccount a) => a.Gas is { } gas
        ? new GasCalendar(http, gas.Url) : new GoogleCalendar(http, Auth(http, a));
}

// Calendar IDs may be shared by two accounts. Namespace them so reads and writes
// always use the account that supplied the calendar.
internal sealed class MultiGoogleCalendar : ICalendarService
{
    readonly List<(StoredGoogleAccount Account, ICalendarService Service)> _services;
    readonly Action<string, string> _label;
    List<CalendarInfo> _previous;
    public MultiGoogleCalendar(IEnumerable<(StoredGoogleAccount, ICalendarService)> services,
        IEnumerable<CalendarInfo> previous, Action<string, string> label)
    {
        _services = [.. services]; _previous = [.. previous]; _label = label;
    }
    public string SeriesMoveError => _services.Select(p => p.Service.SeriesMoveError).FirstOrDefault(s => s.Length > 0) ?? "";
    public bool SilentGuests => _services.All(p => p.Service.SilentGuests);
    public bool SilentGuestsFor(string id) => Route(id).service.SilentGuests;
    public static string Prefix(string key, string id) => key + ":" + id;
    public static string CalendarId(string id) => id[(id.IndexOf(':') + 1)..];
    static string LocalId(string key, string id) => id[(key.Length + 1)..];
    (string key, string id, ICalendarService service) Route(string id)
    {
        int sep = id.IndexOf(':');
        if (sep > 0)
        {
            string key = id[..sep];
            var pair = _services.FirstOrDefault(p => p.Account.Key == key);
            if (pair.Service != null) return (key, LocalId(key, id), pair.Service);
        }
        throw new FriendlyException("找不到這個行事曆的 Google 帳號，請重新連結。");
    }
    static EventItem Local(EventItem e, string key) => e with { CalendarId = LocalId(key, e.CalendarId) };
    public async Task<SyncResult> SyncAsync(DateTime from, DateTime to, IReadOnlyCollection<string> hidden, CancellationToken ct = default)
    {
        var results = await Task.WhenAll(_services.Select(async pair =>
        {
            var (account, service) = pair;
            string prefix = account.Key + ":";
            var localHidden = hidden.Where(h => h.StartsWith(prefix, StringComparison.Ordinal)).Select(h => h[prefix.Length..]).ToArray();
            try
            {
                var r = await service.SyncAsync(from, to, localHidden, ct);
                var primary = r.Calendars.FirstOrDefault(c => c.Primary)?.Id ?? account.Label;
                if (primary.Length > 0) _label(account.Key, primary);
                var calendars = r.Calendars.Select(c => c with { Id = Prefix(account.Key, c.Id), Name = (primary.Length > 0 ? primary : GoogleAccounts.Display(account)) + " · " + c.Name }).ToList();
                return (calendars, events: r.Events.Select(e => e with { CalendarId = Prefix(account.Key, e.CalendarId) }).ToList(),
                    failed: r.Failed.Select(id => Prefix(account.Key, id)).ToList(), error: "");
            }
            catch (Exception e) when (!ct.IsCancellationRequested && e is FriendlyException or HttpRequestException or OperationCanceledException)
            {
                var calendars = _previous.Where(c => c.Id.StartsWith(prefix, StringComparison.Ordinal)).ToList();
                return (calendars, events: new List<EventItem>(), failed: calendars.Select(c => c.Id).ToList(),
                    error: GoogleAccounts.Display(account) + "：" + (e is FriendlyException ? e.Message : "連線失敗，保留上次資料。"));
            }
        }));
        var all = results.SelectMany(r => r.calendars).ToList();
        _previous = all;
        return new(all, [.. results.SelectMany(r => r.events)], [.. results.SelectMany(r => r.failed)], [.. results.Select(r => r.error).Where(s => s.Length > 0)]);
    }
    public Task AddAsync(EventItem e) { var r = Route(e.CalendarId); return r.service.AddAsync(Local(e, r.key)); }
    public Task UpdateAsync(EventItem before, EventItem after, bool series)
    {
        var r = Route(before.CalendarId);
        if (before.CalendarId != after.CalendarId) throw new FriendlyException("無法將活動移到另一個行事曆。");
        return r.service.UpdateAsync(Local(before, r.key), Local(after, r.key), series);
    }
    public Task DeleteAsync(EventItem e, bool series) { var r = Route(e.CalendarId); return r.service.DeleteAsync(Local(e, r.key), series); }
}
