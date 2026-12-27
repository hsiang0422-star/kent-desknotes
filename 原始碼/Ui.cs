using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace DeskNotes;

/// <summary>馬卡龍配色與自繪控制項。</summary>
internal static class Theme
{
    public static readonly Color
        Back = Hex(0xDDEFFA), Card = Hex(0xFFFFFF), Soft = Hex(0xEEF7FD), Line = Hex(0xC3E0F2),
        Ink = Hex(0x35506B), Muted = Hex(0x5F7A93), Blue = Hex(0x9FD3F2), BlueDeep = Hex(0x2F7FB0),
        Muted2 = Hex(0x4A657F),
        Pink = Hex(0xF9C6D4), PinkDeep = Hex(0xA83A5C), Mint = Hex(0xBDE8D3), MintDeep = Hex(0x24735A);
    /// <summary>每張便利貼依序使用的顏色。</summary>
    public static readonly Color[] Macarons = [Hex(0xA9D8F5), Hex(0xF9C6D4), Hex(0xBDE8D3), Hex(0xFBE5A6), Hex(0xD8CCF4), Hex(0xFFD2B8), Hex(0xB9E6EA), Hex(0xF3C9EA), Hex(0xD5E8A8)];
    public const string Font = "Microsoft JhengHei UI";

    static Color Hex(int v) => Color.FromArgb(unchecked((int)0xFF000000) | v);
    public static Color Of(int number) => Macarons[(number - 1) % Macarons.Length];
    /// <summary>Google 的 #rrggbb 顏色。</summary>
    public static Color Parse(string s) => s.Length == 7 && int.TryParse(s.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out int v) ? Hex(v) : BlueDeep;
    public static Color Shade(Color c, double f) => Color.FromArgb((int)(c.R * f), (int)(c.G * f), (int)(c.B * f));

    public static GraphicsPath Round(RectangleF r, float d)
    {
        var p = new GraphicsPath();
        d = Math.Max(1, Math.Min(d, Math.Min(r.Width, r.Height)));
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Fill(Graphics g, RectangleF r, float d, Color fill, Color? line = null, float width = 1)
    {
        using var p = Round(r, d); using var b = new SolidBrush(fill);
        g.FillPath(b, p);
        if (line is { } c) { using var pen = new Pen(c, width); g.DrawPath(pen, p); }
    }

    public static void Text(Graphics g, string s, Font f, Rectangle r, Color c, TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter) =>
        TextRenderer.DrawText(g, s, f, r, c, flags | TextFormatFlags.NoPrefix);
}

internal sealed class Card : Panel
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Color FillColor { get; set; } = Theme.Card;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public int Radius { get; set; } = 28;
    public Card() { DoubleBuffered = true; ResizeRedraw = true; BackColor = Theme.Card; }
    protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.Clear(Parent?.BackColor ?? Theme.Back);
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.Fill(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), Radius * DeviceDpi / 96f, FillColor);
    }
}

internal sealed class PillButton : Button
{
    bool _hover, _down;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Color FillColor { get; set; } = Theme.Blue;
    public PillButton() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); ForeColor = Theme.Ink; Cursor = Cursors.Hand; }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { _hover = _down = false; base.OnMouseLeave(e); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { _down = true; base.OnMouseDown(e); Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { _down = false; base.OnMouseUp(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Parent?.BackColor ?? Theme.Back); g.SmoothingMode = SmoothingMode.AntiAlias;
        var c = !Enabled ? Color.FromArgb(226, 234, 240) : _down ? Theme.Shade(FillColor, .88) : _hover ? Theme.Shade(FillColor, .95) : FillColor;
        var r = new RectangleF(1.5f, 1.5f, Width - 4, Height - 4);
        Theme.Fill(g, r, Height, c, Focused && ShowFocusCues ? Theme.BlueDeep : null, 2);
        Theme.Text(g, Text, Font, ClientRectangle, Enabled ? ForeColor : Color.FromArgb(120, 138, 152));
    }
}

/// <summary>一排選一個的膠囊按鈕。</summary>
internal sealed class Segmented : Control
{
    readonly string[] _items; int _index;
    public event EventHandler? Changed;
    public Segmented(params string[] items)
    {
        _items = items; TabStop = true; Cursor = Cursors.Hand;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
    }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Index { get => _index; set { value = Math.Clamp(value, 0, _items.Length - 1); if (_index == value) return; _index = value; Invalidate(); Changed?.Invoke(this, EventArgs.Empty); } }
    protected override void OnMouseDown(MouseEventArgs e) { Focus(); Index = e.X * _items.Length / Math.Max(1, Width); base.OnMouseDown(e); }
    protected override bool IsInputKey(Keys k) => k is Keys.Left or Keys.Right || base.IsInputKey(k);
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Left) Index--; else if (e.KeyCode == Keys.Right) Index++; base.OnKeyDown(e); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Parent?.BackColor ?? Theme.Card); g.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.Fill(g, new RectangleF(1, 1, Width - 3, Height - 3), Height, Theme.Soft, Focused ? Theme.BlueDeep : Theme.Line);
        float w = Width / (float)_items.Length;
        for (int i = 0; i < _items.Length; i++)
        {
            if (i == _index) Theme.Fill(g, new RectangleF(i * w + 4, 4, w - 9, Height - 9), Height, Theme.Pink);
            Theme.Text(g, _items[i], Font, new Rectangle((int)(i * w), 0, (int)w, Height), Theme.Ink);
        }
    }
}

internal sealed class Switch : CheckBox
{
    public Switch() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true); AutoSize = false; Cursor = Cursors.Hand; }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Parent?.BackColor ?? Theme.Card); g.SmoothingMode = SmoothingMode.AntiAlias;
        float h = 22 * DeviceDpi / 96f, w = h * 1.85f, y = (Height - h) / 2;
        Theme.Fill(g, new RectangleF(1, y, w, h), h, Checked ? Theme.Mint : Color.FromArgb(215, 226, 234), Focused ? Theme.BlueDeep : Checked ? Theme.MintDeep : Theme.Muted);
        using var b = new SolidBrush(Color.White); using var pen = new Pen(Checked ? Theme.MintDeep : Theme.Muted);
        var k = new RectangleF(Checked ? w - h + 4 : 4, y + 3, h - 6, h - 6);
        g.FillEllipse(b, k); g.DrawEllipse(pen, k);
        Theme.Text(g, Text, Font, new Rectangle((int)w + 8, 0, Width - (int)w - 8, Height), Theme.Ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>圓角外框的下拉選單。</summary>
internal sealed class ComboBoxCard : Control
{
    public readonly ComboBox Box = new() { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Theme.Soft, ForeColor = Theme.Ink, DrawMode = DrawMode.OwnerDrawFixed };
    public ComboBoxCard()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Soft; Controls.Add(Box);
        Box.DrawItem += (_, e) =>
        {
            bool hot = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
            using var b = new SolidBrush(hot ? Theme.Pink : Theme.Soft);
            e.Graphics.FillRectangle(b, e.Bounds);
            if (e.Index >= 0) Theme.Text(e.Graphics, Box.Items[e.Index]!.ToString()!, Box.Font, e.Bounds, Theme.Ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        };
        Box.SizeChanged += (_, _) => Box.Top = (Height - Box.Height) / 2;
        Box.GotFocus += (_, _) => Invalidate(); Box.LostFocus += (_, _) => Invalidate();
    }
    protected override bool ScaleChildren => false;     // 位置由 Place 依縮放後的大小計算
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Place(); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Place(); }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Place(); }
    void Place()
    {
        Box.ItemHeight = Math.Max(16, Font.Height + 2);
        int m = Height / 3;
        Box.SetBounds(m, (Height - Box.Height) / 2, Width - 2 * m, Box.Height);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? Theme.Card); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.Fill(e.Graphics, new RectangleF(1, 1, Width - 3, Height - 3), Height, Theme.Soft, Box.Focused ? Theme.BlueDeep : Theme.Line);
    }
}


/// <summary>圓形的步驟編號。</summary>
internal sealed class Badge : Control
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)] public Color Tint { get; set; } = Theme.Blue;
    public Badge() => SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.Fill(e.Graphics, new RectangleF(1, 1, Width - 3, Height - 3), Height, Tint);
        using var f = new Font(Font, FontStyle.Bold); Theme.Text(e.Graphics, Text, f, ClientRectangle, Theme.Ink);
    }
}

/// <summary>自繪清單的共同部分：捲動、滑鼠停留、點選。</summary>
internal abstract class ScrollList : Control
{
    int _offset, _total; string _hot = "";
    readonly List<(Rectangle r, string id)> _hits = [];
    protected float K => DeviceDpi / 96f;
    protected int S(float v) => (int)Math.Round(v * K);
    protected string Hot => _hot;
    protected ScrollList() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true); TabStop = true; }
    /// <summary>從 y 開始畫出全部內容，回傳內容高度。</summary>
    protected abstract int Draw(Graphics g, int y);
    protected abstract void Pick(string id);
    protected void Area(Rectangle r, string id) => _hits.Add((r, id));
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Theme.Card); g.SmoothingMode = SmoothingMode.AntiAlias; _hits.Clear();
        _total = Draw(g, -_offset);
        int max = Math.Max(0, _total - Height);
        if (_offset > max) { _offset = max; Invalidate(); return; }
        if (max > 0) { float t = Math.Max(S(24), Height * (float)Height / _total); Theme.Fill(g, new RectangleF(Width - S(5), (Height - t) * _offset / max, S(4), t), S(4), Theme.Blue); }
    }
    void ScrollTo(int v) { _offset = Math.Clamp(v, 0, Math.Max(0, _total - Height)); Invalidate(); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); ScrollTo(_offset - e.Delta * S(48) / 120); if (e is HandledMouseEventArgs h) h.Handled = true; }
    protected override bool IsInputKey(Keys k) => k is Keys.Up or Keys.Down || base.IsInputKey(k);
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode is Keys.Up or Keys.Down) ScrollTo(_offset + (e.KeyCode == Keys.Up ? -1 : 1) * S(48)); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); string h = _hits.LastOrDefault(x => x.r.Contains(e.Location)).id ?? ""; if (h != _hot) { _hot = h; Cursor = h == "" ? Cursors.Default : Cursors.Hand; Invalidate(); } }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_hot != "") { _hot = ""; Invalidate(); } }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); }
    protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); if (e.Button == MouseButtons.Left && _hits.LastOrDefault(x => x.r.Contains(e.Location)).id is { } id) Pick(id); }
}

/// <summary>主畫面的一週活動清單。</summary>
internal sealed class AgendaView : ScrollList
{
    List<(DateTime day, List<EventItem> events)> _days = []; Func<EventItem, Color> _color = _ => Theme.Blue;
    public event Action<EventItem>? Edit; public event Action<DateTime>? Add;
    public void SetData(List<(DateTime, List<EventItem>)> days, Func<EventItem, Color> color) { _days = days; _color = color; Invalidate(); }
    protected override int Draw(Graphics g, int y)
    {
        int y0 = y; using var bold = new Font(Theme.Font, 10.5f, FontStyle.Bold); using var small = new Font(Theme.Font, 9); using var f = new Font(Theme.Font, 10);
        const TextFormatFlags left = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        for (int i = 0; i < _days.Count; i++)
        {
            var (day, events) = _days[i];
            int h = Math.Max(S(46), events.Count * S(32) + S(10));
            var tag = new Rectangle(0, y, S(84), h);
            Theme.Fill(g, tag, S(18), Theme.Of(i + 1));
            Theme.Text(g, Week.Relative(day, DateTime.Today), bold, new Rectangle(0, y + S(3), S(84), S(22)), Theme.Ink);
            Theme.Text(g, $"{day:M/d}（{Week.Name(day)}）", small, new Rectangle(0, y + S(23), S(84), S(18)), Theme.Ink);
            Theme.Fill(g, new RectangleF(S(90), y, Width - S(102), h), S(18), Theme.Soft);
            var plus = new Rectangle(Width - S(48), y + S(6), S(34), S(34));
            if (Hot == "+" + i) Theme.Fill(g, plus, plus.Height, Theme.Of(i + 1));
            using (var pen = new Pen(Theme.Ink, 1.8f * K)) { int cx = plus.X + plus.Width / 2, cy = plus.Y + plus.Height / 2, u = S(6); g.DrawLine(pen, cx - u, cy, cx + u, cy); g.DrawLine(pen, cx, cy - u, cx, cy + u); }
            Area(plus, "+" + i);
            if (events.Count == 0) Theme.Text(g, "沒有活動", f, new Rectangle(S(106), y, S(200), h), Theme.Muted, left);
            for (int n = 0; n < events.Count; n++)
            {
                var e = events[n]; var r = new Rectangle(S(96), y + S(5) + n * S(32), Width - S(150), S(32));
                string id = $"{i}.{n}";
                if (Hot == id) Theme.Fill(g, RectangleF.Inflate(r, 0, -1), S(12), Color.White, Theme.Blue);
                Theme.Fill(g, new RectangleF(r.X + S(6), r.Y + S(8), S(4), S(16)), S(4), _color(e));
                Theme.Text(g, e.TimeText(day), small, new Rectangle(r.X + S(16), r.Y, S(92), r.Height), Theme.Muted, left);
                Theme.Text(g, (e.Title == "" ? "（無標題）" : e.Title) + (e.Location == "" ? "" : "　" + e.Location), f, new Rectangle(r.X + S(110), r.Y, r.Width - S(114), r.Height), Theme.Ink, left);
                Area(r, id);
            }
            y += h + S(6);
        }
        return y - y0;
    }
    protected override void Pick(string id)
    {
        if (id[0] == '+') { Add?.Invoke(_days[int.Parse(id[1..])].day); return; }
        var p = id.Split('.'); Edit?.Invoke(_days[int.Parse(p[0])].events[int.Parse(p[1])]);
    }
}

/// <summary>勾選要顯示的行事曆。</summary>
internal sealed class CalendarList : ScrollList
{
    List<CalendarInfo> _cals = []; HashSet<string> _off = [];
    public event Action<string>? Toggle;
    public void SetData(List<CalendarInfo> cals, IEnumerable<string> hidden) { _cals = cals; _off = [.. hidden]; Invalidate(); }
    protected override int Draw(Graphics g, int y)
    {
        using var f = new Font(Theme.Font, 10);
        for (int i = 0; i < _cals.Count; i++, y += S(32))
        {
            var c = _cals[i]; bool on = !_off.Contains(c.Id); var r = new Rectangle(0, y, Width - S(8), S(30));
            if (Hot == c.Id) Theme.Fill(g, r, S(12), Theme.Soft);
            var box = new RectangleF(S(6), y + S(6), S(18), S(18));
            Theme.Fill(g, box, S(8), on ? Theme.Parse(c.Color) : Color.White, on ? Theme.Shade(Theme.Parse(c.Color), .75) : Theme.Muted, 1.3f * K);
            if (on) { using var pen = new Pen(Theme.Parse(c.Color).GetBrightness() > .55f ? Theme.Ink : Color.White, 2 * K); g.DrawLines(pen, [new PointF(box.X + S(4), box.Y + S(9)), new PointF(box.X + S(8), box.Y + S(13)), new PointF(box.X + S(14), box.Y + S(5))]); }
            Theme.Text(g, c.Name + (c.CanWrite ? "" : "（只能查看）"), f, new Rectangle(S(32), y, r.Width - S(34), r.Height), Theme.Ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            Area(r, c.Id);
        }
        return _cals.Count * S(32);
    }
    protected override void Pick(string id) => Toggle?.Invoke(id);
}

/// <summary>圓角外框的文字欄位。</summary>
internal sealed class TextFrame : Control
{
    readonly TextBox _box;
    public TextFrame(TextBox box)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        _box = box; Controls.Add(box); TabStop = false; Click += (_, _) => box.Focus();
        box.GotFocus += (_, _) => Invalidate(); box.LostFocus += (_, _) => Invalidate();
    }
    protected override bool ScaleChildren => false;
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Place(); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Place(); }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Place(); }
    void Place()
    {
        int m = 12 * DeviceDpi / 96;
        if (_box.Multiline) _box.SetBounds(m, m * 2 / 3, Width - m - m / 2, Height - m * 4 / 3);
        else _box.SetBounds(m, (Height - _box.PreferredHeight) / 2, Width - 2 * m, _box.PreferredHeight);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.Card); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.Fill(e.Graphics, new RectangleF(1, 1, Width - 3, Height - 3), Math.Min(Height, 36 * DeviceDpi / 96f), Theme.Soft, _box.Focused ? Theme.BlueDeep : Theme.Line);
    }
}
