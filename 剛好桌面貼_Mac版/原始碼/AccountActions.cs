namespace DeskNotes;

internal sealed partial class MainForm
{
    readonly GoogleAccounts _accounts = new();

    void StartAccounts()
    {
        var active = _accounts.Items.Where(a => a.Enabled).ToList();
        var keys = active.Select(a => a.Key + ":").ToArray();
        bool Known(string id) => keys.Any(k => id.StartsWith(k, StringComparison.Ordinal));
        // Upgrade the old single-account cache to the namespaced IDs.
        if (keys.Contains("primary:"))
        {
            _cals = [.. _cals.Select(c => Known(c.Id) ? c : c with { Id = "primary:" + c.Id })];
            _events = [.. _events.Select(e => Known(e.CalendarId) ? e : e with { CalendarId = "primary:" + e.CalendarId })];
        }
        _cals = [.. _cals.Where(c => Known(c.Id))];
        _events = [.. _events.Where(e => Known(e.CalendarId))];
        var services = active.Select(a => (a, _accounts.Service(Http, a))).ToList();
        Start(new MultiGoogleCalendar(services, _cals, (key, label) =>
        {
            try { _accounts.Label(key, label); } catch { }
        }));
    }

    async void Connect() => await AccountFlow(null);

    async Task AccountFlow(string? key)
    {
        if (_dialog) return;
        _dialog = true;
        try
        {
            var old = _accounts.Items.FirstOrDefault(a => a.Key == key);
            if (old == null)
            {
                // An upgraded account may not have finished its first sync yet.
                foreach (var existing in _accounts.Items.Where(a => a.Label.Length == 0).ToArray())
                {
                    var prior = await _accounts.Service(Http, existing).SyncAsync(DateTime.Today, DateTime.Today.AddDays(1), []);
                    var primary = prior.Calendars.FirstOrDefault(c => c.Primary)?.Id ?? "";
                    if (primary.Length > 0) _accounts.Label(existing.Key, primary);
                }
            }
            var client = old?.Session?.Client ?? _accounts.Items.FirstOrDefault(a => a.Session != null)?.Session?.Client
                ?? Config.LoadSecret<ClientInfo>("client.dat");
            var result = await AccountSetup(client, old != null ? old.Session != null : _accounts.Items.Any(a => a.Session != null));
            if (result == null) return;
            var candidate = new StoredGoogleAccount(key ?? Guid.NewGuid().ToString("N"), "", result.Value.google, result.Value.gas);
            // Verify the connection and identify the account before saving it.
            var check = await _accounts.Service(Http, candidate).SyncAsync(DateTime.Today, DateTime.Today.AddDays(1), []);
            string identity = check.Calendars.FirstOrDefault(c => c.Primary)?.Id ?? "";
            if (identity.Length == 0) throw new FriendlyException("無法辨識這個帳號的主要行事曆，請確認授權。");
            if (old != null && old.Label.Length > 0 && !string.Equals(old.Label, identity, StringComparison.OrdinalIgnoreCase))
                throw new FriendlyException("登入的帳號與要重新連結的帳號不同。請選原帳號，或使用新增帳號。");
            if (_accounts.Items.Any(a => a.Key != key && string.Equals(a.Label, identity, StringComparison.OrdinalIgnoreCase)))
                throw new FriendlyException("這個 Google 帳號已經連結。");
            candidate = candidate with { Label = identity, Enabled = old?.Enabled ?? true };
            var next = _accounts.Items.Where(a => a.Key != key).ToList();
            if (old != null) next.Insert(Math.Min(_accounts.Items.ToList().FindIndex(a => a.Key == key), next.Count), candidate);
            else next.Add(candidate);
            _accounts.Save(next);
            StartAccounts();
        }
        catch (Exception e) { await AccountMessage(e is FriendlyException ? e.Message : "無法連結或儲存帳號。請檢查網路與本機儲存空間。\n" + e.Message); }
        finally { _dialog = false; }
    }

    async Task RemoveAccount(string key)
    {
        if (_dialog) return;
        var account = _accounts.Items.FirstOrDefault(a => a.Key == key);
        if (account == null) return;
        _dialog = true;
        try
        {
            if (!await AccountConfirm("要從這台電腦移除「" + GoogleAccounts.Display(account) + "」的連結嗎？Google 行事曆中的活動會保留。")) return;
            var next = _accounts.Items.Where(a => a.Key != key).ToList();
            _accounts.Save(next);
            _cfg.HiddenCalendars.RemoveAll(id => id.StartsWith(key + ":", StringComparison.Ordinal)); _cfg.Save();
            Config.DeleteSecret("cache.dat");
            if (next.Count > 0) StartAccounts(); else StopService();
        }
        catch (Exception e) { await AccountMessage("無法移除帳號。\n" + e.Message); }
        finally { _dialog = false; }
    }

    void ToggleAccount(string key)
    {
        if (_dialog) return;
        try
        {
            _accounts.Save(_accounts.Items.Select(a => a.Key == key ? a with { Enabled = !a.Enabled } : a));
            Config.DeleteSecret("cache.dat");
            StartAccounts();
        }
        catch (Exception e) { _ = AccountMessage("無法更新帳號設定。\n" + e.Message); }
    }
}
