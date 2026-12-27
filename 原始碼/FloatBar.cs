using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace DeskNotes;

/// <summary>浮動小工具：只有常用按鈕的迷你主畫面。可以拖到任何位置，靠近螢幕邊緣會貼齊，並能收成小標籤。</summary>
internal sealed class FloatBar : Form
{
    static readonly (string id, string text, int color, string tip)[] Buttons =
    [
        ("add", "新增", 3, "新增活動"), ("main", "主畫面", 4, "開啟或關閉主畫面"), ("memo", "便條", 8, "新增本機便條：待辦事項或一般文字"), ("notes", "隱藏", 2, "顯示或隱藏所有便利貼"), ("fold", "收合", 5, "全部便利貼收合或展開"),
        ("pick", "選擇", 6, "選擇要顯示哪些便利貼"), ("sync", "同步", 1, "立即同步"), ("dock", "靠邊", 7, "收成螢幕邊緣的小標籤"),
    ];
    const int Grip = 20, Wide = 54, Tall = 60, Thick = 66, TabLong = 84;
    public const int TabThick = 24;

    readonly BarState _at;
    readonly ToolTip _tip = new();
    string _hot = ""; Point _grab; bool _drag, _moved;
    bool _on, _any, _shown, _folded, _syncing, _alert;

    /// <summary>按下按鈕；後兩個值用來把選單放在小工具旁邊。</summary>
    public event Action<string, Point, ToolStripDropDownDirection>? Pressed;
    public event Action<Point>? MenuAsked; public event Action? Moved;

    public FloatBar(BarState at)
    {
        _at = at;
        // 開啟程式時一律靠邊，上次停在畫面中間就貼到最近的一邊
        if (at is { Side: Side.None, X: { } x, Y: { } y })
        {
            var a = Screen.FromPoint(new(x, y)).WorkingArea;
            at.Side = new[] { (Side.Left, x - a.X), (Side.Top, y - a.Y), (Side.Right, a.Right - x), (Side.Bottom, a.Bottom - y) }.MinBy(d => d.Item2).Item1;
        }
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None; TopMost = true; Text = "剛好桌面貼小工具";
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x80; p.ClassStyle |= 0x20000; return p; } }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int value, int size);

    [DllImport("user32.dll")] static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);

    float K => DeviceDpi / 96f;
    int S(float v) => (int)Math.Round(v * K);
    bool Upright => _at.Side is Side.Left or Side.Right || (_at.Side == Side.None && _at.Vertical);
    bool Tab => _at.Folded && _at.Side != Side.None;

    protected override void OnShown(EventArgs e) { base.OnShown(e); Arrange(); }
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Arrange(); }
    protected override void OnDpiChanged(DpiChangedEventArgs e) { base.OnDpiChanged(e); BeginInvoke(Arrange); }
    protected override void WndProc(ref Message m) { base.WndProc(ref m); if (m.Msg is 0x007E or 0x001A && IsHandleCreated) BeginInvoke(Arrange); }     // 解析度、螢幕或工作列改變

    /// <summary>依貼齊的邊決定直排或橫排、大小和位置。</summary>
    void Arrange()
    {
        if (_drag || IsDisposed) return;
        var home = Screen.PrimaryScreen!.WorkingArea;
        var c = new Point(_at.X ?? home.X + home.Width / 2, _at.Y ?? home.Y + home.Height / 2);
        var a = Screen.FromPoint(c).WorkingArea;
        int length = S(Tab ? TabLong : Grip + (Upright ? Tall : Wide) * Buttons.Length + 8), thick = S(Tab ? TabThick : Thick);
        var size = Upright ? new Size(thick, length) : new Size(length, thick);
        int x = _at.Side switch { Side.Left => a.X, Side.Right => a.Right - size.Width, _ => c.X - size.Width / 2 };
        int y = _at.Side switch { Side.Top => a.Y, Side.Bottom => a.Bottom - size.Height, _ => c.Y - size.Height / 2 };
        Bounds = new(Math.Clamp(x, a.X, Math.Max(a.X, a.Right - size.Width)), Math.Clamp(y, a.Y, Math.Max(a.Y, a.Bottom - size.Height)), size.Width, size.Height);
        bool round = false;
        try { int v = 2; round = Environment.OSVersion.Version.Build >= 22000 && DwmSetWindowAttribute(Handle, 33, ref v, 4) == 0; } catch { }
        if (!round) { using var p = Theme.Round(new RectangleF(0, 0, Width, Height), S(Tab ? 16 : 26)); var old = Region; Region = new Region(p); old?.Dispose(); }
        // 回到最上面（不搶走輸入焦點），才不會被便利貼蓋住
        if (Visible) SetWindowPos(Handle, -1, 0, 0, 0, 0, 0x0013);
        Invalidate();
    }

    /// <summary>放開滑鼠時，靠近哪一邊就貼齊哪一邊；標籤一定會貼在最近的一邊。</summary>
    void Snap(bool always)
    {
        // 以滑鼠所在的螢幕為準，拖過頭時不會跑到隔壁螢幕
        var a = Screen.FromPoint(Cursor.Position).WorkingArea;
        var c = new Point(Math.Clamp(Left + Width / 2, a.X, a.Right - 1), Math.Clamp(Top + Height / 2, a.Y, a.Bottom - 1));
        var (side, gap) = new[] { (Side.Left, Left - a.X), (Side.Top, Top - a.Y), (Side.Right, a.Right - Right), (Side.Bottom, a.Bottom - Bottom) }.MinBy(d => d.Item2);
        bool upright = Upright;
        _at.Side = always || gap < S(36) ? side : Side.None; _at.Vertical = upright;
        _at.X = c.X; _at.Y = c.Y;
    }

    void Fold(bool on)
    {
        if (on && _at.Side == Side.None) Snap(true);
        _at.Folded = on; _hot = ""; _tip.Hide(this); Arrange(); Moved?.Invoke();
    }

    public void SetState(bool on, bool any, bool shown, bool folded, bool syncing, bool alert)
    {
        if ((on, any, shown, folded, syncing, alert) == (_on, _any, _shown, _folded, _syncing, _alert)) return;
        (_on, _any, _shown, _folded, _syncing, _alert) = (on, any, shown, folded, syncing, alert); Invalidate();
    }

    Rectangle CellOf(int i) => Upright ? new(0, S(Grip + Tall * i), Width, S(Tall)) : new(S(Grip + Wide * i), 0, S(Wide), Height);
    // 還沒連結時，「新增」會引導使用者連結
    bool Usable(string id) => (id switch { "sync" => _on, "notes" or "fold" or "pick" => _any, _ => true }) && !(id == "sync" && _syncing) && !(id == "fold" && !_shown);
    string Hit(Point p)
    {
        if (Tab) return ClientRectangle.Contains(p) ? "tab" : "";
        for (int i = 0; i < Buttons.Length; i++) if (CellOf(i).Contains(p)) return Buttons[i].id;
        return "";
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        if (Tab) { PaintTab(g); return; }
        g.Clear(Theme.Back);
        using (var dot = new SolidBrush(Theme.Shade(Theme.Blue, .85)))
            for (int r = 0; r < 3; r++) for (int c = 0; c < 2; c++)
                if (Upright) g.FillEllipse(dot, Width / 2 + S(r * 7 - 8), S(8 + c * 6), S(3), S(3)); else g.FillEllipse(dot, S(8 + c * 6), S(24 + r * 7), S(3), S(3));
        using var f = new Font(Theme.Font, 11.5f * K, FontStyle.Regular, GraphicsUnit.Pixel);
        for (int i = 0; i < Buttons.Length; i++)
        {
            var (id, text, color, _) = Buttons[i]; var r = CellOf(i); bool ok = Usable(id);
            var circle = new RectangleF(r.X + (r.Width - S(34)) / 2f, r.Y + S(6), S(34), S(34));
            var fill = !ok ? Color.FromArgb(226, 234, 240) : Theme.Of(color);
            Theme.Fill(g, circle, S(34), _hot == id && ok ? Theme.Shade(fill, .92) : fill, Color.White, 2 * K);
            Glyph(g, id, circle.X + circle.Width / 2, circle.Y + circle.Height / 2, ok ? Theme.Ink : Color.FromArgb(120, 138, 152));
            if (id == "sync" && _alert) { using var b = new SolidBrush(Theme.PinkDeep); g.FillEllipse(b, circle.Right - S(9), circle.Y, S(9), S(9)); }
            string t = id switch { "notes" => _shown ? "隱藏" : "顯示", "fold" => _folded ? "展開" : "收合", "sync" => _syncing ? "同步中" : text, _ => text };
            Theme.Text(g, t, f, new Rectangle(r.X, r.Y + S(41), r.Width, S(19)), ok ? Theme.Ink : Color.FromArgb(120, 138, 152));
        }
    }

    void PaintTab(Graphics g)
    {
        g.Clear(_hot == "tab" ? Theme.Shade(Theme.Pink, .95) : Theme.Pink);
        using var f = new Font(Theme.Font, 13 * K, FontStyle.Bold, GraphicsUnit.Pixel);
        const string name = "便利貼";
        if (Upright) for (int i = 0; i < name.Length; i++) Theme.Text(g, name[i].ToString(), f, new Rectangle(0, Height / 2 + S(i * 18 - 27), Width, S(18)), Theme.Ink);
        else Theme.Text(g, name, f, ClientRectangle, Theme.Ink);
        if (_alert) { using var b = new SolidBrush(Theme.PinkDeep); g.FillEllipse(b, Upright ? (Width - S(7)) / 2f : S(7), Upright ? S(6) : (Height - S(7)) / 2f, S(7), S(7)); }
    }

    void Glyph(Graphics g, string id, float x, float y, Color c)
    {
        float u = K; using var pen = new Pen(c, 2 * u) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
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
            case "main": Theme.Fill(g, new RectangleF(x - 8 * u, y - 7 * u, 16 * u, 14 * u), 6 * u, Color.FromArgb(120, Color.White), c, 2 * u); g.DrawLine(pen, P(-8, -2.5f), P(8, -2.5f)); break;
        }
    }

    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { _drag = true; _moved = false; _grab = e.Location; _tip.Hide(this); } }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_drag)
        {
            int dx = e.X - _grab.X, dy = e.Y - _grab.Y;
            if (_moved || Math.Abs(dx) + Math.Abs(dy) >= 5) { _moved = true; Location = new(Left + dx, Top + dy); }
            return;
        }
        string h = Hit(e.Location); if (h == _hot) return;
        _hot = h; Cursor = h == "" ? Cursors.SizeAll : h == "tab" || Usable(h) ? Cursors.Hand : Cursors.Default; Invalidate();
        _tip.SetToolTip(this, h switch { "" => "按住可以拖曳，靠近螢幕邊緣會自動貼齊", "tab" => "按一下展開，按住可以拖到其他邊", _ => Buttons.First(b => b.id == h).tip });
    }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_hot != "") { _hot = ""; Invalidate(); } }
    protected override void OnMouseCaptureChanged(EventArgs e) { base.OnMouseCaptureChanged(e); if (!Capture && _drag) { _drag = false; if (_moved) Drop(); } }
    void Drop() { _moved = false; Snap(Tab); Arrange(); Moved?.Invoke(); }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        bool click = _drag && !_moved, moved = _drag && _moved; _drag = false; base.OnMouseUp(e);
        if (moved) { Drop(); return; }
        if (e.Button == MouseButtons.Right) { MenuAsked?.Invoke(PointToScreen(e.Location)); return; }
        if (!click || Hit(e.Location) is not { Length: > 0 } id) return;
        if (id == "tab") { Fold(false); return; }
        if (id == "dock") { Fold(true); return; }
        if (!Usable(id)) return;
        var r = RectangleToScreen(CellOf(Array.FindIndex(Buttons, b => b.id == id)));
        // 選單往螢幕內側展開，不蓋住小工具
        var a = Screen.FromControl(this).WorkingArea;
        if (Upright) { bool left = r.X - a.X > a.Right - r.Right; Pressed?.Invoke(id, new(left ? r.X : r.Right, r.Y), left ? ToolStripDropDownDirection.BelowLeft : ToolStripDropDownDirection.BelowRight); }
        else { bool up = r.Y - a.Y > a.Bottom - r.Bottom; Pressed?.Invoke(id, new(r.X, up ? r.Y : r.Bottom), up ? ToolStripDropDownDirection.AboveRight : ToolStripDropDownDirection.BelowRight); }
    }
    protected override void OnFormClosing(FormClosingEventArgs e) { if (e.CloseReason == CloseReason.UserClosing) e.Cancel = true; base.OnFormClosing(e); }
    protected override void Dispose(bool disposing) { if (disposing) _tip.Dispose(); base.Dispose(disposing); }
}
