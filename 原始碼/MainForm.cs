using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DeskNotes;

internal sealed class MainForm : Form
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

    readonly Config _cfg = Config.Load();
    readonly AgendaView _agenda = new() { AccessibleName = "最近一週的活動" };
    readonly CalendarList _calList = new() { AccessibleName = "要顯示的行事曆" };
    readonly Label _pill = Lbl("尚未連結", 10, FontStyle.Bold, Theme.Ink), _account = Lbl("", 9.5f, FontStyle.Regular, Theme.Muted), _range = Lbl("", 9.5f, FontStyle.Regular, Theme.Muted), _detail = Lbl("", 9.5f, FontStyle.Regular, Theme.Muted);
    readonly Card _pillCard = new() { FillColor = Theme.Card, Radius = 40 };
    readonly PillButton _connect = new() { Text = "連結 Google", FillColor = Theme.Pink }, _demoButton = new() { Text = "試用範例", FillColor = Theme.Of(4) }, _toggle = new() { FillColor = Theme.Blue }, _pick = new() { Text = "選擇…", FillColor = Theme.Of(6) }, _barButton = new() { FillColor = Theme.Mint }, _memoButton = new() { Text = "＋ 便條", FillColor = Theme.Of(4) };
    readonly PillButton _add = new() { Text = "＋ 新增活動", FillColor = Theme.Mint }, _syncButton = new() { Text = "立即同步", FillColor = Theme.Of(1) }, _fold = new() { FillColor = Theme.Of(5) };
    readonly Segmented _split = new("一天一張", "一個活動一張", "整週一張") { AccessibleName = "便利貼分法" }, _roll = new("今天起 7 天", "週一到週日") { AccessibleName = "日期範圍" };
    readonly Switch _pin = new() { Text = "最上層" };
    readonly Switch _startup = new() { Text = "開機自動啟動" };
    readonly NotifyIcon _tray = new() { Text = Program.Name };
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 20_000 };
    readonly Dictionary<string, DeskNote> _notes = [];
    readonly List<Memo> _memos = MemoStore.Load();
    HelpForm? _help;

    ICalendarService? _service; GoogleAuth? _auth; bool _demo;
    List<CalendarInfo> _cals = []; List<EventItem> _events = [];
    DateTime _first = Week.First(DateTime.Today, true), _today = DateTime.Today, _lastSync, _lastTry;
    bool _syncing, _again, _exiting, _dialog, _loading = true;
    int _version;                                  // 登入或登出後，丟棄還在路上的舊同步結果

    static Label Lbl(string t, float size, FontStyle st, Color c) => new() { Text = t, Font = new Font(Theme.Font, size, st), ForeColor = c, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
    static LinkLabel Link(string t) => new() { Text = t, LinkColor = Theme.BlueDeep, ActiveLinkColor = Theme.PinkDeep, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft };
    static void Put(Control p, Control c, int x, int y, int w, int h) { c.SetBounds(x, y, w, h); p.Controls.Add(c); }

    public static void OpenWeb(string url)
    {
        if (!url.StartsWith("https://")) return;
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
        catch { MessageBox.Show("無法開啟瀏覽器，請自行輸入網址：\n" + url, Program.Name); }
    }

    public MainForm(bool demo, bool startup)
    {
        _demoStart = demo; _quiet = startup;
        SuspendLayout();
        AutoScaleDimensions = new(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        Text = Program.Name; Font = new Font(Theme.Font, 10); BackColor = Theme.Back; ForeColor = Theme.Ink;
        Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new(960, 640); DoubleBuffered = true;

        Put(this, Lbl(Program.Name, 16, FontStyle.Bold, Theme.Ink), 24, 14, 104, 40);
        Put(this, Lbl("把行事曆和待辦貼在桌面上", 9.5f, FontStyle.Regular, Theme.Muted), 132, 18, 326, 36);
        var help = new PillButton { Text = "使用說明", FillColor = Theme.Of(5) }; Put(this, help, 590, 16, 114, 36);
        Put(this, _barButton, 468, 16, 114, 36); _barButton.Click += (_, _) => SetBar(!_cfg.Bar);
        Put(this, _pillCard, 716, 16, 220, 36); _pill.TextAlign = ContentAlignment.MiddleCenter; Put(_pillCard, _pill, 12, 2, 196, 31);

        var a = new Card(); Put(this, a, 20, 64, 600, 396);
        Put(a, Lbl("最近一週", 12, FontStyle.Bold, Theme.Ink), 20, 10, 84, 34); Put(a, _range, 106, 11, 200, 34);
        Put(a, _syncButton, 354, 10, 100, 34); Put(a, _add, 460, 10, 122, 34);
        Put(a, _agenda, 20, 54, 566, 328);

        var o = new Card(); Put(this, o, 20, 474, 600, 118);
        Put(o, _split, 16, 14, 334, 36); Put(o, _roll, 364, 14, 220, 36);
        Put(o, Lbl("全部", 10, FontStyle.Regular, Theme.Muted), 20, 66, 40, 36);
        int x = 60;
        foreach (int z in new[] { 50, 100, 150 }) { var b = new PillButton { Text = z + "%", FillColor = Theme.Of(z / 50 + 1) }; b.Click += (_, _) => All(n => n.SetZoom(z), () => _cfg.DefaultZoom = z, n => n.Zoom = z); Put(o, b, x, 66, 66, 36); x += 72; }
        Put(o, _pin, 286, 66, 100, 36); Put(o, _fold, 392, 66, 92, 36);
        var tidy = new PillButton { Text = "排列整齊", FillColor = Theme.Of(6) }; Put(o, tidy, 490, 66, 94, 36);

        var r = new Card(); Put(this, r, 636, 64, 304, 396);
        Put(r, Lbl("Google 行事曆", 12, FontStyle.Bold, Theme.Ink), 20, 10, 200, 34);
        _account.AutoEllipsis = true; Put(r, _account, 20, 44, 264, 40);
        Put(r, _connect, 20, 90, 130, 38); Put(r, _demoButton, 156, 90, 128, 38);
        Put(r, new Panel { BackColor = Theme.Line }, 20, 142, 264, 1);
        Put(r, Lbl("要顯示的行事曆", 10, FontStyle.Bold, Theme.Ink), 20, 150, 200, 30);
        Put(r, _calList, 16, 182, 276, 154);
        Put(r, new Panel { BackColor = Theme.Line }, 20, 344, 264, 1); Put(r, _startup, 20, 350, 264, 36);

        Put(this, _toggle, 636, 474, 138, 54); Put(this, _pick, 778, 474, 72, 54); Put(this, _memoButton, 854, 474, 86, 54); _toggle.Font = new Font(Theme.Font, 12.5f, FontStyle.Bold);
        _detail.TextAlign = ContentAlignment.TopCenter; Put(this, _detail, 636, 534, 304, 66);

        // 署名與授權
        var foot = new FlowLayoutPanel { WrapContents = false, BackColor = Color.Transparent };
        void Foot(Label l, string url = "")
        {
            l.Font = new Font(Theme.Font, 9.5f); l.AutoSize = true; l.Margin = Padding.Empty; l.BackColor = Color.Transparent;
            if (l is LinkLabel k) { k.LinkBehavior = LinkBehavior.AlwaysUnderline; k.LinkClicked += (_, _) => OpenWeb(url); }
            foot.Controls.Add(l);
        }
        Foot(Lbl("Made by", 9.5f, FontStyle.Regular, Theme.Ink)); Foot(Link("阿剛老師"), "https://kentxchang.blogspot.tw");
        Foot(Lbl("　", 9.5f, FontStyle.Regular, Theme.Ink)); Foot(Link("創用 CC BY-NC-SA 3.0 台灣"), "https://creativecommons.org/licenses/by-nc-sa/3.0/tw/");
        Foot(Lbl("：歡迎分享與改作，請標示作者、不作商業使用，並以相同方式分享。", 9.5f, FontStyle.Regular, Theme.Muted));
        Put(this, foot, 26, 604, 908, 28);
        ResumeLayout(false); PerformLayout();

        _split.Index = _cfg.Split; _roll.Index = _cfg.Rolling ? 0 : 1; _pin.Checked = _cfg.DefaultPin; Startup.Refresh(); _startup.Checked = Startup.Enabled; _loading = false;
        _split.Changed += (_, _) => { _cfg.Split = _split.Index; _cfg.Save(); Render(); };
        _roll.Changed += (_, _) => { _cfg.Rolling = _roll.Index == 0; _cfg.Save(); Render(); _ = SyncAsync(); };
        _pin.CheckedChanged += (_, _) => { if (!_loading) All(n => n.SetPin(_pin.Checked), () => _cfg.DefaultPin = _pin.Checked, n => n.Pin = _pin.Checked); };
        _startup.CheckedChanged += (_, _) =>
        {
            if (_loading) return;
            try { Startup.Set(_startup.Checked); }
            catch (Exception e) { _loading = true; _startup.Checked = Startup.Enabled; _loading = false; MessageBox.Show(this, "無法變更開機自動啟動：\n" + e.Message, Text); }
        };
        _fold.Click += (_, _) => { bool f = !AllFolded; All(n => n.SetFolded(f), () => { }, n => n.Folded = f); };
        tidy.Click += (_, _) => Tidy();
        _pick.Click += (_, _) => ShowPick(_pick.PointToScreen(new Point(0, _pick.Height)), ToolStripDropDownDirection.BelowRight);
        _memoButton.Click += (_, _) => ShowMemoMenu(_memoButton.PointToScreen(new Point(0, _memoButton.Height)), ToolStripDropDownDirection.BelowRight);
        _toggle.Click += (_, _) => ShowNotes(!NotesShown);
        help.Click += (_, _) => { if (_help is { IsDisposed: false }) _help.Activate(); else { _help = new HelpForm(); _help.Show(this); } };
        _agenda.Edit += EditEvent; _agenda.Add += AddEvent;
        _add.Click += (_, _) => AddEvent(DateTime.Today);
        _syncButton.Click += (_, _) => _ = SyncAsync();
        _connect.Click += (_, _) => { if (Linked) Logout(); else Connect(); };
        _demoButton.Click += (_, _) => { if (_demo) StopService(); else if (Linked) Connect(); else StartDemo(); };
        _calList.Toggle += id => { if (!_cfg.HiddenCalendars.Remove(id)) _cfg.HiddenCalendars.Add(id); _cfg.Save(); Render(); _ = SyncAsync(); };

        var menu = new ContextMenuStrip { Font = new Font(Theme.Font, 10), ShowImageMargin = false };
        menu.Items.Add("開啟主畫面", null, (_, _) => ShowMain());
        var tBar = menu.Items.Add("", null, (_, _) => SetBar(!_cfg.Bar));
        menu.Items.Add("新增活動…", null, (_, _) => AddEvent(DateTime.Today));
        var tMemo = new ToolStripMenuItem("新增便條"); tMemo.DropDown.Font = menu.Font; menu.Items.Add(tMemo);
        tMemo.DropDownItems.Add("待辦事項", null, (_, _) => AddMemo(MemoKind.Todo)); tMemo.DropDownItems.Add("一般文字", null, (_, _) => AddMemo(MemoKind.Text));
        var tToggle = menu.Items.Add("", null, (_, _) => ShowNotes(!NotesShown));
        var tPick = new ToolStripMenuItem("選擇便利貼"); menu.Items.Add(tPick); tPick.DropDown.Font = menu.Font;
        tPick.DropDown.Closing += KeepOpen;
        menu.Items.Add("立即同步", null, (_, _) => _ = SyncAsync());
        menu.Items.Add(new ToolStripSeparator()); menu.Items.Add("結束程式", null, (_, _) => { _exiting = true; Close(); });
        menu.Opening += (_, _) => { tBar.Text = _cfg.Bar ? "關閉小工具" : "開啟小工具"; tToggle.Text = NotesShown ? "隱藏便利貼" : "顯示便利貼"; FillPick(tPick.DropDownItems); tPick.Enabled = _want.Count > 0; };
        _tray.Icon = Icon; _tray.ContextMenuStrip = menu; _tray.Visible = true; _tray.DoubleClick += (_, _) => ShowMain();

        _timer.Tick += (_, _) =>
        {
            if (_today != DateTime.Today) { _today = DateTime.Today; Render(); _ = SyncAsync(); }       // 過了午夜
            else if (DateTime.UtcNow - _lastTry > TimeSpan.FromMinutes(5)) _ = SyncAsync();
        };
    }

    // ── 啟動與快速鍵 ─────────────────────────

    readonly bool _demoStart; bool _quiet, _began, _mainWasOpen, _private; readonly bool _firstRun = Config.FirstRun;
    readonly List<(Form form, Point at)> _cloaked = [];
    string _hotkey = "";
    [DllImport("user32.dll")] static extern bool RegisterHotKey(nint hwnd, int id, uint mod, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(nint hwnd, int id);

    /// <summary>開機自動啟動時不跳出主畫面，只顯示便利貼。</summary>
    protected override void SetVisibleCore(bool value)
    {
        if (!_began)
        {
            _began = true;
            if (!IsHandleCreated) CreateHandle();
            BeginInvoke(Begin);
            // 有小工具時不跳出主畫面；第一次使用要先連結，所以例外
            if (_cfg.Bar ? HasSession || !_firstRun : HasSession && _quiet) { base.SetVisibleCore(false); return; }
        }
        base.SetVisibleCore(value);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // 被其他軟體占用時換下一組
        foreach (var (mod, key, name) in new[] { (0x4003u, Keys.H, "Ctrl + Alt + H"), (0x4003u, Keys.N, "Ctrl + Alt + N"), (0x4006u, Keys.F9, "Ctrl + Shift + F9") })
            if (RegisterHotKey(Handle, 1, mod, (uint)key)) { _hotkey = name; break; }
    }
    protected override void OnHandleDestroyed(EventArgs e) { UnregisterHotKey(Handle, 1); base.OnHandleDestroyed(e); }
    protected override void WndProc(ref Message m) { if (m.Msg == 0x0312) Privacy(); base.WndProc(ref m); }

    /// <summary>上課投影前一鍵隱藏便利貼和主畫面，再按一次恢復。</summary>
    void Privacy()
    {
        bool open = Visible && WindowState != FormWindowState.Minimized;
        bool bar = _bar is { Visible: true };
        if (_cloaked.Count == 0 && (NotesShown || open || bar))
        {
            _private = true;
            // 開著的編輯視窗先移到畫面外，已經輸入的內容不會不見
            _cloaked.AddRange(Application.OpenForms.Cast<Form>().Where(f => f != this && f is not DeskNote and not FloatBar && f.Visible).Select(f => (f, f.Location)));
            foreach (var (f, _) in _cloaked) f.Location = new(-20000, -20000);
            _mainWasOpen = open; _cfg.NotesVisible = false; Hide(); Render();
        }
        else
        {
            _private = false; _cfg.NotesVisible = true; Render(); if (_mainWasOpen) ShowMain();
            foreach (var (f, at) in _cloaked.Where(c => !c.form.IsDisposed)) { f.Location = at; f.Activate(); }
            _cloaked.Clear();
        }
    }

    void Begin()
    {
        if (_demoStart) StartDemo();
        else if (HasSession)
        {
            if (Config.LoadSecret<Cache>("cache.dat") is { } c) { _cals = c.Calendars; _events = c.Events; _lastSync = c.Saved; }
            if (Config.LoadSecret<GasSession>("gas.dat") is { } gas) StartGas(gas); else StartGoogle(Config.LoadSecret<GoogleSession>("google.dat")!);
        }
        else Render();
        _timer.Start();
    }

    bool Linked => _service != null && !_demo;

    // ── 連線 ─────────────────────────────

    void Connect()
    {
        if (_dialog) return;
        _dialog = true;
        try
        {
            using var f = new SetupForm(Http, Config.LoadSecret<GasSession>("gas.dat"), Config.LoadSecret<ClientInfo>("client.dat"), _auth != null);
            if (f.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                // 兩種方式同時只用一種
                if (f.Gas != null) { Config.SaveSecret("gas.dat", f.Gas); Config.DeleteSecret("google.dat"); }
                else { Config.SaveSecret("google.dat", f.Google); Config.DeleteSecret("gas.dat"); }
            }
            catch (Exception e) { MessageBox.Show(this, "無法保存連線資料，下次開啟時要重新連結。\n" + e.Message, Text); }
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

    void Logout()
    {
        string more = _auth != null ? "同時會撤銷 Google 的授權。" : "如果網址曾經外流，請到 Apps Script 的「部署」→「管理部署作業」，把部署作業封存，網址就會失效。";
        if (_dialog || MessageBox.Show(this, "要中斷連結，並刪除這台電腦上的連線資料和活動快取嗎？\nGoogle 行事曆裡的活動不會受影響。\n\n" + more, Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
        var auth = _auth;
        foreach (var f in new[] { "gas.dat", "google.dat", "cache.dat" }) Config.DeleteSecret(f);
        StopService(); _ = auth?.RevokeAsync();
    }

    string _notice = "";

    async Task SyncAsync()
    {
        if (_service == null) return;
        if (_syncing) { _again = true; return; }
        _syncing = true; _syncButton.Enabled = false; ShowStatus();
        do
        {
            _again = false; _lastTry = DateTime.UtcNow;
            int version = _version; var service = _service; if (service == null) break;
            try
            {
                var from = Week.First(DateTime.Today, _cfg.Rolling);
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
        _syncing = false; _syncButton.Enabled = _service != null; ShowStatus();
    }

    // ── 活動 ─────────────────────────────

    void AddEvent(DateTime day)
    {
        if (_service == null) { ShowMain(); if (MessageBox.Show(this, "還沒連結 Google 行事曆，要現在連結嗎？", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) Connect(); return; }
        if (!_cals.Any(c => c.CanWrite)) { MessageBox.Show("目前沒有可以寫入的行事曆，請先同步。", Text); return; }
        var now = DateTime.Now; var start = day.Date == now.Date ? now.Date.AddHours(Math.Min(now.Hour + 1, 23)) : day.Date.AddHours(9);
        var cal = _cals.Where(c => c.CanWrite).OrderBy(c => _cfg.HiddenCalendars.Contains(c.Id)).ThenByDescending(c => c.Primary).First();
        Open(new EventItem { CalendarId = cal.Id, Start = start, End = start.AddHours(1) }, true);
    }

    void EditEvent(EventItem e) => Open(e, false);

    void Open(EventItem e, bool isNew)
    {
        if (_dialog || _service is not { } service) return;
        _dialog = true;
        try
        {
            using var f = new EventForm(e, isNew, _cals, (n, series) => isNew ? service.AddAsync(n) : service.UpdateAsync(e, n, series), series => service.DeleteAsync(e, series), service.SilentGuests);
            if (f.ShowDialog() == DialogResult.OK) _ = SyncAsync();
        }
        finally { _dialog = false; }
    }

    // ── 畫面 ─────────────────────────────

    Color ColorOf(EventItem e) => Theme.Parse(_cals.FirstOrDefault(c => c.Id == e.CalendarId)?.Color ?? "");

    void Render()
    {
        _first = Week.First(DateTime.Today, _cfg.Rolling);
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
            2 => [new NoteContent("week", "week", $"{_first:M/d}–{_first.AddDays(6):M/d} 一週行事", DateTime.Today, 1, [.. days.Where(d => d.events.Count > 0).SelectMany(d => d.events.Select(e => Row(e, d.day)).Prepend(new NoteRow(Name(d.day), null, "", default)))])],
            _ => [.. days.Select((d, i) => new NoteContent("day:" + i, d.day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), Name(d.day), d.day, i + 1, [.. d.events.Select(e => Row(e, d.day))]))],
        };
        // 本機便條排在最後，沒有連結 Google 也會顯示
        want.AddRange(_memos.Select(m => new NoteContent(m.Key, m.Key, m.Name, DateTime.Today, m.Kind == MemoKind.Todo ? 4 : 8, [], m)));
        _want = want;
        var keys = want.Select(w => w.Key).ToHashSet();
        foreach (var k in _notes.Keys.Where(k => !keys.Contains(k)).ToArray()) { _notes[k].Dispose(); _notes.Remove(k); }
        // 已經過去或刪除的活動，不再保留它的便利貼位置
        if (_cfg.Split == 1 && _service != null && !_demo && _lastSync != default) foreach (var k in _cfg.Notes.Keys.Where(k => k.StartsWith("e:") && !keys.Contains(k)).ToArray()) { _cfg.Notes.Remove(k); _cfg.Show.Remove(k); }
        foreach (var w in want)
        {
            var state = _cfg.NoteOf(w.Key);
            bool show = _cfg.NotesVisible && Chosen(w);
            if (_notes.TryGetValue(w.Key, out var note)) { note.Wanted = show; note.SetContent(w); if (!show) note.Hide(); continue; }
            if (!show) continue;
            _notes[w.Key] = note = w.Memo is { } memo ? MakeMemo(w, state, memo) : MakeNote(w, state); note.Wanted = true;
            note.OpenMain += ShowMain;
            note.StateChanged += () => { _cfg.Save(); Flow(); ShowStatus(); };
            var made = note;
            note.HideNote += () => { if (_want.FirstOrDefault(c => c.Key == made.Key) is { } c) Choose(c, false); };
            _ = note.Handle;
            if (state is { Placed: true, X: { } nx, Y: { } ny }) { note.Location = new(nx, ny); note.Relayout(); note.KeepVisible(); }
        }
        _order = [.. want.Select(w => w.Key)];
        Flow();
        foreach (var k in _order) if (_notes.TryGetValue(k, out var n) && n.Wanted && !n.Visible) { n.Show(); if (n.State.Placed) n.KeepVisible(); }
        _cfg.Save(); ShowBar(); ShowStatus();
    }

    NoteForm MakeNote(NoteContent c, NoteState state) { var n = new NoteForm(c, state); n.EditEvent += EditEvent; n.AddEvent += AddEvent; return n; }

    bool NotesShown => _notes.Values.Any(n => n.Visible);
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
        catch (Exception e) { if (_memoWarned) return; _memoWarned = true; MessageBox.Show("便條沒有存檔成功，請先把內容複製到別的地方。\n" + e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    void ShowMemoMenu(Point at, ToolStripDropDownDirection to)
    {
        var m = new ContextMenuStrip { Font = new Font(Theme.Font, 10), ShowImageMargin = false };
        m.Items.Add("待辦事項", null, (_, _) => AddMemo(MemoKind.Todo)); m.Items.Add("一般文字", null, (_, _) => AddMemo(MemoKind.Text));
        m.Closed += (_, _) => BeginInvoke(m.Dispose); m.Show(at, to);
    }

    void AddMemo(MemoKind kind)
    {
        var memo = new Memo { Kind = kind };
        _memos.Add(memo); SaveMemos();
        _private = false; _cfg.NotesVisible = true;
        var s = _cfg.NoteOf(memo.Key); s.Folded = false;
        Render();
        if (_notes.TryGetValue(memo.Key, out var n)) ((MemoForm)n).Start();
    }

    MemoForm MakeMemo(NoteContent c, NoteState state, Memo memo)
    {
        var n = new MemoForm(c, state);
        n.Edited += () => { SaveMemos(); if (!n.Editing && MouseButtons == MouseButtons.None) Flow(); };
        n.DeleteMemo += () =>
        {
            n.Commit();
            if (!memo.IsEmpty && MessageBox.Show(n, $"要刪除便條「{memo.Name}」嗎？刪除後無法復原。", Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
            _memos.Remove(memo); SaveMemos(); _cfg.Notes.Remove(memo.Key); _cfg.Show.Remove(memo.Key);
            BeginInvoke(Render);
        };
        return n;
    }

    // ── 個別選擇要顯示的便利貼 ─────────────────────

    List<NoteContent> _want = [];

    /// <summary>有個別指定就照指定；沒有的話，沒有活動的日子不顯示。</summary>
    bool Chosen(NoteContent c) => _cfg.Show.TryGetValue(c.ShowKey, out bool v) ? v : !(_cfg.HideEmpty && c.Rows.Count == 0 && c.Key != "week" && c.Memo == null);
    void Choose(NoteContent c, bool show) { _cfg.Show[c.ShowKey] = show; if (show) _cfg.NotesVisible = true; Render(); }

    static void KeepOpen(object? s, ToolStripDropDownClosingEventArgs e) { if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked) e.Cancel = true; }

    void ShowPick(Point at, ToolStripDropDownDirection to)
    {
        var m = new ContextMenuStrip { Font = new Font(Theme.Font, 10) };
        FillPick(m.Items); m.Closing += KeepOpen; m.Closed += (_, _) => BeginInvoke(m.Dispose); m.Show(at, to);
    }

    /// <summary>勾選清單，可以連續勾好幾張再關閉。</summary>
    void FillPick(ToolStripItemCollection items)
    {
        items.Clear();
        var boxes = new List<(ToolStripMenuItem item, string key)>();
        var empty = new ToolStripMenuItem("沒有活動的日子不顯示") { Checked = _cfg.HideEmpty };
        void Refresh() { foreach (var (i, k) in boxes) i.Checked = _want.FirstOrDefault(c => c.Key == k) is { } c && Chosen(c); empty.Checked = _cfg.HideEmpty; }
        bool split = false;
        foreach (var w in _want)
        {
            string key = w.Key; int n = w.Rows.Count(r => r.Event != null);
            if (w.Memo != null && !split) { split = true; if (items.Count > 0) items.Add(new ToolStripSeparator()); }
            string text = w.Memo is { } memo ? "便條　" + memo.Name + (memo.Items.Count > 0 ? $"　{memo.Items.Count(i => i.Done)}/{memo.Items.Count}" : "") : w.Key.StartsWith("e:") ? $"{w.Title}　{w.Rows[0].Event!.Title}" : n > 0 ? $"{w.Title}　{n} 項" : $"{w.Title}　沒有活動";
            var i = new ToolStripMenuItem(text.Replace("&", "&&")) { Checked = Chosen(w) };
            i.Click += (_, _) => { if (_want.FirstOrDefault(c => c.Key == key) is { } c) Choose(c, !Chosen(c)); Refresh(); };
            boxes.Add((i, key)); items.Add(i);
        }
        items.Add(new ToolStripSeparator());
        var all = new ToolStripMenuItem("全部顯示"); all.Click += (_, _) => { foreach (var c in _want) _cfg.Show[c.ShowKey] = true; _cfg.NotesVisible = true; Render(); Refresh(); }; items.Add(all);
        empty.Click += (_, _) =>
        {
            _cfg.HideEmpty = !_cfg.HideEmpty;
            foreach (var c in _want.Where(c => c.Rows.Count == 0 && c.Memo == null)) _cfg.Show.Remove(c.ShowKey);      // 讓新的設定立刻套用
            Render(); Refresh();
        };
        items.Add(empty);
    }

    // ── 浮動小工具 ──────────────────────────

    FloatBar? _bar;

    void SetBar(bool on)
    {
        _cfg.Bar = on; _cfg.Save(); ShowBar(); Flow(); ShowStatus();
        if (!on && !Visible && !_private) ShowMain();       // 避免兩個都不見，找不到程式
    }

    /// <summary>預設顯示小工具；一鍵隱藏時也要跟著隱藏。</summary>
    void ShowBar()
    {
        if (!_cfg.Bar || _private) { _bar?.Hide(); return; }
        if (_bar == null)
        {
            _bar = new FloatBar(_cfg.BarAt);
            _bar.MenuAsked += p => _tray.ContextMenuStrip!.Show(p);
            _bar.Moved += () => { _cfg.Save(); Flow(); };
            _bar.Pressed += (id, at, to) =>
            {
                switch (id)
                {
                    case "add": AddEvent(DateTime.Today); break;
                    case "notes": ShowNotes(!NotesShown); break;
                    case "fold": bool f = !AllFolded; All(n => n.SetFolded(f), () => { }, n => n.Folded = f); break;
                    case "pick": ShowPick(at, to); break;
                    case "memo": ShowMemoMenu(at, to); break;
                    case "sync": _ = SyncAsync(); break;
                    case "main": if (Visible && WindowState != FormWindowState.Minimized) { if (!_dialog) Hide(); } else ShowMain(); break;
                }
            };
        }
        if (!_bar.Visible) _bar.Show();
    }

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
        var a = Screen.PrimaryScreen!.WorkingArea; int gap = 10 * DeviceDpi / 96;
        // 讓出小工具標籤的寬度
        int tab = _cfg.Bar ? FloatBar.TabThick * DeviceDpi / 96 : 0;
        if (_cfg.BarAt.Side == Side.Right) a.Width -= tab; else if (_cfg.BarAt.Side == Side.Top) { a.Y += tab; a.Height -= tab; }
        var used = _notes.Values.Where(n => n != note && n.Wanted && (n.State.Placed || done.Contains(n))).Select(n => n.Bounds).ToList();
        var spot = new Point(a.Right - gap - note.Width, a.Y + gap);
        for (int x = a.Right - gap - note.Width; x >= a.X; )
        {
            int y = a.Y + gap, left = x;
            while (y + note.Height <= a.Bottom)
            {
                var r = new Rectangle(x, y, note.Width, note.Height); r.Inflate(gap - 1, gap - 1);
                var hit = used.Where(u => u.IntersectsWith(r)).ToList();
                if (hit.Count == 0) { spot = new(x, y); goto found; }
                y = hit.Max(u => u.Bottom) + gap; left = Math.Min(left, hit.Min(u => u.X));
            }
            x = Math.Min(x - 1, left - gap - note.Width);
        }
        found:
        note.Location = spot; done.Add(note);
    }

    List<string> _order = [];

    /// <summary>沒有被拖曳過的便利貼由程式排列，內容增減或收合時會自動靠攏。</summary>
    void Flow()
    {
        var done = new HashSet<DeskNote>();
        foreach (var k in _order) if (_notes.TryGetValue(k, out var n) && n.Wanted && !n.State.Placed)
            {
                // 正在打字的便條留在原地
                if (n is MemoForm { Editing: true, Visible: true }) done.Add(n); else PlaceFree(n, done);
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
        _pillCard.FillColor = !on ? Theme.Card : _demo ? Theme.Of(4) : _notice != "" ? Theme.Pink : Theme.Mint; _pillCard.Invalidate();
        _account.Text = _demo ? "這是範例資料，可以隨意新增和刪除，關閉後不會保留。" : !on ? "連結後，活動會顯示成桌面上的便利貼。" : _cals.FirstOrDefault(c => c.Primary)?.Id ?? "Google 帳號";
        _connect.Text = Linked ? "中斷連結" : "連結 Google"; _connect.FillColor = Linked ? Theme.Soft : Theme.Pink; _connect.Invalidate();
        _demoButton.Text = _demo ? "結束試用" : Linked ? "重新連結" : "試用範例";
        _toggle.Text = NotesShown ? "隱藏便利貼" : "顯示便利貼"; _toggle.Enabled = _pick.Enabled = _want.Count > 0;
        _barButton.Text = _cfg.Bar ? "關閉小工具" : "開啟小工具";
        _bar?.SetState(on, _want.Count > 0, NotesShown, AllFolded, _syncing, _notice != "");
        _fold.Text = AllFolded ? "全部展開" : "全部收合"; _fold.Enabled = NotesShown; _add.Enabled = _syncButton.Enabled = on; if (_syncing) _syncButton.Enabled = false;
        _detail.ForeColor = _notice != "" ? Theme.PinkDeep : Theme.Muted;
        _detail.Text = _notice != "" ? _notice : on && _lastSync != default && _cfg.NotesVisible && !_want.Any(Chosen) ? "目前沒有要顯示的便利貼。\n按「選擇…」可以挑選要顯示的日子。" : (_hotkey == "" || !on ? "" : $"投影前按 {_hotkey}，全部立刻隱藏\n") + (_lastSync == default || !on ? "" : $"上次同步 {(_lastSync.Date == DateTime.Today ? "" : _lastSync.ToString("M/d "))}{_lastSync:HH:mm}，每 5 分鐘自動更新");
    }

    public void ShowMain() { if (_private) { _private = false; ShowBar(); } Show(); if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Activate(); }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!_exiting && e.CloseReason == CloseReason.UserClosing && (_service != null || _cfg.Bar || _memos.Count > 0))
        {
            e.Cancel = true; Hide();
            if (!_cfg.TrayHintShown) { _cfg.TrayHintShown = true; _cfg.Save(); _tray.ShowBalloonTip(5000, Program.Name, "便利貼會留在桌面。要開啟主畫面，請按兩下這個圖示；要結束，請按右鍵。", ToolTipIcon.Info); }
            return;
        }
        foreach (var m in _notes.Values.OfType<MemoForm>()) m.Commit();
        SaveMemos(); _cfg.Save(); _tray.Visible = false;
    }
}
