using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace DeskNotes;

/// <summary>沒有標題列、背景透明的小視窗。便利貼和小工具都用它。</summary>
internal abstract class BareWindow : Window
{
    protected readonly Surface _face = new();
    /// <summary>視窗大小。真正的視窗大小要等系統處理，計算位置時用這兩個值。</summary>
    protected int W { get; private set; } = 240;
    protected int H { get; private set; } = 160;
    bool _drag; protected bool _moved; Point _from, _start;
    [Flags] enum SizeEdge { None = 0, Left = 1, Right = 2, Top = 4, Bottom = 8 }
    SizeEdge _edge;
    int _startW, _startH;
    protected virtual bool AllowSize => false;
    protected virtual void SizeFromDrag(int w, int h) { }
    protected virtual void SizeFinished() { }
    SizeEdge EdgeAt(Point p)
    {
        if (!AllowSize) return SizeEdge.None;
        const int margin = 8;
        SizeEdge edge = p.X < margin ? SizeEdge.Left : p.X >= W - margin ? SizeEdge.Right : SizeEdge.None;
        return edge | (p.Y < margin ? SizeEdge.Top : p.Y >= H - margin ? SizeEdge.Bottom : SizeEdge.None);
    }
    protected override Type StyleKeyOverride => typeof(Window);

    protected BareWindow()
    {
        SystemDecorations = SystemDecorations.None; ShowInTaskbar = false; ShowActivated = false; CanResize = false;
        WindowStartupLocation = WindowStartupLocation.Manual; Background = Brushes.Transparent; TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        FontFamily = Look.Family; Content = _face;
        _face.Paint = OnPaint;
        _face.PointerPressed += (_, e) =>
        {
            if (e.Source != _face) return;
            var p = Surface.At(e, _face); var k = e.GetCurrentPoint(_face).Properties;
            // Mac 上 Control + 按一下等於按右鍵
            bool right = k.IsRightButtonPressed || (k.IsLeftButtonPressed && e.KeyModifiers.HasFlag(KeyModifiers.Control) && OperatingSystem.IsMacOS());
            if (right) { e.Handled = true; MouseRight(p); return; }
            if (!k.IsLeftButtonPressed) return;
            _edge = EdgeAt(p);
            if (_edge != SizeEdge.None)
            {
                _from = Global(e); _start = Spot; _startW = W; _startH = H;
                e.Pointer.Capture(_face); e.Handled = true; return;
            }
            MouseDown(p); _drag = true; _moved = false; _from = Global(e); _start = Spot; e.Pointer.Capture(_face);
        };
        _face.PointerMoved += (_, e) =>
        {
            if (_edge != SizeEdge.None)
            {
                var now = Global(e); int dx = now.X - _from.X, dy = now.Y - _from.Y;
                int w = _startW + (_edge.HasFlag(SizeEdge.Left) ? -dx : _edge.HasFlag(SizeEdge.Right) ? dx : 0);
                int h = _startH + (_edge.HasFlag(SizeEdge.Top) ? -dy : _edge.HasFlag(SizeEdge.Bottom) ? dy : 0);
                SizeFromDrag(w, h);
                Spot = new(_edge.HasFlag(SizeEdge.Left) ? _start.X + _startW - W : _start.X,
                    _edge.HasFlag(SizeEdge.Top) ? _start.Y + _startH - H : _start.Y);
                return;
            }
            if (_drag)
            {
                var now = Global(e); int dx = now.X - _from.X, dy = now.Y - _from.Y;
                if (!_moved && Math.Abs(dx) + Math.Abs(dy) < 5) return;
                _moved = true; Spot = new(_start.X + dx, _start.Y + dy); return;
            }
            if (e.Source == _face) MouseMove(Surface.At(e, _face)); else MouseMove(new(-1, -1));
        };
        _face.PointerReleased += (_, e) =>
        {
            if (_edge != SizeEdge.None) { _edge = SizeEdge.None; e.Pointer.Capture(null); SizeFinished(); return; }
            if (!_drag) return;
            _drag = false; bool moved = _moved; _moved = false; e.Pointer.Capture(null);
            if (moved) Dropped(); else MouseClick(Surface.At(e, _face));
        };
        _face.PointerCaptureLost += (_, _) => { if (_edge != SizeEdge.None) { _edge = SizeEdge.None; SizeFinished(); } if (!_drag) return; _drag = false; if (_moved) { _moved = false; Dropped(); } };
        _face.PointerExited += (_, _) => { if (!_drag) MouseMove(new(-1, -1)); };
        _face.PointerWheelChanged += (_, e) => { MouseWheel(e.Delta.Y); e.Handled = true; };
        PositionChanged += (_, e) => _spot = new(e.Point.X, e.Point.Y);
        Closing += (_, e) => { if (e.CloseReason == WindowCloseReason.WindowClosing && !_dispose) { e.Cancel = true; UserClose(); } };
    }

    bool _dispose;
    public void Discard() { _dispose = true; Close(); }
    protected virtual void UserClose() { }

    protected bool Dragging => _drag;
    protected abstract void OnPaint(Graphics g);
    protected abstract void MouseMove(Point p);
    protected virtual void MouseDown(Point p) { }
    protected abstract void MouseClick(Point p);
    protected abstract void MouseRight(Point p);
    protected virtual void MouseWheel(double delta) { }
    protected abstract void Dropped();
    protected void Repaint() => _face.Repaint();

    Point Global(PointerEventArgs e)
    {
        if (Mac.Mouse(Screens.Primary?.Bounds.Height ?? 0) is { } m) return m;
        var p = _face.PointToScreen(e.GetPosition(_face)); return new(p.X, p.Y);
    }

    Point _spot;
    /// <summary>左上角的位置。系統可能稍後才真正移動視窗，所以自己記住。</summary>
    public Point Spot { get => _spot; set { _spot = value; if (Position.X != value.X || Position.Y != value.Y) Position = new(value.X, value.Y); } }
    public Rectangle Box => new(Spot, new Size(W, H));
    protected void Resize(int w, int h) { W = w; H = h; Width = w; Height = h; _face.Resize(w, h); }

    static Rectangle Rect(PixelRect r) => new(r.X, r.Y, r.Width, r.Height);
    /// <summary>這個範圍所在螢幕的可用區域（扣掉選單列和 Dock）。</summary>
    public static Rectangle AreaOf(Window w, Rectangle r)
    {
        var all = w.Screens.All; if (all.Count == 0) return new(0, 0, 1440, 900);
        var best = all.OrderByDescending(s => { var i = Rectangle.Intersect(Rect(s.Bounds), r); return (long)i.Width * i.Height; }).ThenBy(s => { var b = Rect(s.Bounds); long dx = b.X + b.Width / 2 - r.X, dy = b.Y + b.Height / 2 - r.Y; return dx * dx + dy * dy; }).First();
        return Rect(best.WorkingArea);
    }
    public static Rectangle PrimaryArea(Window w) => Rect((w.Screens.Primary ?? w.Screens.All.FirstOrDefault())?.WorkingArea ?? new PixelRect(0, 0, 1440, 900));

    static readonly Dictionary<StandardCursorType, Cursor> Cursors = [];
    protected void Point_(StandardCursorType t) { if (!Cursors.TryGetValue(t, out var c)) Cursors[t] = c = new Cursor(t); _face.Cursor = c; }
    protected void Tip(string s) { ToolTip.SetIsOpen(_face, false); ToolTip.SetTip(_face, s == "" ? null : s); }
    protected static void Later(Action a) => Dispatcher.UIThread.Post(a);
}

/// <summary>桌面上一張便利貼的共同部分：標題列按鈕、拖曳、大小和捲動。全部自行繪製，才能任意縮放。</summary>
internal abstract class DeskNote : BareWindow
{
    protected readonly NoteState _state;
    protected NoteContent _content;
    protected int _scroll, _full, _view;
    protected string _hot = ""; string _pressed = "";
    protected readonly List<(Rectangle r, string id)> _hits = [];

    public event Action? StateChanged, HideNote, OpenMain;

    public string Key => _content.Key;
    public NoteState State => _state;
    /// <summary>目前應該出現在桌面上。</summary>
    public bool Wanted { get; set; }

    protected DeskNote(NoteContent content, NoteState state)
    {
        _content = content; _state = state;
        Title = content.Title; Topmost = state.Pin;
    }

    // ── 每一種便利貼自己的部分 ─────────────────────

    protected virtual int WidthUnits => 280;
    protected override bool AllowSize => _content.Key == "week" && !_state.Folded;
    protected override void SizeFromDrag(int w, int h)
    {
        _state.CustomWidth = Math.Clamp((int)Math.Round(w / K), 220, 2000);
        _state.CustomViewHeight = Math.Clamp((int)Math.Round((h - HeaderH) / K), MinView, 2000);
        Relayout();
    }
    protected override void SizeFinished() { KeepVisible(); SavePosition(); }
    protected virtual int MaxView => 280;
    protected virtual int MinView => 84;
    protected virtual Color Paper => Mix(Fill, Color.White, .3f);
    protected virtual Color HeaderColor => Fill;
    /// <summary>標題列按鈕，由右到左。</summary>
    protected abstract string[] HeaderButtons { get; }
    protected abstract string HeaderText { get; }
    protected virtual int HeaderLeft => S(12);
    /// <summary>畫出（或只量測）內容，回傳總高度。</summary>
    protected abstract int Body(Graphics g, bool draw);
    protected virtual void Decorate(Graphics g, Rectangle title) { }
    protected abstract string TipOf(string id);
    protected abstract void Pressed(string id);
    /// <summary>右鍵選單最上面的項目。</summary>
    protected abstract void MenuHead(Action<string, Action> item, Action line, string id);

    protected float K => _state.Zoom / 100f;
    protected int S(float v) => (int)Math.Round(v * K);
    /// <summary>50% 時字不能真的縮一半，否則看不清楚，所以設定下限。</summary>
    protected Font F(float px, TextStyle st = TextStyle.Regular) => new(Math.Max(px * K, 10.5f), st, GraphicsUnit.Pixel);
    protected Color Fill => Look.Of(_state.Color > 0 ? _state.Color : _content.Color);
    protected static Color Mix(Color a, Color b, float t) => Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    protected int HeaderH => Math.Max(S(38), 24);

    public void SetContent(NoteContent c) { _content = c; Title = c.Title; Relayout(); }

    /// <summary>紙張的外形，超出的部分是透明的。</summary>
    protected virtual Geometry Outline() => new RectangleGeometry(new Rect(0, 0, W, H), 11 * K, 11 * K);

    public virtual void Relayout()
    {
        _full = Body(Graphics.Measure, false);
        _view = _content.Key == "week" && _state.CustomViewHeight is int h
            ? S(Math.Clamp(h, MinView, 2000)) : Math.Clamp(_full, S(MinView), S(MaxView));
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _full - _view));
        Resize(S(WidthUnits), HeaderH + (_state.Folded ? 0 : _view));
        Repaint();
    }

    protected override void OnPaint(Graphics g)
    {
        using var _ = g.Context.PushGeometryClip(Outline());
        g.FillRectangle(Paper, new(0, 0, W, H));
        _hits.Clear();
        if (!_state.Folded)
        {
            Body(g, true);
            if (_full > _view)
            {
                float t = _view * (float)_view / _full;
                Look.Fill(g, new RectangleF(W - S(7), HeaderH + (_view - t) * _scroll / (_full - _view), S(4), t), S(4), Look.Shade(Fill, .75));
            }
        }
        g.FillRectangle(HeaderColor, new(0, 0, W, HeaderH));
        int bw = Math.Max(S(25), 20), x = W - S(6);
        foreach (var id in HeaderButtons)
        {
            int cw = id == "zoom" ? S(40) : bw;
            x -= cw; var r = new Rectangle(x, (HeaderH - bw) / 2, cw, bw);
            DrawButton(g, id, r); _hits.Add((r, id));
        }
        var title = new Rectangle(HeaderLeft, 0, Math.Max(0, x - HeaderLeft), HeaderH);
        Decorate(g, title);
        Look.Text(g, HeaderText, F(15, TextStyle.Bold), title, Look.Ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    void DrawButton(Graphics g, string id, Rectangle r)
    {
        bool on = id == "pin" && _state.Pin;
        if (_hot == id || on) Look.Fill(g, RectangleF.Inflate(r, -1, -1), r.Height, on ? Look.Ink : Mix(Fill, Color.White, .7f));
        float u = r.Height / 24f, cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
        var pen = new Pen(on ? Color.White : Look.Ink, Math.Max(1.4f, 1.9f * u));
        switch (id)
        {
            case "hide": g.DrawLine(pen, cx - 4 * u, cy - 4 * u, cx + 4 * u, cy + 4 * u); g.DrawLine(pen, cx - 4 * u, cy + 4 * u, cx + 4 * u, cy - 4 * u); break;
            case "add": g.DrawLine(pen, cx - 5 * u, cy, cx + 5 * u, cy); g.DrawLine(pen, cx, cy - 5 * u, cx, cy + 5 * u); break;
            case "fold":
                float d = _state.Folded ? 1 : -1;
                g.DrawLines(pen, [new(cx - 5 * u, cy - 2.5f * u * d), new(cx, cy + 2.5f * u * d), new(cx + 5 * u, cy - 2.5f * u * d)]); break;
            case "zoom": Look.Text(g, _state.Zoom + "%", F(12, TextStyle.Bold), r, Look.Ink); break;
            case "del":
                g.DrawLine(pen, cx - 6 * u, cy - 4 * u, cx + 6 * u, cy - 4 * u); g.DrawLine(pen, cx - 2 * u, cy - 6.5f * u, cx + 2 * u, cy - 6.5f * u);
                g.DrawLines(pen, [new(cx - 4.5f * u, cy - 4 * u), new(cx - 3.5f * u, cy + 6.5f * u), new(cx + 3.5f * u, cy + 6.5f * u), new(cx + 4.5f * u, cy - 4 * u)]); break;
            case "pin":
                g.DrawLine(pen, cx - 3 * u, cy - 6 * u, cx + 3 * u, cy - 6 * u);
                g.DrawLines(pen, [new(cx - 2 * u, cy - 6 * u), new(cx - 2 * u, cy - u), new(cx - 5 * u, cy + 2 * u), new(cx + 5 * u, cy + 2 * u), new(cx + 2 * u, cy - u), new(cx + 2 * u, cy - 6 * u)]);
                g.DrawLine(pen, cx, cy + 2 * u, cx, cy + 7 * u); break;
        }
    }

    protected string Hit(Point p) => _hits.LastOrDefault(h => h.r.Contains(p)).id ?? "";
    protected override void MouseMove(Point p)
    {
        string h = Hit(p);
        if (h == _hot) return;
        _hot = h; Point_(h == "" ? StandardCursorType.SizeAll : StandardCursorType.Hand); Repaint();
        Tip(h switch { "pin" => _state.Pin ? "取消最上層顯示" : "固定在最上層", "fold" => _state.Folded ? "展開" : "收合", "zoom" => "切換大小：50%、100%、150%", "hide" => "不顯示這一張。要恢復時，在主畫面或小工具按「選擇」", "" => "", _ => TipOf(h) });
    }
    protected override void MouseDown(Point p) => _pressed = Hit(p);
    protected override void Dropped() { KeepVisible(); SavePosition(); }
    protected override void MouseClick(Point p)
    {
        switch (_pressed)
        {
            case "": break;
            case "hide": HideNote?.Invoke(); break;
            case "pin": SetPin(!_state.Pin); StateChanged?.Invoke(); break;
            case "fold": SetFolded(!_state.Folded); StateChanged?.Invoke(); break;
            case "zoom": SetZoom(_state.Zoom switch { 50 => 100, 100 => 150, _ => 50 }); StateChanged?.Invoke(); break;
            case var id: Pressed(id); break;
        }
    }
    double _wheel;
    protected override void MouseWheel(double delta)
    {
        if (_state.Folded || _full <= _view) return;
        _wheel -= delta * 40 * K; int step = (int)_wheel; _wheel -= step;       // 觸控板每次只動一點點，累積起來才捲動
        if (step == 0) return;
        _scroll = Math.Clamp(_scroll + step, 0, _full - _view); Scrolled(); Repaint();
    }
    protected virtual void Scrolled() { }

    public void SetPin(bool on) { _state.Pin = on; Topmost = on; Repaint(); }
    public virtual void SetFolded(bool on) { _state.Folded = on; Relayout(); KeepVisible(); }
    public virtual void SetZoom(int z) { _state.Zoom = z; Relayout(); KeepVisible(); }
    public void SavePosition() { _state.X = Spot.X; _state.Y = Spot.Y; _state.Placed = true; StateChanged?.Invoke(); }

    /// <summary>螢幕拔除或解析度改變時，把便利貼移回看得到的地方。</summary>
    public void KeepVisible()
    {
        var a = AreaOf(this, Box);
        Spot = new(Math.Clamp(Spot.X, a.X, Math.Max(a.X, a.Right - W)), Math.Clamp(Spot.Y, a.Y, Math.Max(a.Y, a.Bottom - H)));
    }

    protected override void MouseRight(Point p)
    {
        var m = new ContextMenu(); var items = m.Items;
        void Item(string t, Action a, bool? check = null) => items.Add(Make.Item(t, a, check));
        void Line() => items.Add(new Separator());
        MenuHead((t, a) => Item(t, a), Line, Hit(p));
        Line();
        if (_content.Key == "week") Item("重設整週視窗大小", () =>
        {
            _state.CustomWidth = null; _state.CustomViewHeight = null;
            Relayout(); KeepVisible(); SavePosition();
        });
        Item("固定在最上層", () => { SetPin(!_state.Pin); StateChanged?.Invoke(); }, _state.Pin);
        Item("收合", () => { SetFolded(!_state.Folded); StateChanged?.Invoke(); }, _state.Folded);
        foreach (int z in new[] { 50, 100, 150 }) Item($"大小 {z}%", () => { SetZoom(z); StateChanged?.Invoke(); }, _state.Zoom == z);
        var colors = new MenuItem { Header = "顏色" };
        string[] names = ["自動", "天空藍", "草莓粉", "薄荷綠", "檸檬黃", "薰衣草紫", "蜜桃橘", "湖水綠", "玫瑰紫", "抹茶綠"];
        for (int i = 0; i < names.Length; i++)
        {
            int c = i; var it = Make.Item(names[i], () => { _state.Color = c; Repaint(); StateChanged?.Invoke(); }, _state.Color == i);
            if (i > 0) it.Background = Look.Brush(Look.Of(i));
            colors.Items.Add(it);
        }
        items.Add(colors); Line();
        Item("不顯示這一張", () => HideNote?.Invoke());
        Item("開啟主畫面", () => OpenMain?.Invoke());
        m.Open(_face);
    }

    protected override void UserClose() => HideNote?.Invoke();
}
