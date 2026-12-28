using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace DeskNotes;

internal sealed class MainForm : Window
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

    readonly bool _firstRun = Config.FirstRun;
    readonly Config _cfg = Config.Load();
    readonly AgendaView _agenda = new();
    readonly CalendarList _calList = new();
    readonly Label _pill = Make.Label("尚未連結", 10, Look.Ink, true), _account = Make.Label("", 9.5, Look.Muted), _range = Make.Label("", 9.5, Look.Muted), _detail = Make.Label("", 9.5, Look.Muted);
    readonly Card _pillCard = new() { CornerRadius = new(18) };
    readonly PillButton _connect = new() { Text = "連結 Google", FillColor = Look.Pink }, _demoButton = new() { Text = "試用範例", FillColor = Look.Of(4) }, _toggle = new() { FillColor = Look.Blue }, _pick = new() { Text = "選擇…", FillColor = Look.Of(6) }, _barButton = new() { FillColor = Look.Mint }, _memoButton = new() { Text = "＋ 便條", FillColor = Look.Of(4) };
    readonly PillButton _add = new() { Text = "＋ 新增活動", FillColor = Look.Mint }, _syncButton = new() { Text = "立即同步", FillColor = Look.Of(1) }, _fold = new() { FillColor = Look.Of(5) };
    readonly Segmented _split = new("便利貼分法", "一天一張", "一個活動一張", "整週一張"), _roll = new("日期範圍", "今天起 7 天", "週一到週日", "週日到週六");
    readonly Switch _pin = new("最上層"), _startup = new("登入時自動啟動");
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(20) };
    readonly Dictionary<string, DeskNote> _notes = [];
    readonly List<Memo> _memos = MemoStore.Load();
    HelpForm? _help;

    ICalendarService? _service; GoogleAuth? _auth; bool _demo;
    List<CalendarInfo> _cals = []; List<EventItem> _events = [];
    DateTime _first = Week.First(DateTime.Today, 0), _today = DateTime.Today, _lastSync, _lastTry;
    bool _syncing, _again, _dialog, _loading = true;
    int _version;                                  // 登入或登出後，丟棄還在路上的舊同步結果

    protected override Type StyleKeyOverride => typeof(Window);

    public MainForm(bool demo, bool startup)
    {
        _demoStart = demo; _quiet = startup;
        Title = Program.Name; Width = 960; Height = 640; CanResize = false; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Look.Brush(Look.Back); Foreground = Look.Brush(Look.Ink); FontFamily = Look.Family;
        Icon = new WindowIcon(App.Asset("icon.png"));
        var root = new Canvas(); Content = root;

        Make.Put(root, Make.Label(Program.Name, 16, Look.Ink, true), 24, 14, 126, 40);
        Make.Put(root, Make.Label("把行事曆和待辦貼在桌面上", 9.5, Look.Muted), 154, 18, 304, 36);
        var help = Make.Put(root, new PillButton { Text = "使用說明", FillColor = Look.Of(5) }, 590, 16, 114, 36); help.Click += (_, _) => ShowHelp();
        Make.Put(root, _barButton, 468, 16, 114, 36); _barButton.Click += (_, _) => SetBar(!_cfg.Bar);
        Make.Put(root, _pillCard, 716, 16, 220, 36); _pill.Align = TextAlignment.Center; Make.Put(_pillCard.Body, _pill, 12, 0, 196, 36);

        var a = Make.Put(root, new Card(), 20, 64, 600, 396).Body;
        Make.Put(a, Make.Label("最近一週", 12, Look.Ink, true), 20, 10, 84, 34); Make.Put(a, _range, 106, 11, 200, 34);
        Make.Put(a, _syncButton, 354, 10, 100, 34); Make.Put(a, _add, 460, 10, 122, 34);
        Make.Put(a, _agenda, 20, 54, 566, 328);

        var o = Make.Put(root, new Card(), 20, 474, 600, 118).Body;
        Make.Put(o, _split, 16, 14, 284, 36); Make.Put(o, _roll, 308, 14, 276, 36);
        Make.Put(o, Make.Label("全部", 10, Look.Muted), 20, 66, 40, 36);
        int x = 60;
        foreach (int z in new[] { 50, 100, 150 }) { var b = new PillButton { Text = z + "%", FillColor = Look.Of(z / 50 + 1) }; b.Click += (_, _) => All(n => n.SetZoom(z), () => _cfg.DefaultZoom = z, n => n.Zoom = z); Make.Put(o, b, x, 66, 66, 36); x += 72; }
        Make.Put(o, _pin, 286, 66, 100, 36); Make.Put(o, _fold, 392, 66, 92, 36);
        var tidy = Make.Put(o, new PillButton { Text = "排列整齊", FillColor = Look.Of(6) }, 490, 66, 94, 36); tidy.Click += (_, _) => Tidy();

        var r = Make.Put(root, new Card(), 636, 64, 304, 396).Body;
        Make.Put(r, Make.Label("Google 行事曆", 12, Look.Ink, true), 20, 10, 200, 34);
        Make.Put(r, _account, 20, 44, 264, 40);
        Make.Put(r, _connect, 20, 90, 130, 38); Make.Put(r, _demoButton, 156, 90, 128, 38);
        Make.Put(r, new Border { Background = Look.Brush(Look.Line) }, 20, 142, 264, 1);
        Make.Put(r, Make.Label("要顯示的行事曆", 10, Look.Ink, true), 20, 150, 200, 30);
        Make.Put(r, _calList, 16, 182, 276, 154);
        Make.Put(r, new Border { Background = Look.Brush(Look.Line) }, 20, 344, 264, 1); Make.Put(r, _startup, 20, 350, 264, 36);

        Make.Put(root, _toggle, 636, 474, 138, 54); Make.Put(root, _pick, 778, 474, 72, 54); Make.Put(root, _memoButton, 854, 474, 86, 54); _toggle.FontSize = Make.Pt(12.5); _toggle.FontWeight = FontWeight.SemiBold; _toggle.FontFamily = Look.BoldFamily;
        _pick.Padding = _memoButton.Padding = new(4, 0);
        _detail.Top = true; _detail.Align = TextAlignment.Center; Make.Put(root, _detail, 636, 534, 304, 66);

        // 署名與授權
        var foot = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        double fs = Make.Pt(9.5);
        foot.Children.Add(Make.Label("Made by", 9.5, Look.Ink)); foot.Children.Add(new LinkButton("阿剛老師", "https://kentxchang.blogspot.tw") { FontSize = fs });
        foot.Children.Add(new LinkButton("創用 CC BY-NC-SA 3.0 台灣", "https://creativecommons.org/licenses/by-nc-sa/3.0/tw/") { FontSize = fs, Margin = new(12, 0, 0, 0) });
        foot.Children.Add(Make.Label("歡迎分享與改作，請標示作者、不作商業使用，並以相同方式分享。", 9.5, Look.Muted));
        Make.Put(root, foot, 26, 602, 908, 28);

        _split.Index = _cfg.Split; _roll.Index = _cfg.Range; _pin.On = _cfg.DefaultPin; Mac.RefreshStartup(); _startup.On = Mac.Startup; _loading = false;
        _split.Changed += () => { _cfg.Split = _split.Index; _cfg.Save(); Render(); };
        _roll.Changed += () => { _cfg.Range = _roll.Index; _cfg.Save(); Render(); _ = SyncAsync(); };
        _pin.IsCheckedChanged += (_, _) => { if (!_loading) All(n => n.SetPin(_pin.On), () => _cfg.DefaultPin = _pin.On, n => n.Pin = _pin.On); };
        _startup.IsCheckedChanged += (_, _) =>
        {
            if (_loading) return;
            try { Mac.SetStartup(_startup.On); }
            catch (Exception e) { _loading = true; _startup.On = Mac.Startup; _loading = false; _ = Dialog.Ask(this, e is FriendlyException ? e.Message : "無法變更自動啟動：\n" + e.Message); }
        };
        _fold.Click += (_, _) => FoldAll();
        _pick.Click += (_, _) => Popup(FillPick, _pick, null, PlacementMode.BottomEdgeAlignedLeft);
        _memoButton.Click += (_, _) => Popup(FillMemo, _memoButton, null, PlacementMode.BottomEdgeAlignedLeft);
        _toggle.Click += (_, _) => ShowNotes(!NotesShown);
        _agenda.Edit += EditEvent; _agenda.Add += AddEvent;
        _add.Click += (_, _) => AddEvent(DateTime.Today);
        _syncButton.Click += (_, _) => _ = SyncAsync();
        _connect.Click += (_, _) => { if (Linked) Logout(); else Connect(); };
        _demoButton.Click += (_, _) => { if (_demo) StopService(); else if (Linked) Connect(); else StartDemo(); };
        _calList.Toggle += id => { if (!_cfg.HiddenCalendars.Remove(id)) _cfg.HiddenCalendars.Add(id); _cfg.Save(); Render(); _ = SyncAsync(); };
        KeyDown += (_, e) => { if (e.Key == Key.W && e.KeyModifiers == KeyModifiers.Meta) Close(); };
        Closing += OnClose;

        _timer.Tick += (_, _) =>
        {
            // 從 Dock 或 Command + Tab 恢復顯示時，跟著更新狀態
            if (_private && OperatingSystem.IsMacOS() && !Mac.Hidden) Reveal();
            if (_today != DateTime.Today) { _today = DateTime.Today; Render(); _ = SyncAsync(); }       // 過了午夜
            else if (DateTime.UtcNow - _lastTry > TimeSpan.FromMinutes(5)) _ = SyncAsync();
        };
    }

    // ── 啟動與快速鍵 ─────────────────────────

    readonly bool _demoStart, _quiet; bool _private, _exiting;
    string _hotkey = ""; Action _quit = () => { };

    public void Begin(Application app, Action quit)
    {
        _quit = quit; _hotkey = Mac.HotKey(Privacy);
        _tray = new TrayIcon { Icon = new WindowIcon(App.Asset("menubar.png")), ToolTipText = Program.Name, Menu = _trayMenu };
        MacOSProperties.SetIsTemplateIcon(_tray, true);
        TrayIcon.SetIcons(app, [_tray]);
        bool session = HasSession;
        if (_demoStart) StartDemo();
        else if (session)
        {
            if (Config.LoadSecret<Cache>("cache.dat") is { } c) { _cals = c.Calendars; _events = c.Events; _lastSync = c.Saved; }
            if (Config.LoadSecret<GasSession>("gas.dat") is { } gas) StartGas(gas); else StartGoogle(Config.LoadSecret<GoogleSession>("google.dat")!);
        }
        else Render();
        // 有小工具時不跳出主畫面；第一次使用要先連結，所以例外
        if (!(_cfg.Bar ? session || !_firstRun : session && _quiet)) ShowMain();
        _timer.Start();
    }

    /// <summary>上課投影前一鍵隱藏整個程式，再按一次恢復。已經輸入的內容不會不見。</summary>
    void Privacy()
    {
        if (_private && Mac.Hidden) { Mac.Unhide(); Reveal(); return; }
        if (NotesShown || IsVisible || _bar is { IsVisible: true })
        {
            foreach (var m in _notes.Values.OfType<MemoForm>()) m.Commit();
            _private = true; Mac.Hide(); return;
        }
        // 便利貼原本就都關著，快速鍵用來叫出來
        ShowNotes(true); ShowBar();
    }

    void Reveal() { _private = false; Render(); }

    bool Linked => _service != null && !_demo;

    // ── 連線 ─────────────────────────────

    async void Connect()
    {
        if (_dialog) return;
        _dialog = true;
        try
        {
            var f = new SetupForm(Http, Config.LoadSecret<GasSession>("gas.dat"), Config.LoadSecret<ClientInfo>("client.dat"), _auth != null);
            await Dialog.Run(f, this);
            if (f.Gas == null && f.Google == null) return;
            try
            {
                // 兩種方式同時只用一種
                if (f.Gas != null) { Config.SaveSecret("gas.dat", f.Gas); Config.DeleteSecret("google.dat"); }
                else { Config.SaveSecret("google.dat", f.Google); Config.DeleteSecret("gas.dat"); }
            }
            catch (Exception e) { await Dialog.Ask(this, "無法保存連線資料，下次開啟時要重新連結。\n" + e.Message); }
            StopService(); if (f.Gas != null) StartGas(f.Gas); else StartGoogle(f.Google!);
        }
        finally { _dialog = false; }
    }

    void StartGas(GasSession s) => Start(new GasCalendar(Http, s.Url));

    void StartGoogle(GoogleSession s)
    {
        _auth = new GoogleAuth(Http, s, n => { try { Config.SaveSecret("google.dat", n); } catch { } });
        Start(new GoogleCalendar(Http, _auth));
    }

    void Start(ICalendarService service) { _demo = false; _service = service; _version++; Render(); _ = SyncAsync(); }

    /// <summary>有沒有保存過連線。</summary>
    static bool HasSession => Config.LoadSecret<GasSession>("gas.dat") != null || Config.LoadSecret<GoogleSession>("google.dat") != null;

    void StartDemo() { StopService(); _demo = true; _service = new DemoCalendar(DateTime.Today); _version++; Render(); _ = SyncAsync(); }

    void StopService()
    {
        _service = null; _auth = null; _demo = false; _version++; _cals = []; _events = []; _lastSync = default; _notice = "";
        Render();
    }

    async void Logout()
    {
        if (_dialog) return;
        _dialog = true;
        try
        {
            string more = _auth != null ? "同時會撤銷 Google 的授權。" : "如果網址曾經外流，請到 Apps Script 的「部署」→「管理部署作業」，把部署作業封存，網址就會失效。";
            if (!await Dialog.Ask(this, "要中斷連結，並刪除這台電腦上的連線資料和活動快取嗎？\nGoogle 行事曆裡的活動不會受影響。\n\n" + more, "中斷連結", "取消")) return;
            var auth = _auth;
            foreach (var f in new[] { "gas.dat", "google.dat", "cache.dat" }) Config.DeleteSecret(f);
            StopService(); _ = auth?.RevokeAsync();
        }
        finally { _dialog = false; }
    }

    string _notice = "";

    async Task SyncAsync()
    {
        if (_service == null) return;
        if (_syncing) { _again = true; return; }
        _syncing = true; _syncButton.IsEnabled = false; ShowStatus();
        do
        {
            _again = false; _lastTry = DateTime.UtcNow;
            int version = _version; var service = _service; if (service == null) break;
            try
            {
                var from = Week.First(DateTime.Today, _cfg.Range);
                var r = await service.SyncAsync(from, from.AddDays(7), [.. _cfg.HiddenCalendars]);
                if (version != _version) { _again = true; continue; }
                // 讀取失敗的行事曆，先保留上次的內容
                _cals = r.Calendars; _events = [.. r.Events, .. _events.Where(e => r.Failed.Contains(e.CalendarId))]; _lastSync = DateTime.Now;
                _notice = r.Failed.Count > 0 ? "這些行事曆沒有更新：" + string.Join("、", _cals.Where(c => r.Failed.Contains(c.Id)).Select(c => c.Name)) : "";
                if (!_demo) try { Config.SaveSecret("cache.dat", new Cache(_lastSync, _cals, _events)); } catch { }
                Render();
            }
            catch (FriendlyException e) { if (version == _version) _notice = e.Message; }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { if (version == _version) _notice = "連不上 Google，目前顯示上次的內容。"; }
            catch (Exception e) { if (version == _version) _notice = "同步失敗：" + e.Message; }
        } while (_again);
        _syncing = false; _syncButton.IsEnabled = _service != null; ShowStatus();
    }

    // ── 活動 ─────────────────────────────

    async void AddEvent(DateTime day)
    {
        if (_dialog) return;
        if (_service == null) { ShowMain(); if (await Dialog.Ask(this, "還沒連結 Google 行事曆，要現在連結嗎？", "連結", "先不要")) Connect(); return; }
        if (!_cals.Any(c => c.CanWrite)) { await Dialog.Ask(null, "目前沒有可以寫入的行事曆，請先同步。"); return; }
        var now = DateTime.Now; var start = day.Date == now.Date ? now.Date.AddHours(Math.Min(now.Hour + 1, 23)) : day.Date.AddHours(9);
        var cal = _cals.Where(c => c.CanWrite).OrderBy(c => _cfg.HiddenCalendars.Contains(c.Id)).ThenByDescending(c => c.Primary).First();
        Open(new EventItem { CalendarId = cal.Id, Start = start, End = start.AddHours(1) }, true);
    }

    void EditEvent(EventItem e) => Open(e, false);

    async void Open(EventItem e, bool isNew)
    {
        if (_dialog || _service is not { } service) return;
        _dialog = true;
        try
        {
            var f = new EventForm(e, isNew, _cals, (n, series) => isNew ? service.AddAsync(n) : service.UpdateAsync(e, n, series), series => service.DeleteAsync(e, series), service.SilentGuests);
            await Dialog.Run(f, null);
            if (f.Done) _ = SyncAsync();
        }
        finally { _dialog = false; }
    }

    // ── 畫面 ─────────────────────────────

    Color ColorOf(EventItem e) => Look.Parse(_cals.FirstOrDefault(c => c.Id == e.CalendarId)?.Color ?? "");

    void Render()
    {
        _first = Week.First(DateTime.Today, _cfg.Range);
        var shown = _events.Where(e => !_cfg.HiddenCalendars.Contains(e.CalendarId)).ToList();
        var days = Enumerable.Range(0, 7).Select(i => _first.AddDays(i)).Select(d => (day: d, events: shown.Where(e => e.OnDay(d)).OrderByDescending(e => e.AllDay).ThenBy(e => e.Start).ThenBy(e => e.Title).ToList())).ToList();
        _range.Text = $"{_first:M/d}（{Week.Name(_first)}）到 {_first.AddDays(6):M/d}（{Week.Name(_first.AddDays(6))}）";
        _agenda.SetData(days, ColorOf); _calList.SetData(_cals, _cfg.HiddenCalendars);

        NoteRow Row(EventItem e, DateTime d) => new("", e, e.TimeText(d), ColorOf(e));
        string Name(DateTime d) => (d - DateTime.Today).Days is >= 0 and <= 2 ? $"{Week.Relative(d, DateTime.Today)} {d:M/d} ({Week.Name(d)})" : $"{d:M/d} ({Week.Name(d)})";
        List<NoteContent> want = _service == null ? [] : _cfg.Split switch
        {
            1 => [.. shown.Select(e => (e, d: e.Start.Date < _first ? _first : e.Start.Date)).Where(p => p.d < _first.AddDays(7)).OrderBy(p => p.d).ThenByDescending(p => p.e.AllDay).ThenBy(p => p.e.Start)
                .Select(p => new NoteContent($"e:{p.e.CalendarId}/{p.e.Id}", $"e:{p.e.CalendarId}/{p.e.Id}", Name(p.d), p.d, (p.d - _first).Days + 1, [Row(p.e, p.d)]))],
            2 => [new NoteContent("week", "week", $"{_first:M/d}–{_first.AddDays(6):M/d}", DateTime.Today, 1, [.. days.Where(d => d.events.Count > 0).SelectMany(d => d.events.Select(e => Row(e, d.day)).Prepend(new NoteRow(Name(d.day), null, "", default)))])],
            _ => [.. days.Select((d, i) => new NoteContent("day:" + i, d.day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), Name(d.day), d.day, i + 1, [.. d.events.Select(e => Row(e, d.day))]))],
        };
        // 本機便條排在最後，沒有連結 Google 也會顯示
        want.AddRange(_memos.Select(m => new NoteContent(m.Key, m.Key, m.Name, DateTime.Today, m.Kind == MemoKind.Todo ? 4 : 8, [], m)));
        _want = want;
        var keys = want.Select(w => w.Key).ToHashSet();
        foreach (var k in _notes.Keys.Where(k => !keys.Contains(k)).ToArray()) { if (_notes[k] is MemoForm f) f.Finish(); _notes[k].Discard(); _notes.Remove(k); }
        // 已經過去或刪除的活動，不再保留它的便利貼位置
        if (_cfg.Split == 1 && _service != null && !_demo && _lastSync != default) foreach (var k in _cfg.Notes.Keys.Where(k => k.StartsWith("e:") && !keys.Contains(k)).ToArray()) { _cfg.Notes.Remove(k); _cfg.Show.Remove(k); }
        foreach (var w in want)
        {
            var state = _cfg.NoteOf(w.Key);
            bool show = !_private && _cfg.NotesVisible && Chosen(w);
            if (_notes.TryGetValue(w.Key, out var note)) { note.Wanted = show; note.SetContent(w); if (!show) note.Hide(); continue; }
            if (!show) continue;
            _notes[w.Key] = note = w.Memo is { } memo ? MakeMemo(w, state, memo) : MakeNote(w, state); note.Wanted = true;
            note.OpenMain += ShowMain;
            note.StateChanged += () => { _cfg.Save(); Flow(); ShowStatus(); };
            var made = note;
            note.HideNote += () => { if (_want.FirstOrDefault(c => c.Key == made.Key) is { } c) Choose(c, false); };
            note.Relayout();
            if (state is { Placed: true, X: { } nx, Y: { } ny }) { note.Spot = new(nx, ny); note.KeepVisible(); }
        }
        _order = [.. want.Select(w => w.Key)];
        Flow();
        foreach (var k in _order) if (_notes.TryGetValue(k, out var n) && n.Wanted && !n.IsVisible) { n.Show(); if (n.State.Placed) n.KeepVisible(); }
        _cfg.Save(); ShowBar(); ShowStatus();
    }

    NoteForm MakeNote(NoteContent c, NoteState state) { var n = new NoteForm(c, state); n.EditEvent += EditEvent; n.AddEvent += AddEvent; return n; }

    bool NotesShown => _notes.Values.Any(n => n.IsVisible);
    bool AllFolded => NotesShown && _notes.Values.Where(n => n.Wanted).All(n => n.State.Folded);

    void ShowNotes(bool on)
    {
        _cfg.NotesVisible = on;
        // 每一張都被個別關掉時，按「顯示」就全部恢復
        if (on && !_want.Any(Chosen)) foreach (var k in _cfg.Show.Where(p => !p.Value).Select(p => p.Key).ToArray()) _cfg.Show.Remove(k);
        Render();
    }

    // ── 本機便條 ───────────────────────────

    bool _memoWarned;

    void SaveMemos()
    {
        try { MemoStore.Save(_memos); _memoWarned = false; }
        catch (Exception e) { if (_memoWarned) return; _memoWarned = true; _ = Dialog.Ask(null, "便條沒有存檔成功，請先把內容複製到別的地方。\n" + e.Message); }
    }

    void FillMemo(ItemCollection items) { items.Add(Make.Item("待辦事項", () => AddMemo(MemoKind.Todo))); items.Add(Make.Item("一般文字", () => AddMemo(MemoKind.Text))); }

    void AddMemo(MemoKind kind)
    {
        var memo = new Memo { Kind = kind };
        _memos.Add(memo); SaveMemos();
        if (_private) { _private = false; Mac.Unhide(); }
        _cfg.NotesVisible = true;
        var s = _cfg.NoteOf(memo.Key); s.Folded = false;
        Render();
        // 等選單關閉再開始輸入，焦點才不會被搶走
        Dispatcher.UIThread.Post(() => { if (_notes.TryGetValue(memo.Key, out var n)) ((MemoForm)n).Start(); }, DispatcherPriority.Background);
    }

    MemoForm MakeMemo(NoteContent c, NoteState state, Memo memo)
    {
        var n = new MemoForm(c, state);
        n.Edited += () => { SaveMemos(); if (!n.Editing) Dispatcher.UIThread.Post(() => { if (!n.Busy) Flow(); }); };
        n.DeleteMemo += async () =>
        {
            n.Commit();
            if (!memo.IsEmpty && !await Dialog.Ask(null, $"要刪除便條「{memo.Name}」嗎？刪除後無法復原。", "刪除", "取消")) return;
            _memos.Remove(memo); SaveMemos(); _cfg.Notes.Remove(memo.Key); _cfg.Show.Remove(memo.Key);
            Dispatcher.UIThread.Post(Render);
        };
        return n;
    }

    // ── 個別選擇要顯示的便利貼 ─────────────────────

    List<NoteContent> _want = [];

    /// <summary>有個別指定就照指定；沒有的話，沒有活動的日子不顯示。</summary>
    bool Chosen(NoteContent c) => _cfg.Show.TryGetValue(c.ShowKey, out bool v) ? v : !(_cfg.HideEmpty && c.Rows.Count == 0 && c.Key != "week" && c.Memo == null);
    void Choose(NoteContent c, bool show) { _cfg.Show[c.ShowKey] = show; if (show) _cfg.NotesVisible = true; Render(); }

    /// <summary>在按鈕旁邊開啟選單。</summary>
    static void Popup(Action<ItemCollection> fill, Control at, Rectangle? part, PlacementMode mode)
    {
        var m = new ContextMenu { Placement = mode, PlacementTarget = at };
        if (part is { } r) m.PlacementRect = new Rect(r.X, r.Y, r.Width, r.Height);
        fill(m.Items); m.Open(at);
    }

    static string PickText(NoteContent w)
    {
        int n = w.Rows.Count(r => r.Event != null);
        return w.Memo is { } memo ? "便條　" + memo.Name + (memo.Items.Count > 0 ? $"　{memo.Items.Count(i => i.Done)}/{memo.Items.Count}" : "") : w.Key.StartsWith("e:") ? $"{w.Title}　{w.Rows[0].Event!.Title}" : n > 0 ? $"{w.Title}　{n} 項" : $"{w.Title}　沒有活動";
    }
    void PickAll() { foreach (var c in _want) _cfg.Show[c.ShowKey] = true; _cfg.NotesVisible = true; Render(); }
    void PickEmpty()
    {
        _cfg.HideEmpty = !_cfg.HideEmpty;
        foreach (var c in _want.Where(c => c.Rows.Count == 0 && c.Memo == null)) _cfg.Show.Remove(c.ShowKey);      // 讓新的設定立刻套用
        Render();
    }
    void PickOne(string key) { if (_want.FirstOrDefault(c => c.Key == key) is { } c) Choose(c, !Chosen(c)); }

    /// <summary>勾選清單，可以連續勾好幾張再關閉。</summary>
    void FillPick(ItemCollection items)
    {
        var boxes = new List<(MenuItem item, string key)>(); MenuItem empty = null!;
        void Refresh() { foreach (var (i, k) in boxes) i.IsChecked = _want.FirstOrDefault(c => c.Key == k) is { } c && Chosen(c); empty.IsChecked = _cfg.HideEmpty; }
        bool split = false;
        foreach (var w in _want)
        {
            string key = w.Key;
            if (w.Memo != null && !split) { split = true; if (items.Count > 0) items.Add(new Separator()); }
            var i = Make.Item(PickText(w), () => { PickOne(key); Refresh(); }, Chosen(w), true);
            boxes.Add((i, key)); items.Add(i);
        }
        items.Add(new Separator());
        items.Add(Make.Item("全部顯示", () => { PickAll(); Refresh(); }, null, true));
        items.Add(empty = Make.Item("沒有活動的日子不顯示", () => { PickEmpty(); Refresh(); }, _cfg.HideEmpty, true));
    }

    // ── 選單列圖示 ──────────────────────────

    TrayIcon? _tray; readonly NativeMenu _trayMenu = []; string _trayState = "";

    /// <summary>內容有變化才重建，避免開著的選單閃動。</summary>
    void ShowTray()
    {
        string state = $"{_cfg.Bar}|{NotesShown}|{_service != null}|{_cfg.HideEmpty}|" + string.Join("|", _want.Select(w => PickText(w) + Chosen(w)));
        if (state == _trayState) return;
        _trayState = state;
        static NativeMenuItem Item(string t, Action a, bool? check = null)
        {
            var i = new NativeMenuItem(t); if (check is { } on) { i.ToggleType = NativeMenuItemToggleType.CheckBox; i.IsChecked = on; }
            i.Click += (_, _) => a(); return i;
        }
        var memo = new NativeMenuItem("新增便條") { Menu = [Item("待辦事項", () => AddMemo(MemoKind.Todo)), Item("一般文字", () => AddMemo(MemoKind.Text))] };
        var pick = new NativeMenu();
        foreach (var w in _want) { string key = w.Key; pick.Add(Item(PickText(w), () => PickOne(key), Chosen(w))); }
        pick.Add(new NativeMenuItemSeparator()); pick.Add(Item("全部顯示", PickAll)); pick.Add(Item("沒有活動的日子不顯示", PickEmpty, _cfg.HideEmpty));
        _trayMenu.Items.Clear();
        foreach (var i in new NativeMenuItemBase[]
        {
            Item("開啟主畫面", ShowMain), Item(_cfg.Bar ? "關閉小工具" : "開啟小工具", () => SetBar(!_cfg.Bar)), Item("新增活動…", () => AddEvent(DateTime.Today)), memo,
            Item(NotesShown ? "隱藏便利貼" : "顯示便利貼", () => ShowNotes(!NotesShown)), new NativeMenuItem("選擇便利貼") { Menu = pick, IsEnabled = _want.Count > 0 }, Item("立即同步", () => _ = SyncAsync()),
            new NativeMenuItemSeparator(), Item("結束程式", () => _quit()),
        }) _trayMenu.Items.Add(i);
    }

    /// <summary>在小工具上按右鍵時的選單。</summary>
    void FillBarMenu(ItemCollection items)
    {
        items.Add(Make.Item("開啟主畫面", ShowMain)); items.Add(Make.Item("關閉小工具", () => SetBar(false))); items.Add(Make.Item(NotesShown ? "隱藏便利貼" : "顯示便利貼", () => ShowNotes(!NotesShown)));
        items.Add(Make.Item("立即同步", () => _ = SyncAsync())); items.Add(new Separator()); items.Add(Make.Item("結束程式", () => _quit()));
    }

    // ── 浮動小工具 ──────────────────────────

    FloatBar? _bar;

    void SetBar(bool on)
    {
        _cfg.Bar = on; _cfg.Save(); ShowBar(); Flow(); ShowStatus();
        if (!on && !IsVisible && !_private) ShowMain();       // 避免兩個都不見，找不到程式
    }

    void ShowBar()
    {
        if (_private) return;                                 // 整個程式都隱藏著
        if (!_cfg.Bar) { _bar?.Hide(); return; }
        if (_bar == null)
        {
            var bar = _bar = new FloatBar(_cfg.BarAt);
            bar.MenuAsked += () => Popup(FillBarMenu, bar.Face, null, PlacementMode.Pointer);
            bar.Moved += () => { _cfg.Save(); Flow(); };
            bar.Pressed += (id, at, mode) =>
            {
                switch (id)
                {
                    case "add": AddEvent(DateTime.Today); break;
                    case "notes": ShowNotes(!NotesShown); break;
                    case "fold": FoldAll(); break;
                    case "pick": Popup(FillPick, bar.Face, at, mode); break;
                    case "memo": Popup(FillMemo, bar.Face, at, mode); break;
                    case "sync": _ = SyncAsync(); break;
                    case "main": if (IsVisible && WindowState != WindowState.Minimized) { if (!_dialog) Hide(); } else ShowMain(); break;
                }
            };
        }
        if (!_bar.IsVisible) _bar.Show();
    }

    void FoldAll() { bool f = !AllFolded; All(n => n.SetFolded(f), () => { }, n => n.Folded = f); }

    void All(Action<DeskNote> live, Action remember, Action<NoteState> saved)
    {
        remember();
        foreach (var s in _cfg.Notes.Values) saved(s);
        foreach (var n in _notes.Values) live(n);
        Flow(); _cfg.Save(); ShowStatus();
    }

    /// <summary>從螢幕右上角開始，找第一個不會蓋到其他便利貼的位置。</summary>
    void PlaceFree(DeskNote note, HashSet<DeskNote> done)
    {
        var a = BareWindow.PrimaryArea(this); int gap = 10;
        // 讓出小工具標籤的寬度
        int tab = _cfg.Bar ? FloatBar.TabThick : 0;
        if (_cfg.BarAt.Side == Side.Right) a.Width -= tab; else if (_cfg.BarAt.Side == Side.Top) { a.Y += tab; a.Height -= tab; }
        var used = _notes.Values.Where(n => n != note && n.Wanted && (n.State.Placed || done.Contains(n))).Select(n => n.Box).ToList();
        var spot = new Point(a.Right - gap - note.Box.Width, a.Y + gap);
        for (int x = a.Right - gap - note.Box.Width; x >= a.X; )
        {
            int y = a.Y + gap, left = x;
            while (y + note.Box.Height <= a.Bottom)
            {
                var r = new Rectangle(x, y, note.Box.Width, note.Box.Height); r.Inflate(gap - 1, gap - 1);
                var hit = used.Where(u => u.IntersectsWith(r)).ToList();
                if (hit.Count == 0) { spot = new(x, y); goto found; }
                y = hit.Max(u => u.Bottom) + gap; left = Math.Min(left, hit.Min(u => u.X));
            }
            x = Math.Min(x - 1, left - gap - note.Box.Width);
        }
        found:
        note.Spot = spot; done.Add(note);
    }

    List<string> _order = [];

    /// <summary>沒有被拖曳過的便利貼由程式排列，內容增減或收合時會自動靠攏。</summary>
    void Flow()
    {
        var done = new HashSet<DeskNote>();
        foreach (var k in _order) if (_notes.TryGetValue(k, out var n) && n.Wanted && !n.State.Placed)
            {
                // 正在打字的便條留在原地
                if (n is MemoForm { Editing: true, IsVisible: true }) done.Add(n); else PlaceFree(n, done);
            }
    }

    void Tidy()
    {
        foreach (var n in _cfg.Notes.Values) { n.X = n.Y = null; n.Placed = false; }
        Flow();
        _cfg.Save();
    }

    void ShowStatus()
    {
        bool on = _service != null;
        _pill.Text = _demo ? "範例模式" : _syncing ? "同步中…" : !on ? "尚未連結" : _notice != "" ? "需要留意" : "已連結";
        _pillCard.Background = Look.Brush(!on ? Look.Card : _demo ? Look.Of(4) : _notice != "" ? Look.Pink : Look.Mint);
        _account.Text = _demo ? "這是範例資料，可以隨意新增和刪除，關閉後不會保留。" : !on ? "連結後，活動會顯示成桌面上的便利貼。" : _cals.FirstOrDefault(c => c.Primary)?.Id ?? "Google 帳號";
        _connect.Text = Linked ? "中斷連結" : "連結 Google"; _connect.FillColor = Linked ? Look.Soft : Look.Pink;
        _demoButton.Text = _demo ? "結束試用" : Linked ? "重新連結" : "試用範例";
        _toggle.Text = NotesShown ? "隱藏便利貼" : "顯示便利貼"; _toggle.IsEnabled = _pick.IsEnabled = _want.Count > 0;
        _barButton.Text = _cfg.Bar ? "關閉小工具" : "開啟小工具";
        _bar?.SetState(on, _want.Count > 0, NotesShown, AllFolded, _syncing, _notice != "");
        _fold.Text = AllFolded ? "全部展開" : "全部收合"; _fold.IsEnabled = NotesShown; _add.IsEnabled = _syncButton.IsEnabled = on; if (_syncing) _syncButton.IsEnabled = false;
        _detail.Color = _notice != "" ? Look.PinkDeep : Look.Muted;
        _detail.Text = _notice != "" ? _notice : on && _lastSync != default && _cfg.NotesVisible && !_want.Any(Chosen) ? "目前沒有要顯示的便利貼。\n按「選擇…」可以挑選要顯示的日子。" : (_hotkey == "" || !on ? "" : $"投影前按 {_hotkey}，全部立刻隱藏\n") + (_lastSync == default || !on ? "" : $"上次同步 {(_lastSync.Date == DateTime.Today ? "" : _lastSync.ToString("M/d "))}{_lastSync:HH:mm}，每 5 分鐘自動更新");
        ShowTray();
    }

    public void ShowMain()
    {
        if (_private) { Mac.Unhide(); Reveal(); }
        Mac.Activate(); Show(); if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Activate(); ShowStatus();
    }

    public void ShowHelp()
    {
        if (_help is { IsVisible: true }) { _help.Activate(); return; }
        Mac.Activate(); _help = new HelpForm(); _help.Show();
    }

    async void OnClose(object? sender, WindowClosingEventArgs e)
    {
        if (_exiting || e.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown) return;
        e.Cancel = true;
        if (_service == null && !_cfg.Bar && _memos.Count == 0) { _quit(); return; }
        if (!_cfg.TrayHintShown) { _cfg.TrayHintShown = true; _cfg.Save(); await Dialog.Ask(this, "關閉主畫面後，便利貼會留在桌面。\n要再開啟主畫面，請按 Dock 的圖示，或螢幕上方選單列的便利貼圖示。\n要結束程式，請按 Command + Q。", "知道了"); }
        Hide();
    }

    /// <summary>結束程式前保存內容。</summary>
    public void SaveAll()
    {
        if (_exiting) return;
        _exiting = true; _timer.Stop();
        foreach (var m in _notes.Values.OfType<MemoForm>()) m.Finish();
        SaveMemos(); _cfg.Save();
        foreach (var n in _notes.Values) n.Discard();
        _bar?.Discard();
    }
}
