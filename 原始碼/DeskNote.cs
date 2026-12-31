using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace DeskNotes;

/// <summary>桌面上一張便利貼的共同部分：視窗、標題列按鈕、拖曳、大小和捲動。全部自行繪製，才能任意縮放。</summary>
internal abstract class DeskNote : Form
{
    protected readonly NoteState _state;
    protected NoteContent _content;
    protected int _scroll, _full, _view;
    Point _grab; bool _drag, _moved;
    [Flags] enum Edge { None = 0, Left = 1, Right = 2, Top = 4, Bottom = 8 }
    Edge _sizing;
    Point _sizeStart;
    Rectangle _sizeBounds;
    protected string _hot = ""; string _pressed = "";
    protected readonly List<(Rectangle r, string id)> _hits = [];
    readonly ToolTip _tip = new();

    public event Action? StateChanged, HideNote, OpenMain;

    public string Key => _content.Key;
    public NoteState State => _state;
    /// <summary>目前應該出現在桌面上。</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] public bool Wanted { get; set; }

    protected DeskNote(NoteContent content, NoteState state)
    {
        _content = content; _state = state;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; AutoScaleMode = AutoScaleMode.None;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Text = content.Title; TopMost = state.Pin; Size = new(240, 160);
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x80; p.ClassStyle |= 0x20000; return p; } }     // 不出現在 Alt+Tab；加上陰影

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int value, int size);
    bool _dwmRound;
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try { int round = Rounded ? 2 : 1; _dwmRound = Environment.OSVersion.Version.Build >= 22000 && DwmSetWindowAttribute(Handle, 33, ref round, 4) == 0; } catch { }
        Relayout();
    }
    protected override void OnDpiChanged(DpiChangedEventArgs e) { base.OnDpiChanged(e); BeginInvoke(Relayout); }

    // ── 每一種便利貼自己的部分 ─────────────────────

    protected virtual int WidthUnits => 280;
    protected virtual bool CanResize => false;
    protected virtual int MaxView => 280;
    protected virtual int MinView => 84;
    protected virtual Color Paper => Mix(Fill, Color.White, .3f);
    protected virtual Color HeaderColor => Fill;
    protected virtual bool Rounded => true;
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
    protected abstract void MenuHead(Action<string, Action, bool> item, Action line, string id);

    float Zoom => _state.Zoom / 100f;
    protected float K => DeviceDpi / 96f * Zoom;
    protected int S(float v) => (int)Math.Round(v * K);
    /// <summary>50% 時字不能真的縮一半，否則看不清楚，所以設定下限。</summary>
    protected Font F(float px, FontStyle st = FontStyle.Regular) => new(Theme.Font, Math.Max(px * K, 10.5f * DeviceDpi / 96f), st, GraphicsUnit.Pixel);
    protected Color Fill => Theme.Of(_state.Color > 0 ? _state.Color : _content.Color);
    protected static Color Mix(Color a, Color b, float t) => Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    protected int HeaderH => Math.Max(S(38), (int)(24 * DeviceDpi / 96f));

    public void SetContent(NoteContent c) { _content = c; Text = c.Title; Relayout(); }

    protected virtual GraphicsPath Outline() => Theme.Round(new RectangleF(0, 0, Width, Height), 22 * K);

    public virtual void Relayout()
    {
        if (!IsHandleCreated) return;
        using (var g = CreateGraphics()) _full = Body(g, false);
        _view = CanResize && _state.CustomViewHeight is int height
            ? S(Math.Clamp(height, MinView, 2000))
            : Math.Clamp(_full, S(MinView), S(MaxView));
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _full - _view));
        Size = new(S(WidthUnits), HeaderH + (_state.Folded ? 0 : _view));
        if (_dwmRound && Rounded) Region = null; else { using var p = Outline(); var old = Region; Region = new Region(p); old?.Dispose(); }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(Paper);
        _hits.Clear();
        if (!_state.Folded)
        {
            Body(g, true);
            if (CanResize)
            {
                using var grip = new Pen(Theme.Shade(Fill, .75), Math.Max(1, DeviceDpi / 96f));
                for (int i = 1; i <= 3; i++)
                    g.DrawLine(grip, Width - S(5 + i * 4), Height - S(4), Width - S(4), Height - S(5 + i * 4));
            }
            if (_full > _view)
            {
                float t = _view * (float)_view / _full;
                Theme.Fill(g, new RectangleF(Width - S(7), HeaderH + (_view - t) * _scroll / (_full - _view), S(4), t), S(4), Theme.Shade(Fill, .75));
            }
        }
        using (var b = new SolidBrush(HeaderColor)) g.FillRectangle(b, 0, 0, Width, HeaderH);
        int bw = Math.Max(S(25), (int)(20 * DeviceDpi / 96f)), x = Width - S(6);
        foreach (var id in HeaderButtons)
        {
            int cw = id == "zoom" ? S(40) : bw;
            x -= cw; var r = new Rectangle(x, (HeaderH - bw) / 2, cw, bw);
            DrawButton(g, id, r); _hits.Add((r, id));
        }
        using var f = F(15, FontStyle.Bold);
        var title = new Rectangle(HeaderLeft, 0, Math.Max(0, x - HeaderLeft), HeaderH);
        Decorate(g, title);
        Theme.Text(g, HeaderText, f, title, Theme.Ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    void DrawButton(Graphics g, string id, Rectangle r)
    {
        bool on = id == "pin" && _state.Pin;
        var q = RectangleF.Inflate(r, -1, -1);
        if (_hot == id || on) Theme.Fill(g, q, r.Height, on ? Theme.Ink : Mix(Fill, Color.White, .7f));
        float u = r.Height / 24f, cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
        using var pen = new Pen(on ? Color.White : Theme.Ink, Math.Max(1.4f, 1.9f * u)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        switch (id)
        {
            case "hide": g.DrawLine(pen, cx - 4 * u, cy - 4 * u, cx + 4 * u, cy + 4 * u); g.DrawLine(pen, cx - 4 * u, cy + 4 * u, cx + 4 * u, cy - 4 * u); break;
            case "add": g.DrawLine(pen, cx - 5 * u, cy, cx + 5 * u, cy); g.DrawLine(pen, cx, cy - 5 * u, cx, cy + 5 * u); break;
            case "fold":
                float d = _state.Folded ? 1 : -1;
                g.DrawLines(pen, [new PointF(cx - 5 * u, cy - 2.5f * u * d), new PointF(cx, cy + 2.5f * u * d), new PointF(cx + 5 * u, cy - 2.5f * u * d)]); break;
            case "zoom": using (var f = F(12, FontStyle.Bold)) Theme.Text(g, _state.Zoom + "%", f, r, Theme.Ink); break;
            case "del":
                g.DrawLine(pen, cx - 6 * u, cy - 4 * u, cx + 6 * u, cy - 4 * u); g.DrawLine(pen, cx - 2 * u, cy - 6.5f * u, cx + 2 * u, cy - 6.5f * u);
                g.DrawLines(pen, [new PointF(cx - 4.5f * u, cy - 4 * u), new PointF(cx - 3.5f * u, cy + 6.5f * u), new PointF(cx + 3.5f * u, cy + 6.5f * u), new PointF(cx + 4.5f * u, cy - 4 * u)]); break;
            case "pin":
                g.DrawLine(pen, cx - 3 * u, cy - 6 * u, cx + 3 * u, cy - 6 * u);
                g.DrawLines(pen, [new PointF(cx - 2 * u, cy - 6 * u), new PointF(cx - 2 * u, cy - u), new PointF(cx - 5 * u, cy + 2 * u), new PointF(cx + 5 * u, cy + 2 * u), new PointF(cx + 2 * u, cy - u), new PointF(cx + 2 * u, cy - 6 * u)]);
                g.DrawLine(pen, cx, cy + 2 * u, cx, cy + 7 * u); break;
        }
    }

    protected string Hit(Point p) => _hits.LastOrDefault(h => h.r.Contains(p)).id ?? "";
    Edge EdgeAt(Point p)
    {
        if (!CanResize || _state.Folded) return Edge.None;
        int margin = Math.Max(6, 7 * DeviceDpi / 96);
        Edge edge = Edge.None;
        if (p.X < margin) edge |= Edge.Left;
        else if (p.X >= Width - margin) edge |= Edge.Right;
        if (p.Y < margin) edge |= Edge.Top;
        else if (p.Y >= Height - margin) edge |= Edge.Bottom;
        return edge;
    }
    static Cursor EdgeCursor(Edge edge) => edge switch
    {
        Edge.Left or Edge.Right => Cursors.SizeWE,
        Edge.Top or Edge.Bottom => Cursors.SizeNS,
        (Edge.Left | Edge.Top) or (Edge.Right | Edge.Bottom) => Cursors.SizeNWSE,
        (Edge.Right | Edge.Top) or (Edge.Left | Edge.Bottom) => Cursors.SizeNESW,
        _ => Cursors.SizeAll
    };
    void ResizeFromEdge()
    {
        var delta = new Size(Cursor.Position.X - _sizeStart.X, Cursor.Position.Y - _sizeStart.Y);
        var area = Screen.FromRectangle(_sizeBounds).WorkingArea;
        int minW = S(220), minH = HeaderH + S(MinView);
        int w = _sizeBounds.Width + (_sizing.HasFlag(Edge.Right) ? delta.Width : _sizing.HasFlag(Edge.Left) ? -delta.Width : 0);
        int h = _sizeBounds.Height + (_sizing.HasFlag(Edge.Bottom) ? delta.Height : _sizing.HasFlag(Edge.Top) ? -delta.Height : 0);
        w = Math.Clamp(w, minW, Math.Max(minW, Math.Min(S(2000), area.Width)));
        h = Math.Clamp(h, minH, Math.Max(minH, Math.Min(HeaderH + S(2000), area.Height)));
        _state.CustomWidth = (int)Math.Round(w / K);
        _state.CustomViewHeight = (int)Math.Round((h - HeaderH) / K);
        Relayout();
        Location = new(_sizing.HasFlag(Edge.Left) ? _sizeBounds.Right - Width : _sizeBounds.Left,
            _sizing.HasFlag(Edge.Top) ? _sizeBounds.Bottom - Height : _sizeBounds.Top);
    }
    void FinishResize()
    {
        _sizing = Edge.None;
        KeepVisible();
        SavePosition();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_sizing != Edge.None) { ResizeFromEdge(); return; }
        if (_drag)
        {
            var d = new Size(e.X - _grab.X, e.Y - _grab.Y);
            if (!_moved && Math.Abs(d.Width) + Math.Abs(d.Height) < 5) return;
            _moved = true; Location += d; return;
        }
        var edge = EdgeAt(e.Location);
        if (edge != Edge.None) { Cursor = EdgeCursor(edge); return; }
        string h = Hit(e.Location);
        if (h == _hot) return;
        _hot = h; Cursor = h == "" ? Cursors.SizeAll : Cursors.Hand; Invalidate();
        _tip.SetToolTip(this, h switch { "pin" => _state.Pin ? "取消最上層顯示" : "固定在最上層", "fold" => _state.Folded ? "展開" : "收合", "zoom" => "切換大小：50%、100%、150%", "hide" => "不顯示這一張。要恢復時，在主畫面或小工具按「選擇」", "" => "", _ => TipOf(h) });
    }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_hot != "") { _hot = ""; Invalidate(); } }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        var edge = EdgeAt(e.Location);
        if (edge != Edge.None) { _sizing = edge; _sizeStart = Cursor.Position; _sizeBounds = Bounds; Capture = true; return; }
        _drag = true; _moved = false; _grab = e.Location; _pressed = Hit(e.Location);
    }
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture) { _drag = false; if (_sizing != Edge.None) FinishResize(); }
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_sizing != Edge.None) { FinishResize(); Capture = false; base.OnMouseUp(e); return; }
        bool click = _drag && !_moved, moved = _drag && _moved;
        _drag = false;
        base.OnMouseUp(e);
        if (moved) { KeepVisible(); SavePosition(); return; }
        if (e.Button == MouseButtons.Right) { ShowMenu(e.Location); return; }
        if (!click) return;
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
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (_state.Folded || _full <= _view) return;
        _scroll = Math.Clamp(_scroll - e.Delta * S(40) / 120, 0, _full - _view); Scrolled(); Invalidate();
    }
    protected virtual void Scrolled() { }
    protected void Changed() => StateChanged?.Invoke();

    public void SetPin(bool on) { _state.Pin = on; TopMost = on; Invalidate(); }
    public virtual void SetFolded(bool on) { _state.Folded = on; Relayout(); KeepVisible(); }
    public virtual void SetZoom(int z) { _state.Zoom = z; Relayout(); KeepVisible(); }
    public void SavePosition() { _state.X = Left; _state.Y = Top; _state.Placed = true; StateChanged?.Invoke(); }

    /// <summary>螢幕拔除或解析度改變時，把便利貼移回看得到的地方。</summary>
    public void KeepVisible()
    {
        var a = Screen.FromRectangle(Bounds).WorkingArea;
        Location = new(Math.Clamp(Left, a.X, Math.Max(a.X, a.Right - Width)), Math.Clamp(Top, a.Y, Math.Max(a.Y, a.Bottom - Height)));
    }

    void ShowMenu(Point p)
    {
        var m = new ContextMenuStrip { Font = new Font(Theme.Font, 10), ShowImageMargin = false, ShowCheckMargin = true };
        void Item(string t, Action a, bool check) { var i = new ToolStripMenuItem(t) { Checked = check }; i.Click += (_, _) => a(); m.Items.Add(i); }
        MenuHead(Item, () => m.Items.Add(new ToolStripSeparator()), Hit(p));
        m.Items.Add(new ToolStripSeparator());
        Item("固定在最上層", () => { SetPin(!_state.Pin); StateChanged?.Invoke(); }, _state.Pin);
        Item("收合", () => { SetFolded(!_state.Folded); StateChanged?.Invoke(); }, _state.Folded);
        if (CanResize) Item("還原自訂框架大小", () =>
        {
            _state.CustomWidth = _state.CustomViewHeight = null;
            Relayout(); KeepVisible(); StateChanged?.Invoke();
        }, false);
        foreach (int z in new[] { 50, 100, 150 }) Item($"大小 {z}%", () => { SetZoom(z); StateChanged?.Invoke(); }, _state.Zoom == z);
        var colors = new ToolStripMenuItem("顏色");
        string[] names = ["自動", "天空藍", "草莓粉", "薄荷綠", "檸檬黃", "薰衣草紫", "蜜桃橘", "湖水綠", "玫瑰紫", "抹茶綠"];
        for (int i = 0; i < names.Length; i++)
        {
            int c = i; var it = new ToolStripMenuItem(names[i]) { Checked = _state.Color == i };
            if (i > 0) it.BackColor = Theme.Of(i);
            it.Click += (_, _) => { _state.Color = c; Invalidate(); StateChanged?.Invoke(); };
            colors.DropDownItems.Add(it);
        }
        m.Items.Add(colors); m.Items.Add(new ToolStripSeparator());
        Item("不顯示這一張", () => HideNote?.Invoke(), false);
        Item("開啟主畫面", () => OpenMain?.Invoke(), false);
        m.Closed += (_, _) => BeginInvoke(m.Dispose);
        m.Show(this, p);
    }

    protected override void OnFormClosing(FormClosingEventArgs e) { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; HideNote?.Invoke(); } base.OnFormClosing(e); }
    protected override void Dispose(bool disposing) { if (disposing) _tip.Dispose(); base.Dispose(disposing); }
}
