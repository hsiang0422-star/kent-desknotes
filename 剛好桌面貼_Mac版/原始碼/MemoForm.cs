using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;

namespace DeskNotes;

/// <summary>本機便條：米白紙張、方角、上方一段紙膠帶，和 Google 活動的便利貼一眼就能分開。直接在紙上編輯。</summary>
internal sealed class MemoForm : DeskNote
{
    static readonly Color Cream = Color.FromArgb(255, 252, 243), Rule = Color.FromArgb(236, 228, 208);

    readonly Memo _memo;
    readonly DispatcherTimer _idle = new() { Interval = TimeSpan.FromMilliseconds(800) };
    TextBox? _box; string _editing = ""; Rectangle _field;      // 正在編輯的位置："title"、"text"、"new" 或 "i" 加上項目編號
    bool _closing;

    /// <summary>內容有變動，需要存檔。</summary>
    public event Action? Edited;
    public event Action? DeleteMemo;

    public MemoForm(NoteContent content, NoteState state) : base(content, state)
    {
        _memo = content.Memo!;
        _idle.Tick += (_, _) => { _idle.Stop(); Edited?.Invoke(); };
        Deactivated += (_, _) => Commit();
    }

    public bool Editing => _box != null;
    /// <summary>正在輸入或拖曳，先不要重新排列。</summary>
    public bool Busy => Editing || Dragging;
    bool Todo => _memo.Kind == MemoKind.Todo;
    bool Small => _state.Zoom == 50;
    protected override int MaxView => 340;
    protected override int MinView => Todo ? 60 : 110;
    protected override Color Paper => Cream;
    protected override Color HeaderColor => Cream;
    protected override string[] HeaderButtons => Small || _state.Folded ? ["hide", "pin", "fold"] : ["hide", "pin", "fold", "zoom", "del"];
    protected override string HeaderText => _editing == "title" ? "" : !_state.Folded || Small || !Todo || _memo.Items.Count == 0 ? _memo.Name : $"{_memo.Name}・{_memo.Items.Count(i => i.Done)}/{_memo.Items.Count}";
    protected override int HeaderLeft => S(34);

    int Corner => _state.Folded ? 0 : S(20);
    protected override Geometry Outline() { int c = Corner; return new PolylineGeometry([new(0, 0), new(W, 0), new(W, H - c), new(W - c, H), new(0, H)], true); }

    protected override void Decorate(Graphics g, Rectangle title)
    {
        // 紙膠帶、種類圖示、虛線，以及右下角的摺角
        g.FillRectangle(Fill, new(0, 0, W, S(6)));
        using (g.Context.PushClip(new Avalonia.Rect(0, 0, W, S(6))))
        {
            var stripe = new Pen(Color.FromArgb(110, Color.White), S(3));
            for (int x = -S(6); x < W; x += S(12)) g.DrawLine(stripe, x, S(7), x + S(8), -S(1));
        }
        var ink = new Pen(Look.Shade(Fill, .55), Math.Max(1.3f, 1.7f * K));
        float ix = S(12), iy = (HeaderH - S(15)) / 2f + S(1), u = S(15);
        if (Todo) { g.DrawRectangle(ink, ix, iy, u, u); g.DrawLines(ink, [new(ix + u * .22f, iy + u * .52f), new(ix + u * .42f, iy + u * .74f), new(ix + u * .8f, iy + u * .28f)]); }
        else foreach (float t in new[] { .1f, .5f, .9f }) g.DrawLine(ink, ix, iy + u * t, ix + (t > .8f ? u * .6f : u), iy + u * t);
        if (_hot == "title" && _editing == "") g.FillRectangle(Mix(Fill, Cream, .7f), new(title.X - S(2), S(9), title.Width, HeaderH - S(12)));
        _hits.Add((title, "title"));
        if (_state.Folded) return;
        g.DrawLine(new Pen(Look.Shade(Fill, .85)) { Dash = true }, S(10), HeaderH - 1, W - S(10), HeaderH - 1);
        int c = Corner;
        g.FillPolygon(Look.Shade(Fill, .92), [new(W - c, H - c), new(W, H - c), new(W - c, H)]);
        var edge = new Pen(Color.FromArgb(214, 204, 180)); g.DrawLines(edge, [new(.5f, .5f), new(W - .5f, .5f), new(W - .5f, H - c), new(W - c, H - .5f), new(.5f, H - .5f), new(.5f, .5f)]);
    }

    const TextFormatFlags Wrap = TextFormatFlags.WordBreak, Line = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;

    protected override int Body(Graphics g, bool draw)
    {
        int w = S(WidthUnits), pad = S(14), top = HeaderH - _scroll;
        var f = F(15);
        if (!Todo)
        {
            int h = _memo.Text == "" ? 0 : g.TextHeight(_memo.Text + (_memo.Text.EndsWith('\n') ? " " : ""), f, w - 2 * pad);
            if (_editing == "text") _field = new(pad, HeaderH + S(10), w - 2 * pad, Math.Max(S(60), _view - S(10) - Corner));
            if (draw)
            {
                var rule = new Pen(Rule);
                for (int y = top + S(10) + f.Height; y < H; y += f.Height) if (y > HeaderH) g.DrawLine(rule, pad, y, w - pad, y);
                if (_editing != "text") Look.Text(g, _memo.Text == "" ? "點一下開始寫…" : _memo.Text, f, new Rectangle(pad, top + S(10), w - 2 * pad, Math.Max(h, f.Height)), _memo.Text == "" ? Look.Muted : Look.Ink, Wrap);
                _hits.Add((new Rectangle(0, HeaderH, w, _view), "text"));
            }
            // 編輯時先撐開，打字時紙張才不會一直跳動
            return Math.Max(h + S(12) + Corner, _editing == "text" ? S(220) : 0);
        }

        int by = S(6), box = Math.Max(S(18), 13), x = pad + box + S(9), del = S(24), tw = w - x - del - S(4);
        var gone = new Font(f, TextStyle.Strikeout); var tick = new Pen(Color.White, Math.Max(1.6f, 2.2f * K));
        foreach (var i in _memo.Items)
        {
            string id = i.Uid.ToString();
            int th = _editing == "i" + id ? f.Height : Small ? f.Height : g.TextHeight(i.Text, f, tw), h = Math.Max(th, box) + S(10);
            var row = new Rectangle(0, top + by, w, h);
            if (_editing == "i" + id) _field = new(x, row.Y + (h - f.Height) / 2, w - x - pad, f.Height);
            if (draw && row.Bottom > HeaderH && row.Top < H)
            {
                bool hot = _hot.Length > 1 && _hot[1..] == id;
                if (hot) g.FillRectangle(Mix(Fill, Cream, .75f), new(S(6), row.Y, w - S(12), h));
                var r = new Rectangle(pad, row.Y + S(5) + Math.Max(0, (Math.Min(f.Height, th) - box) / 2), box, box);
                Look.Fill(g, r, S(7), i.Done ? Look.Shade(Fill, .6) : Color.White, Look.Shade(Fill, .6), Math.Max(1.2f, 1.6f * K)); 
                if (i.Done) g.DrawLines(tick, [new(r.X + box * .24f, r.Y + box * .52f), new(r.X + box * .43f, r.Y + box * .72f), new(r.X + box * .78f, r.Y + box * .3f)]);
                if (_editing != "i" + id) Look.Text(g, i.Text, i.Done ? gone : f, new Rectangle(x, row.Y + S(5), tw, th), i.Done ? Look.Muted : Look.Ink, Small ? Line : Wrap);
                var clip = new Rectangle(0, HeaderH, w, _view);
                _hits.Add((Rectangle.Intersect(row, clip), "i" + id)); _hits.Add((Rectangle.Intersect(new Rectangle(0, row.Y, x - S(3), h), clip), "c" + id));
                var xr = new Rectangle(w - del - S(4), row.Y, del, h);
                if (hot && _editing == "")
                {
                    float cx = xr.X + del / 2f, cy = xr.Y + S(5) + f.Height / 2f, d = 3.5f * K; var pen = new Pen(_hot[0] == 'x' ? Look.PinkDeep : Look.Muted, Math.Max(1.3f, 1.7f * K));
                    g.DrawLine(pen, cx - d, cy - d, cx + d, cy + d); g.DrawLine(pen, cx - d, cy + d, cx + d, cy - d);
                }
                _hits.Add((Rectangle.Intersect(xr, clip), "x" + id));
            }
            by += h;
        }
        int ah = Math.Max(f.Height, box) + S(10); var add = new Rectangle(0, top + by, w, ah);
        if (_editing == "new") _field = new(x, add.Y + (ah - f.Height) / 2, w - x - pad, f.Height);
        if (draw && add.Bottom > HeaderH)
        {
            float cx = pad + box / 2f, cy = add.Y + ah / 2f, d = 5 * K; var pen = new Pen(Look.Muted, Math.Max(1.4f, 1.8f * K));
            g.DrawLine(pen, cx - d, cy, cx + d, cy); g.DrawLine(pen, cx, cy - d, cx, cy + d);
            if (_editing != "new") Look.Text(g, "新增事項", f, new Rectangle(x, add.Y, tw, ah), _hot == "new" ? Look.Ink : Look.Muted, Line);
            _hits.Add((Rectangle.Intersect(add, new Rectangle(0, HeaderH, w, _view)), "new"));
        }
        return by + ah + S(8);
    }

    // ── 編輯 ─────────────────────────────

    /// <summary>剛新增時直接可以打字。</summary>
    public void Start() { Mac.Activate(); Activate(); Edit(Todo ? "new" : "text"); }

    MemoItem? Item(string id) => _memo.Items.FirstOrDefault(i => "i" + i.Uid == id);

    void Edit(string what)
    {
        Commit();
        if (_state.Folded && what != "title") return;
        _editing = what;
        var f = what == "title" ? F(15, TextStyle.Bold) : F(15);
        bool multi = what == "text";
        var box = new TextBox
        {
            AcceptsReturn = multi, TextWrapping = multi ? TextWrapping.Wrap : TextWrapping.NoWrap, FontSize = f.Px, FontFamily = f.Family, FontWeight = f.Weight, LineHeight = f.Height, MaxLength = multi ? 20000 : what == "title" ? 60 : 500,
            Text = what == "title" ? _memo.Title : multi ? _memo.Text : Item(what)?.Text ?? "", Watermark = what == "title" ? _memo.Name : null,
        };
        box.Classes.Add("paper"); if (multi) box.Classes.Add("wide");
        AutomationProperties.SetName(box, what == "title" ? "便條標題" : multi ? "便條內容" : "待辦事項");
        _box = box;
        if (what == "new") _scroll = int.MaxValue / 2;        // 捲到最下面，Relayout 會收回範圍內
        Relayout();
        _face.Children.Add(box); PlaceBox(); KeepVisible();
        box.CaretIndex = box.Text.Length; Later(() => { if (_box == box) box.Focus(); }); box.Focus();
        box.TextChanged += (_, _) => { if (_box == box && Keep()) { _idle.Stop(); _idle.Start(); } };
        box.LostFocus += (_, _) => { if (_box == box && !box.IsKeyboardFocusWithin && box.ContextFlyout?.IsOpen != true) Commit(); };
        // 要比輸入框先看到按鍵，Enter 才不會變成換行
        box.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Escape || (e.Key == Avalonia.Input.Key.Enter && (!multi || (e.KeyModifiers & (KeyModifiers.Meta | KeyModifiers.Control)) != 0)))
            {
                e.Handled = true;
                bool more = e.Key == Avalonia.Input.Key.Enter && what == "new" && (box.Text ?? "").Trim() != "";
                if (more) Edit("new"); else if (e.Key == Avalonia.Input.Key.Enter && what == "title" && _memo.IsEmpty && !_state.Folded) Edit(Todo ? "new" : "text"); else Commit();
            }
        }, RoutingStrategies.Tunnel);
    }

    /// <summary>邊打邊記下內容；還沒確定的新事項等到結束編輯才加入。</summary>
    bool Keep()
    {
        if (_box == null) return false;
        if (_editing == "text") _memo.Text = (_box.Text ?? "").ReplaceLineEndings("\n");
        else if (_editing == "title") _memo.Title = (_box.Text ?? "").Trim();
        else return false;
        return true;
    }

    /// <summary>結束編輯並保留內容。</summary>
    public void Commit()
    {
        if (_box is not { } box) return;
        Keep();
        string what = _editing, text = (box.Text ?? "").Trim(); _box = null; _editing = "";
        if (what == "new" && text != "") _memo.Items.Add(new MemoItem { Text = text });
        else if (Item(what) is { } i) { if (text == "") _memo.Items.Remove(i); else i.Text = text; }
        _idle.Stop();
        _face.Children.Remove(box);
        if (!_closing) { Relayout(); KeepVisible(); }
        Edited?.Invoke();
    }

    void PlaceBox()
    {
        if (_box == null) return;
        Body(Graphics.Measure, false);      // 捲動位置確定後，重新計算編輯框的位置
        if (_editing == "title")
        {
            int left = HeaderLeft, h = F(15).Height, right = S(6) + HeaderButtons.Sum(id => id == "zoom" ? S(40) : Math.Max(S(25), 20));
            _field = new(left, (HeaderH - h) / 2, Math.Max(S(50), W - right - left - S(4)), h);
        }
        Canvas.SetLeft(_box, _field.X); Canvas.SetTop(_box, _field.Y); _box.Width = _field.Width; _box.Height = _field.Height;
        _box.IsVisible = _editing == "title" || (_field.Top >= HeaderH && _field.Bottom <= H);
    }
    public override void Relayout() { base.Relayout(); Title = _memo.Name; PlaceBox(); }
    protected override void Scrolled() { if (_box == null || _editing is "text" or "title") return; PlaceBox(); }

    protected override void MouseDown(Point p)
    {
        // 結束編輯後版面可能改變，用按下時看到的項目為準
        base.MouseDown(p); Commit();
    }
    public override void Hide() { Commit(); base.Hide(); }
    public override void SetFolded(bool on) { Commit(); base.SetFolded(on); }
    public override void SetZoom(int z) { Commit(); base.SetZoom(z); }
    /// <summary>結束程式或刪除便條前呼叫。</summary>
    public void Finish() { _closing = true; Commit(); _idle.Stop(); }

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

    protected override void MenuHead(Action<string, Action> item, Action line, string id)
    {
        if (Todo && id.Length > 1 && Item("i" + id[1..]) is { } i)
        {
            int at = _memo.Items.IndexOf(i);
            void Move(int to) { _memo.Items.RemoveAt(at); _memo.Items.Insert(to, i); Refit(); }
            item("修改這一項", () => Edit("i" + i.Uid));
            if (at > 0) item("往上移", () => Move(at - 1));
            if (at < _memo.Items.Count - 1) item("往下移", () => Move(at + 1));
            item("刪除這一項", () => { _memo.Items.Remove(i); Refit(); });
            line();
        }
        item("修改標題", () => Edit("title"));
        if (_memo.Items.Any(i => i.Done)) item("清除已完成的事項", () => { _memo.Items.RemoveAll(i => i.Done); Refit(); });
        item(Todo ? "改成一般文字" : "改成待辦事項", () => { Commit(); _memo.Convert(); _scroll = 0; Refit(); });
        item("刪除這張便條…", () => DeleteMemo?.Invoke());
    }

}
