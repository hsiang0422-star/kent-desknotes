using System.Drawing.Drawing2D;

namespace DeskNotes;

/// <summary>本機便條：米白紙張、方角、上方一段紙膠帶，和 Google 活動的便利貼一眼就能分開。直接在紙上編輯。</summary>
internal sealed class MemoForm : DeskNote
{
    static readonly Color Cream = Color.FromArgb(255, 252, 243), Rule = Color.FromArgb(236, 228, 208);

    readonly Memo _memo;
    readonly System.Windows.Forms.Timer _idle = new() { Interval = 800 };
    TextBox? _box; string _editing = ""; Rectangle _spot;      // 正在編輯的位置："title"、"text"、"new" 或 "i" 加上項目編號
    bool _closing;

    /// <summary>內容有變動，需要存檔。</summary>
    public event Action? Edited;
    public event Action? DeleteMemo;

    public MemoForm(NoteContent content, NoteState state) : base(content, state)
    {
        _memo = content.Memo!;
        _idle.Tick += (_, _) => { _idle.Stop(); Edited?.Invoke(); };
    }

    public bool Editing => _box != null;
    bool Todo => _memo.Kind == MemoKind.Todo;
    bool Small => _state.Zoom == 50;
    protected override int MaxView => 340;
    protected override int MinView => Todo ? 60 : 110;
    protected override Color Paper => Cream;
    protected override Color HeaderColor => Cream;
    protected override bool Rounded => false;
    protected override string[] HeaderButtons => Small || _state.Folded ? ["hide", "pin", "fold"] : ["hide", "pin", "fold", "zoom", "del"];
    protected override string HeaderText => _editing == "title" ? "" : !_state.Folded || Small || !Todo || _memo.Items.Count == 0 ? _memo.Name : $"{_memo.Name}・{_memo.Items.Count(i => i.Done)}/{_memo.Items.Count}";
    protected override int HeaderLeft => S(34);

    int Corner => _state.Folded ? 0 : S(20);
    protected override GraphicsPath Outline()
    {
        var p = new GraphicsPath(); int c = Corner;
        p.AddPolygon([new Point(0, 0), new Point(Width, 0), new Point(Width, Height - c), new Point(Width - c, Height), new Point(0, Height)]);
        return p;
    }

    protected override void Decorate(Graphics g, Rectangle title)
    {
        // 紙膠帶、種類圖示、虛線，以及右下角的摺角
        using (var tape = new SolidBrush(Fill)) g.FillRectangle(tape, 0, 0, Width, S(6));
        using (var stripe = new Pen(Color.FromArgb(110, Color.White), S(3)))
            for (int x = -S(6); x < Width; x += S(12)) g.DrawLine(stripe, x, S(7), x + S(8), -S(1));
        using var ink = new Pen(Theme.Shade(Fill, .55), Math.Max(1.3f, 1.7f * K)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        float ix = S(12), iy = (HeaderH - S(15)) / 2f + S(1), u = S(15);
        if (Todo) { g.DrawRectangle(ink, ix, iy, u, u); g.DrawLines(ink, [new PointF(ix + u * .22f, iy + u * .52f), new PointF(ix + u * .42f, iy + u * .74f), new PointF(ix + u * .8f, iy + u * .28f)]); }
        else foreach (float t in new[] { .1f, .5f, .9f }) g.DrawLine(ink, ix, iy + u * t, ix + (t > .8f ? u * .6f : u), iy + u * t);
        if (_hot == "title" && _editing == "") { using var b = new SolidBrush(Mix(Fill, Cream, .7f)); g.FillRectangle(b, title.X - S(2), S(9), title.Width, HeaderH - S(12)); }
        _hits.Add((title, "title"));
        if (_state.Folded) return;
        using (var dash = new Pen(Theme.Shade(Fill, .85)) { DashStyle = DashStyle.Dash }) g.DrawLine(dash, S(10), HeaderH - 1, Width - S(10), HeaderH - 1);
        int c = Corner; using var fold = new SolidBrush(Theme.Shade(Fill, .92));
        g.FillPolygon(fold, [new Point(Width - c, Height - c), new Point(Width, Height - c), new Point(Width - c, Height)]);
        using var edge = new Pen(Color.FromArgb(214, 204, 180)); g.DrawRectangle(edge, 0, 0, Width - 1, Height - 1); g.DrawLine(edge, Width - 1, Height - c - 1, Width - c - 1, Height - 1);
    }

    const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix, Line = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;

    protected override int Body(Graphics g, bool draw)
    {
        int w = S(WidthUnits), pad = S(14), top = HeaderH - _scroll;
        using var f = F(15);
        if (!Todo)
        {
            var size = new Size(w - 2 * pad, int.MaxValue);
            int h = _memo.Text == "" ? 0 : TextRenderer.MeasureText(g, _memo.Text + (_memo.Text.EndsWith('\n') ? " " : ""), f, size, Wrap).Height;
            if (_editing == "text") _spot = new(pad, HeaderH + S(10), w - 2 * pad, Math.Max(S(60), _view - S(10) - Corner));
            if (draw)
            {
                using var rule = new Pen(Rule);
                for (int y = top + S(10) + f.Height; y < Height; y += f.Height) if (y > HeaderH) g.DrawLine(rule, pad, y, w - pad, y);
                if (_editing != "text") Theme.Text(g, _memo.Text == "" ? "點一下開始寫…" : _memo.Text, f, new Rectangle(pad, top + S(10), w - 2 * pad, Math.Max(h, f.Height)), _memo.Text == "" ? Theme.Muted : Theme.Ink, Wrap);
                _hits.Add((new Rectangle(0, HeaderH, w, _view), "text"));
            }
            // 編輯時先撐開，打字時紙張才不會一直跳動
            return Math.Max(h + S(12) + Corner, _editing == "text" ? S(220) : 0);
        }

        int by = S(6), box = Math.Max(S(18), (int)(13 * DeviceDpi / 96f)), x = pad + box + S(9), del = S(24), tw = w - x - del - S(4);
        using var gone = new Font(f, FontStyle.Strikeout); using var tick = new Pen(Color.White, Math.Max(1.6f, 2.2f * K)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var frame = new Pen(Theme.Shade(Fill, .6), Math.Max(1.2f, 1.6f * K));
        foreach (var i in _memo.Items)
        {
            string id = i.Uid.ToString();
            int th = _editing == "i" + id ? f.Height : Small ? f.Height : TextRenderer.MeasureText(g, i.Text, f, new Size(tw, int.MaxValue), Wrap).Height, h = Math.Max(th, box) + S(10);
            var row = new Rectangle(0, top + by, w, h);
            if (_editing == "i" + id) _spot = new(x, row.Y + (h - f.Height) / 2, w - x - pad, f.Height);
            if (draw && row.Bottom > HeaderH && row.Top < Height)
            {
                bool hot = _hot.Length > 1 && _hot[1..] == id;
                if (hot) { using var b = new SolidBrush(Mix(Fill, Cream, .75f)); g.FillRectangle(b, S(6), row.Y, w - S(12), h); }
                var r = new Rectangle(pad, row.Y + S(5) + Math.Max(0, (Math.Min(f.Height, th) - box) / 2), box, box);
                Theme.Fill(g, r, S(7), i.Done ? Theme.Shade(Fill, .6) : Color.White); using (var p = Theme.Round(r, S(7))) g.DrawPath(frame, p);
                if (i.Done) g.DrawLines(tick, [new PointF(r.X + box * .24f, r.Y + box * .52f), new PointF(r.X + box * .43f, r.Y + box * .72f), new PointF(r.X + box * .78f, r.Y + box * .3f)]);
                if (_editing != "i" + id) Theme.Text(g, i.Text, i.Done ? gone : f, new Rectangle(x, row.Y + S(5), tw, th), i.Done ? Theme.Muted : Theme.Ink, Small ? Line : Wrap);
                var clip = new Rectangle(0, HeaderH, w, _view);
                _hits.Add((Rectangle.Intersect(row, clip), "i" + id)); _hits.Add((Rectangle.Intersect(new Rectangle(0, row.Y, x - S(3), h), clip), "c" + id));
                var xr = new Rectangle(w - del - S(4), row.Y, del, h);
                if (hot && _editing == "")
                {
                    float cx = xr.X + del / 2f, cy = xr.Y + S(5) + f.Height / 2f, d = 3.5f * K; using var pen = new Pen(_hot[0] == 'x' ? Theme.PinkDeep : Theme.Muted, Math.Max(1.3f, 1.7f * K));
                    g.DrawLine(pen, cx - d, cy - d, cx + d, cy + d); g.DrawLine(pen, cx - d, cy + d, cx + d, cy - d);
                }
                _hits.Add((Rectangle.Intersect(xr, clip), "x" + id));
            }
            by += h;
        }
        int ah = Math.Max(f.Height, box) + S(10); var add = new Rectangle(0, top + by, w, ah);
        if (_editing == "new") _spot = new(x, add.Y + (ah - f.Height) / 2, w - x - pad, f.Height);
        if (draw && add.Bottom > HeaderH)
        {
            float cx = pad + box / 2f, cy = add.Y + ah / 2f, d = 5 * K; using var pen = new Pen(Theme.Muted, Math.Max(1.4f, 1.8f * K)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(pen, cx - d, cy, cx + d, cy); g.DrawLine(pen, cx, cy - d, cx, cy + d);
            if (_editing != "new") Theme.Text(g, "新增事項", f, new Rectangle(x, add.Y, tw, ah), _hot == "new" ? Theme.Ink : Theme.Muted, Line);
            _hits.Add((Rectangle.Intersect(add, new Rectangle(0, HeaderH, w, _view)), "new"));
        }
        return by + ah + S(8);
    }

    // ── 編輯 ─────────────────────────────

    /// <summary>剛新增時直接可以打字。</summary>
    public void Start() { Activate(); Edit(Todo ? "new" : "text"); }

    MemoItem? Item(string id) => _memo.Items.FirstOrDefault(i => "i" + i.Uid == id);

    void Edit(string what)
    {
        Commit();
        if (_state.Folded && what != "title") return;
        _editing = what;
        var f = what == "title" ? F(15, FontStyle.Bold) : F(15);
        bool multi = what == "text";
        var box = new TextBox { BorderStyle = BorderStyle.None, Multiline = multi, AcceptsReturn = multi, BackColor = multi ? Cream : Color.White, ForeColor = Theme.Ink, Font = f, MaxLength = multi ? 20000 : what == "title" ? 60 : 500 };
        box.AccessibleName = what == "title" ? "便條標題" : multi ? "便條內容" : "待辦事項"; box.Disposed += (_, _) => f.Dispose();
        box.Text = what == "title" ? _memo.Title : multi ? _memo.Text.ReplaceLineEndings("\r\n") : Item(what)?.Text ?? "";
        if (what == "title") box.PlaceholderText = _memo.Name;
        if (multi) { using var g = CreateGraphics(); if (TextRenderer.MeasureText(g, _memo.Text, f, new Size(S(WidthUnits) - S(28), int.MaxValue), Wrap).Height > S(280)) box.ScrollBars = ScrollBars.Vertical; }
        _box = box;
        if (what == "new") _scroll = int.MaxValue / 2;        // 捲到最下面，Relayout 會收回範圍內
        Relayout();
        Controls.Add(box); PlaceBox(); KeepVisible();
        box.Focus(); box.SelectionStart = box.TextLength;
        box.TextChanged += (_, _) => { if (Keep()) { _idle.Stop(); _idle.Start(); } };
        box.LostFocus += (_, _) => { if (_box == box) Commit(); };
        box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape || (e.KeyCode == Keys.Enter && (!multi || e.Control)))
            {
                e.SuppressKeyPress = e.Handled = true;
                bool more = e.KeyCode == Keys.Enter && what == "new" && box.Text.Trim() != "";
                if (more) Edit("new"); else if (e.KeyCode == Keys.Enter && what == "title" && _memo.IsEmpty && !_state.Folded) Edit(Todo ? "new" : "text"); else Commit();
            }
        };
    }

    /// <summary>邊打邊記下內容；還沒確定的新事項等到結束編輯才加入。</summary>
    bool Keep()
    {
        if (_box == null) return false;
        if (_editing == "text") _memo.Text = _box.Text.ReplaceLineEndings("\n");
        else if (_editing == "title") _memo.Title = _box.Text.Trim();
        else return false;
        return true;
    }

    /// <summary>結束編輯並保留內容。</summary>
    public void Commit()
    {
        if (_box is not { } box) return;
        Keep();
        string what = _editing, text = box.Text.Trim(); _box = null; _editing = "";
        if (what == "new" && text != "") _memo.Items.Add(new MemoItem { Text = text });
        else if (Item(what) is { } i) { if (text == "") _memo.Items.Remove(i); else i.Text = text; }
        _idle.Stop();
        if (!_closing && IsHandleCreated) { Controls.Remove(box); BeginInvoke(box.Dispose); Relayout(); KeepVisible(); }
        Edited?.Invoke();
    }

    void PlaceBox()
    {
        if (_box == null) return;
        using (var g = CreateGraphics()) Body(g, false);      // 捲動位置確定後，重新計算編輯框的位置
        if (_editing == "title") { int left = HeaderLeft, bw = _hits.Where(h => h.id is "zoom" or "del" or "fold").Select(h => h.r.X).DefaultIfEmpty(Width - S(90)).Min(); _spot = new(left, (HeaderH - _box.PreferredHeight) / 2 + S(2), Math.Max(S(50), bw - left - S(4)), _box.PreferredHeight); }
        _box.Bounds = _spot; _box.Visible = _editing == "title" || (_spot.Top >= HeaderH && _spot.Bottom <= Height);
    }
    public override void Relayout() { base.Relayout(); Text = _memo.Name; PlaceBox(); }
    protected override void Scrolled() { if (_box == null || _editing is "text" or "title") return; PlaceBox(); }

    protected override void OnMouseDown(MouseEventArgs e) { Commit(); Update(); base.OnMouseDown(e); }
    protected override void OnVisibleChanged(EventArgs e) { if (!Visible) Commit(); base.OnVisibleChanged(e); }
    public override void SetFolded(bool on) { Commit(); base.SetFolded(on); }
    public override void SetZoom(int z) { Commit(); base.SetZoom(z); }

    // ── 操作 ─────────────────────────────

    protected override string TipOf(string id) => id switch { "title" => "點一下修改標題", "text" => "", "new" => "新增一項，按 Enter 可以連續輸入", "del" => "刪除這張便條", _ => id[0] switch { 'c' => "勾選完成", 'x' => "刪除這一項", _ => "點一下修改" } };

    protected override void Pressed(string id)
    {
        switch (id)
        {
            case "del": DeleteMemo?.Invoke(); break;
            case "title" or "text" or "new": Edit(id); break;
            default:
                if (Item("i" + id[1..]) is not { } i) break;
                if (id[0] == 'i') { Edit(id); break; }
                if (id[0] == 'c') i.Done = !i.Done; else _memo.Items.Remove(i);
                Refit(); break;
        }
    }
    void Refit() { Relayout(); KeepVisible(); Edited?.Invoke(); }

    protected override void MenuHead(Action<string, Action, bool> item, Action line, string id)
    {
        if (Todo && id.Length > 1 && Item("i" + id[1..]) is { } i)
        {
            int at = _memo.Items.IndexOf(i);
            void Move(int to) { _memo.Items.RemoveAt(at); _memo.Items.Insert(to, i); Refit(); }
            item("修改這一項", () => Edit("i" + i.Uid), false);
            if (at > 0) item("往上移", () => Move(at - 1), false);
            if (at < _memo.Items.Count - 1) item("往下移", () => Move(at + 1), false);
            item("刪除這一項", () => { _memo.Items.Remove(i); Refit(); }, false);
            line();
        }
        item("修改標題", () => Edit("title"), false);
        if (_memo.Items.Any(i => i.Done)) item("清除已完成的事項", () => { _memo.Items.RemoveAll(i => i.Done); Refit(); }, false);
        item(Todo ? "改成一般文字" : "改成待辦事項", () => { Commit(); _memo.Convert(); _scroll = 0; Refit(); }, false);
        item("刪除這張便條…", () => DeleteMemo?.Invoke(), false);
    }

    protected override void Dispose(bool disposing) { if (disposing) { _closing = true; Commit(); _idle.Dispose(); } base.Dispose(disposing); }
}
