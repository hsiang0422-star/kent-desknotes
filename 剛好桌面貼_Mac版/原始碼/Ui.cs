using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Rendering;

namespace DeskNotes;

/// <summary>馬卡龍配色。</summary>
internal static class Look
{
    public static readonly Color
        Back = Hex(0xDDEFFA), Card = Hex(0xFFFFFF), Soft = Hex(0xEEF7FD), Line = Hex(0xC3E0F2),
        Ink = Hex(0x35506B), Muted = Hex(0x5F7A93), Blue = Hex(0x9FD3F2), BlueDeep = Hex(0x2F7FB0),
        Muted2 = Hex(0x4A657F), Off = Hex(0xE2EAF0), OffText = Hex(0x788A98),
        Pink = Hex(0xF9C6D4), PinkDeep = Hex(0xA83A5C), Mint = Hex(0xBDE8D3), MintDeep = Hex(0x24735A);
    /// <summary>每張便利貼依序使用的顏色。</summary>
    public static readonly Color[] Macarons = [Hex(0xA9D8F5), Hex(0xF9C6D4), Hex(0xBDE8D3), Hex(0xFBE5A6), Hex(0xD8CCF4), Hex(0xFFD2B8), Hex(0xB9E6EA), Hex(0xF3C9EA), Hex(0xD5E8A8)];
    public static readonly FontFamily Family = new("PingFang TC, Heiti TC, Noto Sans CJK TC, sans-serif");
    /// <summary>粗體用黑體，因為 Avalonia 在 macOS 上選不到蘋方的粗體。</summary>
    public static readonly FontFamily BoldFamily = new("Heiti TC, PingFang TC, Noto Sans CJK TC, sans-serif");

    static Color Hex(int v) => Color.FromArgb(unchecked((int)0xFF000000) | v);
    public static Color Of(int number) => Macarons[(number - 1) % Macarons.Length];
    /// <summary>Google 的 #rrggbb 顏色。</summary>
    public static Color Parse(string s) => s.Length == 7 && int.TryParse(s.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out int v) ? Hex(v) : BlueDeep;
    public static Color Shade(Color c, double f) => Color.FromArgb((int)(c.R * f), (int)(c.G * f), (int)(c.B * f));
    public static IBrush Brush(Color c) => Graphics.Brush(c);

    public static void Fill(Graphics g, RectangleF r, float d, Color fill, Color? line = null, float width = 1) => g.Fill(r, d, fill, line, width);
    public static void Text(Graphics g, string s, Font f, Rectangle r, Color c, TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter) => g.Text(s, f, r, c, flags);
}

/// <summary>自行繪製的畫面，也可以放子控制項。</summary>
internal sealed class Surface : Canvas, ICustomHitTest
{
    sealed class Skin(Surface owner) : Control { public override void Render(DrawingContext ctx) { using (ctx.PushClip(new Rect(Bounds.Size))) owner.Paint?.Invoke(new Graphics(ctx)); } }
    readonly Skin _skin;
    public Action<Graphics>? Paint;
    public Surface() { _skin = new Skin(this) { IsHitTestVisible = false }; Children.Add(_skin); }
    public void Resize(int w, int h) { Width = _skin.Width = w; Height = _skin.Height = h; }
    public void Repaint() => _skin.InvalidateVisual();
    public bool HitTest(Avalonia.Point p) => new Rect(Bounds.Size).Contains(p);
    public static Point At(PointerEventArgs e, Visual v) { var p = e.GetPosition(v); return new((int)Math.Floor(p.X), (int)Math.Floor(p.Y)); }
}

/// <summary>視窗共用的小工具。</summary>
internal static class Make
{
    public static double Pt(double pt) => pt * 96 / 72;
    public static T Put<T>(Canvas p, T c, double x, double y, double w, double h) where T : Control
    {
        Canvas.SetLeft(c, x); Canvas.SetTop(c, y); c.Width = w; c.Height = h; p.Children.Add(c);
        return c;
    }
    public static Label Label(string t, double pt, Color c, bool bold = false) => new() { Text = t, FontSize = Pt(pt), Color = c, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal };
    /// <summary>輸入框，外框和顏色由樣式決定。</summary>
    public static TextBox Box(string name, bool multi = false)
    {
        var b = new TextBox { AcceptsReturn = multi, TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap, VerticalContentAlignment = multi ? VerticalAlignment.Top : VerticalAlignment.Center };
        Avalonia.Automation.AutomationProperties.SetName(b, name);
        return b;
    }
    public static Window Window(string title, double w, double h)
    {
        var f = new Window { Title = title, Width = w, Height = h, CanResize = false, Background = Look.Brush(Look.Back), WindowStartupLocation = WindowStartupLocation.CenterScreen, FontFamily = Look.Family, Foreground = Look.Brush(Look.Ink) };
        return f;
    }
    public static MenuItem Item(string text, Action click, bool? check = null, bool stay = false)
    {
        // 底線在選單裡代表快速鍵，用文字控制項顯示才不會被吃掉
        var i = new MenuItem { Header = new TextBlock { Text = text }, StaysOpenOnClick = stay };
        if (check is { } on) { i.ToggleType = MenuItemToggleType.CheckBox; i.IsChecked = on; }
        i.Click += (_, e) => { if (e.Source == i) click(); };
        return i;
    }
}

/// <summary>文字，預設垂直置中。</summary>
internal sealed class Label : Border
{
    readonly TextBlock _t = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    public Label() { Child = _t; }
    public string Text { get => _t.Text ?? ""; set => _t.Text = value; }
    public double FontSize { set { _t.FontSize = value; _t.LineHeight = Math.Ceiling(value * 1.4); } }
    public FontWeight FontWeight { set { _t.FontWeight = value; if (value >= FontWeight.SemiBold) _t.FontFamily = Look.BoldFamily; } }
    public Color Color { set => _t.Foreground = Look.Brush(value); }
    public bool Top { set => _t.VerticalAlignment = value ? VerticalAlignment.Top : VerticalAlignment.Center; }
    public TextAlignment Align { set => _t.TextAlignment = value; }
    public bool OneLine { set { _t.TextWrapping = TextWrapping.NoWrap; _t.TextTrimming = TextTrimming.CharacterEllipsis; } }
}

internal sealed class Card : Border
{
    public Canvas Body { get; } = new();
    public Card() { Background = Look.Brush(Look.Card); CornerRadius = new(14); Child = Body; }
}

/// <summary>膠囊按鈕。</summary>
internal sealed class PillButton : Button
{
    Color _fill;
    protected override Type StyleKeyOverride => typeof(PillButton);
    public PillButton() { FillColor = Look.Blue; }
    public string Text { get => Content as string ?? ""; set => Content = value; }
    public Color FillColor
    {
        get => _fill;
        set { _fill = value; Resources["Fill"] = Look.Brush(value); Resources["Hot"] = Look.Brush(Look.Shade(value, .95)); Resources["Down"] = Look.Brush(Look.Shade(value, .88)); }
    }
}

/// <summary>看起來像超連結的按鈕。</summary>
internal sealed class LinkButton : Button
{
    protected override Type StyleKeyOverride => typeof(LinkButton);
    public LinkButton(string text, string url) { Content = text; Click += (_, _) => App.OpenWeb(url); }
}

/// <summary>一排選一個的膠囊按鈕。</summary>
internal sealed class Segmented : Control, ICustomHitTest
{
    readonly string[] _items; int _index; readonly Font _font = new(10);
    public event Action? Changed;
    public Segmented(string name, params string[] items)
    {
        _items = items; Focusable = true; Cursor = new Cursor(StandardCursorType.Hand);
        Avalonia.Automation.AutomationProperties.SetName(this, name);
        GotFocus += (_, _) => InvalidateVisual(); LostFocus += (_, _) => InvalidateVisual();
    }
    public bool HitTest(Avalonia.Point p) => new Rect(Bounds.Size).Contains(p);
    public int Index { get => _index; set { value = Math.Clamp(value, 0, _items.Length - 1); if (_index == value) return; _index = value; InvalidateVisual(); Changed?.Invoke(); } }
    protected override void OnPointerPressed(PointerPressedEventArgs e) { base.OnPointerPressed(e); Focus(); Index = (int)(e.GetPosition(this).X * _items.Length / Math.Max(1, Bounds.Width)); }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.Key == Key.Left) { Index--; e.Handled = true; } else if (e.Key == Key.Right) { Index++; e.Handled = true; } }
    public override void Render(DrawingContext ctx)
    {
        var g = new Graphics(ctx); int width = (int)Bounds.Width, h = (int)Bounds.Height; float w = width / (float)_items.Length;
        Look.Fill(g, new RectangleF(1, 1, width - 2, h - 2), h, Look.Soft, IsFocused ? Look.BlueDeep : Look.Line);
        for (int i = 0; i < _items.Length; i++)
        {
            if (i == _index) Look.Fill(g, new RectangleF(i * w + 4, 4, w - 8, h - 8), h, Look.Pink);
            Look.Text(g, _items[i], _font, new Rectangle((int)(i * w), 0, (int)w, h), Look.Ink);
        }
    }
}

/// <summary>開關。</summary>
internal sealed class Switch : ToggleButton
{
    readonly Font _font = new(10);
    protected override Type StyleKeyOverride => typeof(Switch);
    readonly string _text;
    public Switch(string text)
    {
        _text = text; Cursor = new Cursor(StandardCursorType.Hand); Avalonia.Automation.AutomationProperties.SetName(this, text);
        IsCheckedChanged += (_, _) => InvalidateVisual(); GotFocus += (_, _) => InvalidateVisual(); LostFocus += (_, _) => InvalidateVisual();
    }
    public bool On { get => IsChecked == true; set => IsChecked = value; }
    public override void Render(DrawingContext ctx)
    {
        var g = new Graphics(ctx); int height = (int)Bounds.Height; const float h = 22, w = 40; float y = (height - h) / 2;
        ctx.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        Look.Fill(g, new RectangleF(1, y, w, h), h, On ? Look.Mint : Look.Off, IsFocused ? Look.BlueDeep : On ? Look.MintDeep : Look.Muted);
        Look.Fill(g, new RectangleF(On ? w - h + 4 : 4, y + 3, h - 6, h - 6), h, Color.White, On ? Look.MintDeep : Look.Muted);
        Look.Text(g, _text, _font, new Rectangle((int)w + 9, 0, (int)Bounds.Width - (int)w - 9, height), IsEffectivelyEnabled ? Look.Ink : Look.OffText, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>圓形的步驟編號。</summary>
internal sealed class Badge : Border
{
    public Badge(int n) { Background = Look.Brush(Look.Of(n)); CornerRadius = new(17); Child = new TextBlock { Text = n.ToString(), FontSize = 14, FontFamily = Look.BoldFamily, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; }
}

/// <summary>自繪清單的共同部分：捲動、滑鼠停留、點選。</summary>
internal abstract class ScrollList : Control, ICustomHitTest
{
    double _offset; int _total; string _hot = "";
    readonly List<(Rectangle r, string id)> _hits = [];
    protected string Hot => _hot;
    protected ScrollList(string name) { Focusable = true; ClipToBounds = true; Avalonia.Automation.AutomationProperties.SetName(this, name); }
    protected int W => (int)Bounds.Width;
    int H => (int)Bounds.Height;
    /// <summary>從 y 開始畫出全部內容，回傳內容高度。</summary>
    protected abstract int Draw(Graphics g, int y);
    /// <summary>內容的總高度。</summary>
    protected abstract int Total { get; }
    protected abstract void Pick(string id);
    protected void Area(Rectangle r, string id) => _hits.Add((r, id));
    public bool HitTest(Avalonia.Point p) => new Rect(Bounds.Size).Contains(p);
    public override void Render(DrawingContext ctx)
    {
        var g = new Graphics(ctx); _hits.Clear(); _total = Total;
        int max = Math.Max(0, _total - H); _offset = Math.Min(_offset, max);
        Draw(g, -(int)_offset);
        if (max > 0) { float t = Math.Max(24, H * (float)H / _total); Look.Fill(g, new RectangleF(W - 5, (H - t) * (float)_offset / max, 4, t), 4, Look.Blue); }
    }
    void ScrollTo(double v) { _offset = Math.Clamp(v, 0, Math.Max(0, _total - H)); InvalidateVisual(); }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e) { base.OnPointerWheelChanged(e); ScrollTo(_offset - e.Delta.Y * 48); e.Handled = true; }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.Key is Key.Up or Key.Down) { ScrollTo(_offset + (e.Key == Key.Up ? -48 : 48)); e.Handled = true; } }
    string At(PointerEventArgs e) => _hits.LastOrDefault(x => x.r.Contains(Surface.At(e, this))).id ?? "";
    protected override void OnPointerMoved(PointerEventArgs e) { base.OnPointerMoved(e); string h = At(e); if (h != _hot) { _hot = h; Cursor = new Cursor(h == "" ? StandardCursorType.Arrow : StandardCursorType.Hand); InvalidateVisual(); } }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); if (_hot != "") { _hot = ""; InvalidateVisual(); } }
    string _down = "";
    protected override void OnPointerPressed(PointerPressedEventArgs e) { base.OnPointerPressed(e); Focus(); _down = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed ? At(e) : ""; }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); string id = At(e); if (id != "" && id == _down) Pick(id); _down = ""; }
}

/// <summary>主畫面的一週活動清單。</summary>
internal sealed class AgendaView() : ScrollList("最近一週的活動")
{
    List<(DateTime day, List<EventItem> events)> _days = []; Func<EventItem, Color> _color = _ => Look.Blue;
    static readonly Font Bold = new(10.5f, TextStyle.Bold), Small = new(9), F = new(10);
    public event Action<EventItem>? Edit; public event Action<DateTime>? Add;
    public void SetData(List<(DateTime, List<EventItem>)> days, Func<EventItem, Color> color) { _days = days; _color = color; InvalidateVisual(); }
    static int RowH(int count) => Math.Max(46, count * 32 + 10);
    protected override int Total => _days.Sum(d => RowH(d.events.Count) + 6);
    protected override int Draw(Graphics g, int y)
    {
        int y0 = y;
        const TextFormatFlags left = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        for (int i = 0; i < _days.Count; i++)
        {
            var (day, events) = _days[i];
            int h = RowH(events.Count);
            Look.Fill(g, new Rectangle(0, y, 84, h), 18, Look.Of(i + 1));
            Look.Text(g, Week.Relative(day, DateTime.Today), Bold, new Rectangle(0, y + 3, 84, 22), Look.Ink);
            Look.Text(g, $"{day:M/d}（{Week.Name(day)}）", Small, new Rectangle(0, y + 24, 84, 18), Look.Ink);
            Look.Fill(g, new RectangleF(90, y, W - 102, h), 18, Look.Soft);
            var plus = new Rectangle(W - 48, y + 6, 34, 34);
            if (Hot == "+" + i) Look.Fill(g, plus, plus.Height, Look.Of(i + 1));
            var pen = new Pen(Look.Ink, 1.8f); int cx = plus.X + 17, cy = plus.Y + 17; g.DrawLine(pen, cx - 6, cy, cx + 6, cy); g.DrawLine(pen, cx, cy - 6, cx, cy + 6);
            Area(plus, "+" + i);
            if (events.Count == 0) Look.Text(g, "沒有活動", F, new Rectangle(106, y, 200, h), Look.Muted, left);
            for (int n = 0; n < events.Count; n++)
            {
                var e = events[n]; var r = new Rectangle(96, y + 5 + n * 32, W - 150, 32);
                string id = $"{i}.{n}";
                if (Hot == id) Look.Fill(g, RectangleF.Inflate(r, 0, -1), 12, Color.White, Look.Blue);
                Look.Fill(g, new RectangleF(r.X + 6, r.Y + 8, 4, 16), 4, _color(e));
                Look.Text(g, e.TimeText(day), Small, new Rectangle(r.X + 16, r.Y, 92, r.Height), Look.Muted, left);
                Look.Text(g, (e.Title == "" ? "（無標題）" : e.Title) + (e.Location == "" ? "" : "　" + e.Location), F, new Rectangle(r.X + 110, r.Y, r.Width - 114, r.Height), Look.Ink, left);
                Area(r, id);
            }
            y += h + 6;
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
internal sealed class CalendarList() : ScrollList("要顯示的行事曆")
{
    List<CalendarInfo> _cals = []; HashSet<string> _off = [];
    static readonly Font F = new(10);
    public event Action<string>? Toggle;
    public void SetData(List<CalendarInfo> cals, IEnumerable<string> hidden) { _cals = cals; _off = [.. hidden]; InvalidateVisual(); }
    protected override int Total => _cals.Count * 32;
    protected override int Draw(Graphics g, int y)
    {
        for (int i = 0; i < _cals.Count; i++, y += 32)
        {
            var c = _cals[i]; bool on = !_off.Contains(c.Id); var r = new Rectangle(0, y, W - 8, 30);
            if (Hot == c.Id) Look.Fill(g, r, 12, Look.Soft);
            var box = new RectangleF(6, y + 6, 18, 18);
            Look.Fill(g, box, 8, on ? Look.Parse(c.Color) : Color.White, on ? Look.Shade(Look.Parse(c.Color), .75) : Look.Muted, 1.3f);
            if (on) g.DrawLines(new Pen(Look.Parse(c.Color).GetBrightness() > .55f ? Look.Ink : Color.White, 2), [new(box.X + 4, box.Y + 9), new(box.X + 8, box.Y + 13), new(box.X + 14, box.Y + 5)]);
            Look.Text(g, c.Name + (c.CanWrite ? "" : "（只能查看）"), F, new Rectangle(32, y, r.Width - 34, r.Height), Look.Ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            Area(r, c.Id);
        }
        return Total;
    }
    protected override void Pick(string id) => Toggle?.Invoke(id);
}

/// <summary>訊息與詢問視窗。</summary>
internal static class Dialog
{
    /// <summary>有主視窗時附著在它上面，否則自己出現在最上層。按確定回傳 true。</summary>
    public static async Task<bool> Ask(Window? owner, string text, string ok = "確定", string? cancel = null)
    {
        var f = new Window { Title = Program.Name, CanResize = false, SizeToContent = SizeToContent.WidthAndHeight, Background = Look.Brush(Look.Back), Topmost = true, ShowInTaskbar = false, FontFamily = Look.Family, Foreground = Look.Brush(Look.Ink) };
        bool result = false;
        var yes = new PillButton { Text = ok, MinWidth = 96, Height = 38, IsDefault = cancel == null };
        yes.Click += (_, _) => { result = true; f.Close(); };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Right };
        if (cancel != null) { var no = new PillButton { Text = cancel, MinWidth = 96, Height = 38, FillColor = Look.Soft, IsCancel = true, IsDefault = true }; no.Click += (_, _) => f.Close(); row.Children.Add(no); }
        row.Children.Add(yes);
        f.Content = new StackPanel { Margin = new(24, 20), Spacing = 18, Children = { new SelectableTextBlock { Text = text, MaxWidth = 420, MinWidth = 280, FontSize = 14, LineHeight = 21, TextWrapping = TextWrapping.Wrap }, row } };
        f.KeyDown += (_, e) => { if (e.Key == Key.Escape) f.Close(); };
        await Run(f, owner);
        return result;
    }

    /// <summary>顯示視窗並等到關閉。</summary>
    public static async Task Run(Window f, Window? owner)
    {
        if (owner is { IsVisible: true }) { f.WindowStartupLocation = WindowStartupLocation.CenterOwner; await f.ShowDialog(owner); return; }
        f.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var done = new TaskCompletionSource(); f.Closed += (_, _) => done.TrySetResult();
        Mac.Activate(); f.Show(); f.Activate();
        await done.Task;
    }
}
