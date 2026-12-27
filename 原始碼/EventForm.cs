using System.Diagnostics;

namespace DeskNotes;

/// <summary>新增、修改、刪除活動。</summary>
internal sealed class EventForm : Form
{
    readonly EventItem _old; readonly bool _new; readonly List<CalendarInfo> _cals;
    readonly Func<EventItem, bool, Task> _save; readonly Func<bool, Task> _delete;
    readonly TextBox _title = Box(), _place = Box(), _notes = Box();
    readonly ComboBoxCard _cal = new();
    readonly Switch _allDay = new() { Text = "全天活動" };
    readonly DateTimePicker _d1 = Date(), _t1 = Time(), _d2 = Date(), _t2 = Time();
    readonly Segmented _scope = new("只改這一次", "整個系列") { AccessibleName = "重複活動的修改範圍" };
    readonly PillButton _ok = new() { Text = "儲存", FillColor = Theme.Blue }, _del = new() { Text = "刪除", FillColor = Theme.Pink }, _cancel = new() { Text = "取消", FillColor = Theme.Soft };
    readonly Label _msg = Lbl("", Theme.PinkDeep);
    DateTime _lastStart; bool _loading = true, _busy;

    static TextBox Box() => new() { BorderStyle = BorderStyle.None, BackColor = Theme.Soft, ForeColor = Theme.Ink };
    static DateTimePicker Date() => new() { Format = DateTimePickerFormat.Custom, CustomFormat = "yyyy/MM/dd  ddd" };
    static DateTimePicker Time() => new() { Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm", ShowUpDown = true };
    static Label Lbl(string t, Color c) => new() { Text = t, ForeColor = c, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };

    public EventForm(EventItem e, bool isNew, List<CalendarInfo> calendars, Func<EventItem, bool, Task> save, Func<bool, Task> delete, bool silentGuests)
    {
        _old = e; _new = isNew; _cals = calendars; _save = save; _delete = delete;
        bool writable = isNew || (!e.Locked && calendars.Any(c => c.Id == e.CalendarId && c.CanWrite));
        SuspendLayout();
        AutoScaleDimensions = new(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        Text = isNew ? "新增活動" : writable ? "修改活動" : "活動內容"; Font = new Font(Theme.Font, 10.5f); BackColor = Theme.Back; ForeColor = Theme.Ink;
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; StartPosition = FormStartPosition.CenterScreen; TopMost = true; KeyPreview = true;
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch { }

        int extra = e.IsSeries ? 46 : 0;
        ClientSize = new(500, 498 + extra);
        var c = new Card(); Put(this, c, 16, 16, 468, 382 + extra);
        int y = 16;
        void Row(string t, Control input, int h)
        {
            Put(c, Lbl(t, Theme.Muted), 18, y, 66, 34);
            if (input is TextBox box) { var frame = new TextFrame(box); Put(c, frame, 86, y, 364, h); box.AccessibleName = t; } else Put(c, input, 86, y, 364, h);
            y += h + 10;
        }
        Row("標題", _title, 36); Row("行事曆", _cal, 36);
        Put(c, _allDay, 86, y, 200, 32); y += 40;
        Put(c, Lbl("開始", Theme.Muted), 18, y, 66, 30); Put(c, _d1, 86, y, 200, 30); Put(c, _t1, 296, y, 96, 30); y += 40;
        Put(c, Lbl("結束", Theme.Muted), 18, y, 66, 30); Put(c, _d2, 86, y, 200, 30); Put(c, _t2, 296, y, 96, 30); y += 42;
        Row("地點", _place, 36);
        _notes.Multiline = true; _notes.ScrollBars = ScrollBars.Vertical; _notes.AcceptsReturn = true; Row("說明", _notes, 84);
        if (e.IsSeries) { Put(c, Lbl("重複活動", Theme.Muted), 18, y, 68, 36); Put(c, _scope, 86, y, 364, 36); }

        Put(this, _msg, 20, 402 + extra, 460, 44);
        int by = 446 + extra;
        if (!isNew && writable) Put(this, _del, 16, by, 96, 40);
        if (!isNew && e.Link.StartsWith("https://"))
        {
            var web = new LinkLabel { Text = "在瀏覽器開啟", LinkColor = Theme.BlueDeep, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft };
            web.LinkClicked += (_, _) => MainForm.OpenWeb(e.Link); Put(this, web, writable ? 122 : 20, by, 120, 40);
        }
        Put(this, _cancel, writable ? 270 : 388, by, 96, 40); if (writable) Put(this, _ok, 376, by, 108, 40); else _cancel.Text = "關閉";
        ResumeLayout(false); PerformLayout();

        foreach (var k in isNew ? calendars.Where(k => k.CanWrite) : calendars.Where(k => k.Id == e.CalendarId)) _cal.Box.Items.Add(new Choice(k));
        for (int i = 0; i < _cal.Box.Items.Count; i++) if (((Choice)_cal.Box.Items[i]!).Cal.Id == e.CalendarId) _cal.Box.SelectedIndex = i;
        if (_cal.Box.SelectedIndex < 0 && _cal.Box.Items.Count > 0) _cal.Box.SelectedIndex = 0;
        _cal.Enabled = isNew;
        _title.Text = e.Title; _place.Text = e.Location; _notes.Text = e.Notes.ReplaceLineEndings("\r\n");
        _allDay.Checked = e.AllDay;
        var start = e.AllDay ? e.Start.Date.AddHours(8) : e.Start; var end = e.AllDay ? e.End.Date.AddDays(-1).AddHours(9) : e.End;
        _d1.Value = start.Date; _t1.Value = start; _d2.Value = end.Date; _t2.Value = end; _lastStart = start;
        foreach (var x in new Control[] { _title, _place, _notes }) ((TextBox)x).ReadOnly = !writable;
        foreach (var x in new Control[] { _allDay, _d1, _t1, _d2, _t2 }) x.Enabled = writable;
        if (!writable) _msg.Text = e.Locked ? "這是 Google 自動產生的活動，只能查看。" : "這個行事曆只能查看，不能修改。";
        else if (e.HasGuests) { _msg.ForeColor = Theme.Muted; _msg.Text = silentGuests ? "這個活動有邀請對象。修改或刪除時，不會寄通知信給對方。" : "這個活動有邀請對象，修改或刪除可能也會影響對方的行事曆。"; }
        ShowTimes(); _loading = false;

        _allDay.CheckedChanged += (_, _) => ShowTimes();
        // 改開始時間時，結束時間跟著移動，長度不變
        void StartMoved() { if (_loading) return; var d = Start - _lastStart; _lastStart = Start; _loading = true; var n = End + d; _d2.Value = n.Date; _t2.Value = n; _loading = false; }
        _d1.ValueChanged += (_, _) => StartMoved(); _t1.ValueChanged += (_, _) => StartMoved();
        _ok.Click += async (_, _) => await SaveAsync();
        _del.Click += async (_, _) => await DeleteAsync();
        _cancel.Click += (_, _) => Close();
        KeyDown += (_, k) => { if (k.KeyCode == Keys.Escape && !_busy) Close(); if (k.Control && k.KeyCode is Keys.Enter or Keys.S && writable) { k.SuppressKeyPress = true; _ = SaveAsync(); } };
        FormClosing += (_, k) => { if (_busy) k.Cancel = true; };
        Shown += (_, _) => { Activate(); if (writable) { _title.Focus(); _title.SelectionStart = _title.TextLength; } else _cancel.Focus(); };
    }

    sealed record Choice(CalendarInfo Cal) { public override string ToString() => Cal.Name; }
    static void Put(Control p, Control c, int x, int y, int w, int h) { c.SetBounds(x, y, w, h); p.Controls.Add(c); }
    static DateTime Minute(DateTime t) => new(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0);
    DateTime Start => _d1.Value.Date + Minute(_t1.Value).TimeOfDay;
    DateTime End => _d2.Value.Date + Minute(_t2.Value).TimeOfDay;
    void ShowTimes() => _t1.Visible = _t2.Visible = !_allDay.Checked;

    async Task SaveAsync()
    {
        if (_busy) return;
        bool all = _allDay.Checked;
        var a = all ? _d1.Value.Date : Start; var b = all ? _d2.Value.Date.AddDays(1) : End;
        string? error = _title.Text.Trim() == "" ? "請輸入標題。" : b < a || (all && b <= a) ? "結束時間不能早於開始時間。" : _cal.Box.SelectedItem == null ? "沒有可以寫入的行事曆。" : null;
        if (error != null) { Say(error); return; }
        // 說明沒有動過就保留原文，避免只因換行符號不同而覆寫
        string notes = _notes.Text == _old.Notes.ReplaceLineEndings("\r\n") ? _old.Notes : _notes.Text.ReplaceLineEndings("\n");
        var e = _old with
        {
            CalendarId = ((Choice)_cal.Box.SelectedItem!).Cal.Id, Title = _title.Text.Trim() == _old.Title.Trim() ? _old.Title : _title.Text.Trim(),
            Location = _place.Text, Notes = notes, AllDay = all, Start = a, End = b,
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
        if (MessageBox.Show(this, q, "刪除活動", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.OK) await RunAsync(() => _delete(Series), "刪除中…");
    }

    async Task RunAsync(Func<Task> work, string text)
    {
        _busy = true; Say(text, true); _ok.Enabled = _del.Enabled = _cancel.Enabled = false;
        string? error = null; bool stale = false;
        try { await work(); }
        catch (FriendlyException e) { error = e.Message; stale = e.Reason == FriendlyException.Kind.Changed; }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { error = "連不上 Google，還沒確認是否完成。請檢查網路，重新整理後再試。"; }
        catch (Exception e) { error = "沒有完成：" + e.Message; }
        _busy = false; _ok.Enabled = _del.Enabled = _cancel.Enabled = true;
        if (error == null) { DialogResult = DialogResult.OK; Close(); return; }
        if (stale) { MessageBox.Show(this, error, Text, MessageBoxButtons.OK, MessageBoxIcon.Information); DialogResult = DialogResult.OK; Close(); return; }
        Say(error);
    }

    void Say(string s, bool calm = false) { _msg.ForeColor = calm ? Theme.Muted : Theme.PinkDeep; _msg.Text = s; }
}
