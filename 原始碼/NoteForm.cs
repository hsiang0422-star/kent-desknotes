namespace DeskNotes;

/// <summary>一張便利貼要顯示的內容。Day 有值時，按「＋」會新增到那一天。ShowKey 用來記住這一張要不要顯示。Memo 有值時是本機便條。</summary>
internal sealed record NoteContent(string Key, string ShowKey, string Title, DateTime Day, int Color, List<NoteRow> Rows, Memo? Memo = null);
/// <summary>Event 為 null 時是整週便利貼裡的日期小標。</summary>
internal sealed record NoteRow(string Head, EventItem? Event, string Time, Color Bar);

/// <summary>顯示 Google 行事曆活動的便利貼。</summary>
internal sealed class NoteForm(NoteContent content, NoteState state) : DeskNote(content, state)
{
    public event Action<EventItem>? EditEvent;
    public event Action<DateTime>? AddEvent;

    protected override bool CanResize => _content.Key == "week";
    protected override int WidthUnits => _content.Key == "week" ? Math.Clamp(_state.CustomWidth ?? 300, 220, 2000) : 280;
    protected override int MaxView => _content.Key == "week" ? 460 : 280;
    protected override int MinView => _content.Rows.Count == 1 ? 60 : 84;
    // 50% 或收合時只留三個按鈕，其餘用右鍵選單
    protected override string[] HeaderButtons => _state.Zoom == 50 || _state.Folded ? ["hide", "pin", "fold"] : ["hide", "pin", "fold", "zoom", "add"];
    protected override string HeaderText
    {
        get
        {
            int count = _content.Rows.Count(r => r.Event != null);
            // 收合時仍看得出內容：單一活動顯示名稱，其他顯示項數
            return !_state.Folded ? (_state.Zoom == 50 && _content.Title.Contains("天 ") ? _content.Title.Split(" (")[0] : _content.Title)
                : _content.Key.StartsWith("e:") ? $"{_content.Day:M/d} {(_content.Rows[0].Event!.Title is { Length: > 0 } t0 ? t0 : "（無標題）")}"
                : _state.Zoom != 50 && count > 0 ? $"{_content.Title}・{count} 項" : _content.Title;
        }
    }

    protected override int Body(Graphics g, bool draw)
    {
        int w = S(WidthUnits), pad = S(12), y = S(8), top = HeaderH - _scroll;
        bool small = _state.Zoom == 50;
        using var time = F(12.5f, FontStyle.Bold); using var title = F(15); using var sub = F(12); using var head = F(13, FontStyle.Bold);
        const TextFormatFlags wrap = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix, line = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        if (_content.Rows.Count == 0)
        {
            if (draw) Theme.Text(g, "沒有活動", title, new Rectangle(0, HeaderH, w, _view), Theme.Ink);
            return S(84);
        }
        foreach (var r in _content.Rows)
        {
            if (r.Event is not { } e)
            {
                if (y > S(8)) y += S(6);
                int hh = head.Height + S(4);
                if (draw) Theme.Text(g, r.Head, head, new Rectangle(pad, top + y, w - 2 * pad, hh), Theme.Ink, line);
                y += hh; continue;
            }
            int x = pad + S(14), tw = w - x - pad - S(8), inner = S(6);
            string name = e.Title == "" ? "（無標題）" : e.Title;
            int timeH = time.Height;
            int titleH = small ? title.Height : Math.Min(TextRenderer.MeasureText(g, name, title, new Size(tw, 9999), wrap).Height, title.Height * 3);
            bool place = !small && e.Location != "";
            int h = inner * 2 + timeH + titleH + (place ? sub.Height : 0);
            var box = new Rectangle(pad, top + y, w - 2 * pad, h);
            if (draw && box.Bottom > HeaderH && box.Top < Height)
            {
                bool hot = _hot == "e" + e.CalendarId + e.Id;
                Theme.Fill(g, new RectangleF(box.X, box.Y, box.Width, box.Height), S(16), hot ? Color.White : Mix(Fill, Color.White, .62f), hot ? Theme.BlueDeep : null);
                Theme.Fill(g, new RectangleF(box.X + S(6), box.Y + S(7), Math.Max(3, S(4)), box.Height - S(14)), S(4), r.Bar);
                int ty = box.Y + inner;
                Theme.Text(g, r.Time + (e.IsSeries && !small ? "　重複" : ""), time, new Rectangle(x, ty, tw, timeH), Theme.Muted2, line); ty += timeH;
                TextRenderer.DrawText(g, name, title, new Rectangle(x, ty, tw, titleH), Theme.Ink, small ? line | TextFormatFlags.NoPrefix : wrap); ty += titleH;
                if (place) Theme.Text(g, e.Location, sub, new Rectangle(x, ty, tw, sub.Height), Theme.Muted2, line);
                _hits.Add((Rectangle.Intersect(box, new Rectangle(0, HeaderH, w, _view)), "e" + e.CalendarId + e.Id));
            }
            y += h + S(6);
        }
        return y + S(4);
    }

    EventItem? EventOf(string id) => _content.Rows.FirstOrDefault(r => r.Event is { } e && "e" + e.CalendarId + e.Id == id)?.Event;

    protected override string TipOf(string id) => id == "add" ? "新增活動" : "點一下可以修改或刪除";
    protected override void Pressed(string id)
    {
        if (id == "add") AddEvent?.Invoke(_content.Day); else if (EventOf(id) is { } e) EditEvent?.Invoke(e);
    }
    protected override void MenuHead(Action<string, Action, bool> item, Action line, string id)
    {
        if (EventOf(id) is { } e) { item("修改或刪除這個活動…", () => EditEvent?.Invoke(e), false); line(); }
        item("新增活動…", () => AddEvent?.Invoke(_content.Day), false);
    }
}
