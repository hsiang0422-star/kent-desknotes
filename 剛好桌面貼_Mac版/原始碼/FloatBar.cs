using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace DeskNotes;

/// <summary>浮動小工具：只有常用按鈕的迷你主畫面。可以拖到任何位置，靠近螢幕邊緣會貼齊，並能收成小標籤。</summary>
internal sealed class FloatBar : BareWindow
{
    static readonly (string id, string text, int color, string tip)[] Buttons =
    [
        ("add", "新增", 3, "新增活動"), ("main", "主畫面", 4, "開啟或關閉主畫面"), ("memo", "便條", 8, "新增本機便條：待辦事項或一般文字"), ("notes", "隱藏", 2, "顯示或隱藏所有便利貼"), ("fold", "收合", 5, "全部便利貼收合或展開"),
        ("pick", "選擇", 6, "選擇要顯示哪些便利貼"), ("sync", "同步", 1, "立即同步"), ("dock", "靠邊", 7, "收成螢幕邊緣的小標籤"),
    ];
    const int Grip = 20, Wide = 54, Tall = 60, Thick = 66, TabLong = 84;
    public const int TabThick = 24;

    readonly BarState _at;
    string _hot = "";
    bool _on, _any, _shown, _folded, _syncing, _alert;

    /// <summary>按下按鈕；後兩個值用來把選單放在小工具旁邊。</summary>
    public event Action<string, Rectangle, PlacementMode>? Pressed;
    public event Action? MenuAsked, Moved;
    public Control Face => _face;

    public FloatBar(BarState at)
    {
        _at = at; Topmost = true; Title = "剛好桌面貼小工具";
        // 開啟程式時一律靠邊，上次停在畫面中間就貼到最近的一邊
        if (at is { Side: Side.None, X: { } x, Y: { } y })
        {
            var a = AreaOf(this, new(x, y, 1, 1));
            at.Side = new[] { (Side.Left, x - a.X), (Side.Top, y - a.Y), (Side.Right, a.Right - x), (Side.Bottom, a.Bottom - y) }.MinBy(d => d.Item2).Item1;
        }
        Opened += (_, _) => Arrange(); Screens.Changed += (_, _) => Later(Arrange);
        Arrange();
    }

    const float K = 1;
    static int S(float v) => (int)Math.Round(v);
    bool Upright => _at.Side is Side.Left or Side.Right || (_at.Side == Side.None && _at.Vertical);
    bool Tab => _at.Folded && _at.Side != Side.None;

    /// <summary>依貼齊的邊決定直排或橫排、大小和位置。</summary>
    public void Arrange()
    {
        if (Dragging) return;
        var home = PrimaryArea(this);
        var c = new Point(_at.X ?? home.X + home.Width / 2, _at.Y ?? home.Y + home.Height / 2);
        var a = AreaOf(this, new(c.X, c.Y, 1, 1));
        int length = Tab ? TabLong : Grip + (Upright ? Tall : Wide) * Buttons.Length + 8, thick = Tab ? TabThick : Thick;
        int w = Upright ? thick : length, h = Upright ? length : thick;
        int x = _at.Side switch { Side.Left => a.X, Side.Right => a.Right - w, _ => c.X - w / 2 };
        int y = _at.Side switch { Side.Top => a.Y, Side.Bottom => a.Bottom - h, _ => c.Y - h / 2 };
        Resize(w, h);
        Spot = new(Math.Clamp(x, a.X, Math.Max(a.X, a.Right - w)), Math.Clamp(y, a.Y, Math.Max(a.Y, a.Bottom - h)));
        Repaint();
    }

    /// <summary>放開滑鼠時，靠近哪一邊就貼齊哪一邊；標籤一定會貼在最近的一邊。</summary>
    void Snap(bool always)
    {
        var a = AreaOf(this, Box); var b = Box;
        var c = new Point(Math.Clamp(b.X + W / 2, a.X, a.Right - 1), Math.Clamp(b.Y + H / 2, a.Y, a.Bottom - 1));
        var (side, gap) = new[] { (Side.Left, b.X - a.X), (Side.Top, b.Y - a.Y), (Side.Right, a.Right - b.Right), (Side.Bottom, a.Bottom - b.Bottom) }.MinBy(d => d.Item2);
        bool upright = Upright;
        _at.Side = always || gap < 36 ? side : Side.None; _at.Vertical = upright;
        _at.X = c.X; _at.Y = c.Y;
    }

    void Fold(bool on)
    {
        if (on && _at.Side == Side.None) Snap(true);
        _at.Folded = on; _hot = ""; Tip(""); Arrange(); Moved?.Invoke();
    }

    public void SetState(bool on, bool any, bool shown, bool folded, bool syncing, bool alert)
    {
        if ((on, any, shown, folded, syncing, alert) == (_on, _any, _shown, _folded, _syncing, _alert)) return;
        (_on, _any, _shown, _folded, _syncing, _alert) = (on, any, shown, folded, syncing, alert); Repaint();
    }

    Rectangle CellOf(int i) => Upright ? new(0, Grip + Tall * i, W, Tall) : new(Grip + Wide * i, 0, Wide, H);
    // 還沒連結時，「新增」會引導使用者連結
    bool Usable(string id) => (id switch { "sync" => _on, "notes" or "fold" or "pick" => _any, _ => true }) && !(id == "sync" && _syncing) && !(id == "fold" && !_shown);
    string Hit(Point p)
    {
        if (Tab) return new Rectangle(0, 0, W, H).Contains(p) ? "tab" : "";
        for (int i = 0; i < Buttons.Length; i++) if (CellOf(i).Contains(p)) return Buttons[i].id;
        return "";
    }

    protected override void OnPaint(Graphics g)
    {
        float round = Tab ? 8 : 13;
        using var _ = g.Context.PushGeometryClip(new RectangleGeometry(new Rect(0, 0, W, H), round, round));
        g.FillRectangle(!Tab ? Look.Back : _hot == "tab" ? Look.Shade(Look.Pink, .95) : Look.Pink, new(0, 0, W, H));
        if (Tab) { PaintTab(g); return; }
        var dot = Look.Shade(Look.Blue, .85);
        for (int r = 0; r < 3; r++) for (int c = 0; c < 2; c++)
            if (Upright) g.FillEllipse(dot, W / 2 + r * 7 - 8, 8 + c * 6, 3, 3); else g.FillEllipse(dot, 8 + c * 6, 24 + r * 7, 3, 3);
        var f = new Font(11.5f, TextStyle.Regular, GraphicsUnit.Pixel);
        for (int i = 0; i < Buttons.Length; i++)
        {
            var (id, text, color, _) = Buttons[i]; var r = CellOf(i); bool ok = Usable(id);
            var circle = new RectangleF(r.X + (r.Width - 34) / 2f, r.Y + 6, 34, 34);
            var fill = !ok ? Look.Off : Look.Of(color);
            Look.Fill(g, circle, 34, _hot == id && ok ? Look.Shade(fill, .92) : fill, Color.White, 2);
            Glyph(g, id, circle.X + 17, circle.Y + 17, ok ? Look.Ink : Look.OffText);
            if (id == "sync" && _alert) g.FillEllipse(Look.PinkDeep, circle.Right - 9, circle.Y, 9, 9);
            string t = id switch { "notes" => _shown ? "隱藏" : "顯示", "fold" => _folded ? "展開" : "收合", "sync" => _syncing ? "同步中" : text, _ => text };
            Look.Text(g, t, f, new Rectangle(r.X, r.Y + 41, r.Width, 19), ok ? Look.Ink : Look.OffText);
        }
    }

    void PaintTab(Graphics g)
    {
        var f = new Font(13 * K, TextStyle.Bold, GraphicsUnit.Pixel);
        const string name = "便利貼";
        if (Upright) for (int i = 0; i < name.Length; i++) Look.Text(g, name[i].ToString(), f, new Rectangle(0, H / 2 + S(i * 18 - 27), W, S(18)), Look.Ink);
        else Look.Text(g, name, f, new(0, 0, W, H), Look.Ink);
        if (_alert) g.FillEllipse(Look.PinkDeep, Upright ? (W - S(7)) / 2f : S(7), Upright ? S(6) : (H - S(7)) / 2f, S(7), S(7));
    }

    void Glyph(Graphics g, string id, float x, float y, Color c)
    {
        float u = K; var pen = new Pen(c, 2 * u);
        PointF P(float a, float b) => new(x + a * u, y + b * u);
        switch (id)
        {
            case "add": g.DrawLine(pen, P(-7, 0), P(7, 0)); g.DrawLine(pen, P(0, -7), P(0, 7)); break;
            case "notes":
                g.DrawBezier(pen, P(-9, 0), P(-4, -7), P(4, -7), P(9, 0)); g.DrawBezier(pen, P(-9, 0), P(-4, 7), P(4, 7), P(9, 0)); g.DrawEllipse(pen, x - 2.5f * u, y - 2.5f * u, 5 * u, 5 * u);
                if (_shown) g.DrawLine(pen, P(-7, 7), P(7, -7)); break;
            case "fold":
                float d = _folded ? 1 : -1;
                foreach (float o in new[] { -4f, 3f }) g.DrawLines(pen, [P(-6, o - 2.5f * d), P(0, o + 2.5f * d), P(6, o - 2.5f * d)]); break;
            case "pick":
                foreach (float o in new[] { -5f, 0f, 5f }) { g.DrawLine(pen, P(-2, o), P(7, o)); g.DrawLine(pen, P(-7, o), P(-6.5f, o)); } break;
            case "sync":
                g.DrawArc(pen, x - 7 * u, y - 7 * u, 14 * u, 14 * u, 200, 130); g.DrawArc(pen, x - 7 * u, y - 7 * u, 14 * u, 14 * u, 20, 130);
                g.DrawLines(pen, [P(7, -8), P(6, -3), P(1.5f, -4)]); g.DrawLines(pen, [P(-7, 8), P(-6, 3), P(-1.5f, 4)]); break;
            case "memo":
                g.DrawLines(pen, [P(7, 2), P(7, -7), P(-7, -7), P(-7, 7), P(2, 7), P(7, 2), P(2, 2), P(2, 7)]); g.DrawLine(pen, P(-3, -3), P(3, -3)); g.DrawLine(pen, P(-3, 1), P(-1, 1)); break;
            case "dock":
                var (dx, dy) = _at.Side switch { Side.Left => (-1, 0), Side.Right => (1, 0), Side.Top => (0, -1), _ => (0, 1) };
                PointF Q(float along, float across) => P(dx * along + dy * across, dy * along + dx * across);
                g.DrawLine(pen, Q(7, -7), Q(7, 7)); g.DrawLine(pen, Q(-7, 0), Q(2, 0)); g.DrawLines(pen, [Q(-2, -4), Q(2, 0), Q(-2, 4)]); break;
            case "main": Look.Fill(g, new RectangleF(x - 8 * u, y - 7 * u, 16 * u, 14 * u), 6 * u, Color.FromArgb(120, Color.White), c, 2 * u); g.DrawLine(pen, P(-8, -2.5f), P(8, -2.5f)); break;
        }
    }

    protected override void MouseDown(Point p) => Tip("");
    protected override void MouseMove(Point p)
    {
        string h = Hit(p); if (h == _hot) return;
        _hot = h; Point_(h == "" ? StandardCursorType.SizeAll : h == "tab" || Usable(h) ? StandardCursorType.Hand : StandardCursorType.Arrow); Repaint();
        Tip(p.X < 0 ? "" : h switch { "" => "按住可以拖曳，靠近螢幕邊緣會自動貼齊", "tab" => "按一下展開，按住可以拖到其他邊", _ => Buttons.First(b => b.id == h).tip });
    }
    protected override void Dropped() { Snap(Tab); Arrange(); Moved?.Invoke(); }
    protected override void MouseRight(Point p) => MenuAsked?.Invoke();
    protected override void MouseClick(Point p)
    {
        if (Hit(p) is not { Length: > 0 } id) return;
        if (id == "tab") { Fold(false); return; }
        if (id == "dock") { Fold(true); return; }
        if (!Usable(id)) return;
        // 選單往螢幕內側展開，不蓋住小工具
        var r = CellOf(Array.FindIndex(Buttons, b => b.id == id)); var a = AreaOf(this, Box); var b = Box;
        Pressed?.Invoke(id, r, Upright ? (b.X - a.X > a.Right - b.Right ? PlacementMode.LeftEdgeAlignedTop : PlacementMode.RightEdgeAlignedTop) : b.Y - a.Y > a.Bottom - b.Bottom ? PlacementMode.TopEdgeAlignedLeft : PlacementMode.BottomEdgeAlignedLeft);
    }
}
