using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;

namespace DeskNotes;

/// <summary>新增、修改、刪除活動。</summary>
internal sealed class EventForm : Window
{
    readonly EventItem _old; readonly bool _new;
    readonly Func<EventItem, bool, Task> _save; readonly Func<bool, Task> _delete;
    readonly TextBox _title = Make.Box("標題"), _place = Make.Box("地點"), _notes = Make.Box("說明", true);
    readonly ComboBox _cal = new();
    readonly Switch _allDay = new("全天活動");
    readonly DateBox _d1 = new("開始日期"), _d2 = new("結束日期");
    readonly TimeBox _t1 = new("開始"), _t2 = new("結束");
    readonly Segmented _scope = new("重複活動的修改範圍", "只改這一次", "整個系列");
    readonly PillButton _ok = new() { Text = "儲存", FillColor = Look.Blue }, _del = new() { Text = "刪除", FillColor = Look.Pink }, _cancel = new() { Text = "取消", FillColor = Look.Soft };
    readonly Label _msg = Make.Label("", 10, Look.PinkDeep);
    readonly Card _card = new();
    DateTime _lastStart; bool _loading = true, _busy;

    /// <summary>有儲存或刪除，需要重新同步。</summary>
    public bool Done { get; private set; }

    protected override Type StyleKeyOverride => typeof(Window);

    public EventForm(EventItem e, bool isNew, List<CalendarInfo> calendars, Func<EventItem, bool, Task> save, Func<bool, Task> delete, bool silentGuests)
    {
        _old = e; _new = isNew; _save = save; _delete = delete;
        bool writable = isNew || (!e.Locked && calendars.Any(c => c.Id == e.CalendarId && c.CanWrite));
        int extra = e.IsSeries ? 46 : 0;
        Title = isNew ? "新增活動" : writable ? "修改活動" : "活動內容"; Width = 500; Height = 498 + extra; CanResize = false; Topmost = true;
        Background = Look.Brush(Look.Back); Foreground = Look.Brush(Look.Ink); FontFamily = Look.Family;
        var root = new Canvas(); Content = root;

        var c = Make.Put(root, _card, 16, 16, 468, 382 + extra).Body;
        int y = 16;
        void Text(string t, int h) => Make.Put(c, Make.Label(t, 10.5, Look.Muted), 18, y, 68, h);
        void Row(string t, Control input, int h) { Text(t, 34); Make.Put(c, input, 86, y, 364, h); y += h + 10; }
        Row("標題", _title, 36); _cal.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch; Row("行事曆", _cal, 36);
        Make.Put(c, _allDay, 86, y, 200, 32); y += 40;
        Text("開始", 32); Make.Put(c, _d1, 86, y, 186, 32); Make.Put(c, _t1, 282, y, 168, 32); y += 40;
        Text("結束", 32); Make.Put(c, _d2, 86, y, 186, 32); Make.Put(c, _t2, 282, y, 168, 32); y += 42;
        Row("地點", _place, 36); Row("說明", _notes, 84);
        if (e.IsSeries) { Text("重複活動", 36); Make.Put(c, _scope, 86, y, 364, 36); }

        Make.Put(root, _msg, 20, 402 + extra, 460, 44);
        int by = 446 + extra;
        if (!isNew && writable) Make.Put(root, _del, 16, by, 96, 40);
        if (!isNew && e.Link.StartsWith("https://")) Make.Put(root, new LinkButton("在瀏覽器開啟", e.Link) { FontSize = 14 }, writable ? 122 : 20, by, 120, 40);
        Make.Put(root, _cancel, writable ? 270 : 388, by, 96, 40); if (writable) Make.Put(root, _ok, 376, by, 108, 40); else _cancel.Text = "關閉";

        var choices = (isNew ? calendars.Where(k => k.CanWrite) : calendars.Where(k => k.Id == e.CalendarId)).Select(k => new Choice(k)).ToList();
        _cal.ItemsSource = choices; _cal.SelectedIndex = Math.Max(choices.FindIndex(k => k.Cal.Id == e.CalendarId), choices.Count > 0 ? 0 : -1);
        _cal.IsEnabled = isNew; AutomationProperties.SetName(_cal, "行事曆");
        _title.Text = e.Title; _place.Text = e.Location; _notes.Text = e.Notes.ReplaceLineEndings("\n");
        _allDay.On = e.AllDay;
        var start = e.AllDay ? e.Start.Date.AddHours(8) : e.Start; var end = e.AllDay ? e.End.Date.AddDays(-1).AddHours(9) : e.End;
        _d1.Value = start.Date; _t1.Value = start.TimeOfDay; _d2.Value = end.Date; _t2.Value = end.TimeOfDay; _lastStart = Start;
        foreach (var x in new[] { _title, _place, _notes }) x.IsReadOnly = !writable;
        foreach (var x in new Control[] { _allDay, _d1, _t1, _d2, _t2 }) x.IsEnabled = writable;
        if (!writable) _msg.Text = e.Locked ? "這是 Google 自動產生的活動，只能查看。" : "這個行事曆只能查看，不能修改。";
        else if (e.HasGuests) Say(silentGuests ? "這個活動有邀請對象。修改或刪除時，不會寄通知信給對方。" : "這個活動有邀請對象，修改或刪除可能也會影響對方的行事曆。", true);
        ShowTimes(); _loading = false;

        _allDay.IsCheckedChanged += (_, _) => ShowTimes();
        // 改開始時間時，結束時間跟著移動，長度不變
        void StartMoved() { if (_loading) return; var d = Start - _lastStart; _lastStart = Start; _loading = true; var n = End + d; _d2.Value = n.Date; _t2.Value = n.TimeOfDay; _loading = false; }
        _d1.Changed += StartMoved; _t1.Changed += StartMoved;
        _ok.Click += async (_, _) => await SaveAsync();
        _del.Click += async (_, _) => await DeleteAsync();
        _cancel.Click += (_, _) => Close();
        KeyDown += (_, k) =>
        {
            bool cmd = (k.KeyModifiers & (KeyModifiers.Meta | KeyModifiers.Control)) != 0;
            if (k.Key == Key.Escape || (k.Key == Key.W && cmd)) { k.Handled = true; Close(); }
            else if (cmd && k.Key is Key.Enter or Key.S && writable) { k.Handled = true; _ = SaveAsync(); }
        };
        Closing += (_, k) => { if (_busy) k.Cancel = true; };
        Opened += (_, _) => { if (writable) { _title.Focus(); _title.CaretIndex = _title.Text?.Length ?? 0; } else _cancel.Focus(); };
    }

    sealed record Choice(CalendarInfo Cal) { public override string ToString() => Cal.Name; }
    static DateTime Minute(DateTime t) => new(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0);
    DateTime D1 => _d1.Value;
    DateTime D2 => _d2.Value;
    DateTime Start => D1 + _t1.Value;
    DateTime End => D2 + _t2.Value;
    void ShowTimes() => _t1.IsVisible = _t2.IsVisible = !_allDay.On;

    async Task SaveAsync()
    {
        if (_busy) return;
        bool all = _allDay.On; string title = (_title.Text ?? "").Trim(), text = _notes.Text ?? "";
        var a = all ? D1 : Start; var b = all ? D2.AddDays(1) : End;
        string? error = title == "" ? "請輸入標題。" : b < a || (all && b <= a) ? "結束時間不能早於開始時間。" : _cal.SelectedItem == null ? "沒有可以寫入的行事曆。" : null;
        if (error != null) { Say(error); return; }
        // 說明沒有動過就保留原文，避免只因換行符號不同而覆寫
        string notes = text == _old.Notes.ReplaceLineEndings("\n") ? _old.Notes : text.ReplaceLineEndings("\n");
        var e = _old with
        {
            CalendarId = ((Choice)_cal.SelectedItem!).Cal.Id, Title = title == _old.Title.Trim() ? _old.Title : title,
            Location = _place.Text ?? "", Notes = notes, AllDay = all, Start = a, End = b,
        };
        // 原本的秒數不顯示，沒改時間就維持原值
        if (!_new && all == _old.AllDay && a == Minute(_old.Start) && b == Minute(_old.End)) e = e with { Start = _old.Start, End = _old.End };
        await RunAsync(() => _save(e, Series), "儲存中…");
    }

    bool Series => _old.IsSeries && _scope.Index == 1;

    async Task DeleteAsync()
    {
        if (_busy) return;
        string name = _old.Title == "" ? "（無標題）" : _old.Title;
        string q = Series ? $"要刪除「{name}」的整個系列嗎？\n包含過去和未來的每一次。" : $"要刪除「{name}」嗎？" + (_old.IsSeries ? "\n只刪除這一次。" : "");
        if (await Dialog.Ask(this, q, "刪除", "取消")) await RunAsync(() => _delete(Series), "刪除中…");
    }

    async Task RunAsync(Func<Task> work, string text)
    {
        _busy = true; Say(text, true); _card.IsEnabled = _ok.IsEnabled = _del.IsEnabled = _cancel.IsEnabled = false;
        string? error = null; bool stale = false;
        try { await work(); }
        catch (FriendlyException e) { error = e.Message; stale = e.Reason == FriendlyException.Kind.Changed; }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { error = "連不上 Google，還沒確認是否完成。請檢查網路，重新整理後再試。"; }
        catch (Exception e) { error = "沒有完成：" + e.Message; }
        _busy = false; _card.IsEnabled = _ok.IsEnabled = _del.IsEnabled = _cancel.IsEnabled = true;
        if (stale) await Dialog.Ask(this, error!);
        if (error == null || stale) { Done = true; Close(); return; }
        Say(error);
    }

    void Say(string s, bool calm = false) { _msg.Color = calm ? Look.Muted : Look.PinkDeep; _msg.Text = s; }
}

/// <summary>日期：按一下打開月曆。</summary>
internal sealed class DateBox : ContentControl
{
    readonly PillButton _b = new() { FillColor = Look.Soft, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch };
    readonly string _name; DateTime _value;
    public event Action? Changed;
    protected override Type StyleKeyOverride => typeof(ContentControl);
    public DateBox(string name)
    {
        _name = name; Content = _b; HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch; VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Stretch;
        _b.Click += (_, _) =>
        {
            var c = new Calendar { DisplayDate = _value, SelectedDate = _value, FirstDayOfWeek = DayOfWeek.Sunday, FontFamily = Look.Family, Background = Look.Brush(Look.Card), BorderThickness = new(0) };
            var f = new Flyout { Content = c, Placement = PlacementMode.BottomEdgeAlignedLeft };
            c.SelectedDatesChanged += (_, _) => { if (c.SelectedDate is { } d) { f.Hide(); if (d.Date != _value) { Value = d; Changed?.Invoke(); } } };
            f.ShowAt(_b);
        };
    }
    public DateTime Value { get => _value; set { _value = value.Date; _b.Text = $"{_value:yyyy/MM/dd}　週{Week.Name(_value)}"; AutomationProperties.SetName(_b, _name + " " + _b.Text); } }
}

/// <summary>時間：小時和分鐘兩個選單。分鐘每 5 分一格，原本的零頭會保留。</summary>
internal sealed class TimeBox : Canvas
{
    readonly ComboBox _h = new(), _m = new(); readonly List<int> _minutes = [.. Enumerable.Range(0, 12).Select(i => i * 5)]; bool _set;
    public event Action? Changed;
    public TimeBox(string name)
    {
        AutomationProperties.SetName(_h, name + "小時"); AutomationProperties.SetName(_m, name + "分鐘");
        _h.ItemsSource = Enumerable.Range(0, 24).Select(i => i.ToString("00")).ToList(); Fill();
        Make.Put(this, _h, 0, 0, 78, 32); var colon = Make.Put(this, Make.Label(":", 10.5, Look.Ink), 78, 0, 12, 32); colon.Align = Avalonia.Media.TextAlignment.Center; Make.Put(this, _m, 90, 0, 78, 32);
        _h.SelectionChanged += (_, _) => { if (!_set) Changed?.Invoke(); }; _m.SelectionChanged += (_, _) => { if (!_set) Changed?.Invoke(); };
    }
    void Fill() => _m.ItemsSource = _minutes.Select(i => i.ToString("00")).ToList();
    public TimeSpan Value
    {
        get => new(Math.Max(0, _h.SelectedIndex), _minutes[Math.Max(0, _m.SelectedIndex)], 0);
        set
        {
            _set = true;
            if (!_minutes.Contains(value.Minutes)) { _minutes.Add(value.Minutes); _minutes.Sort(); Fill(); }
            _h.SelectedIndex = value.Hours; _m.SelectedIndex = _minutes.IndexOf(value.Minutes); _set = false;
        }
    }
}
