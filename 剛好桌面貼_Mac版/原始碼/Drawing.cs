using System.Globalization;
using Avalonia.Media;
using Av = Avalonia;

namespace DeskNotes;

[Flags] internal enum TextStyle { Regular = 0, Bold = 1, Strikeout = 8 }
internal enum GraphicsUnit { Point, Pixel }
[Flags] internal enum TextFormatFlags { Left = 0, HorizontalCenter = 1, VerticalCenter = 4, WordBreak = 16, EndEllipsis = 0x8000 }

/// <summary>字型。行高固定用字級的 1.36 倍，不受系統字型影響。</summary>
internal sealed class Font(float size, TextStyle style = TextStyle.Regular, GraphicsUnit unit = GraphicsUnit.Point)
{
    public Font(Font f, TextStyle style) : this(f.Px, style, GraphicsUnit.Pixel) { }
    public float Px { get; } = unit == GraphicsUnit.Pixel ? size : size * 96 / 72;
    public TextStyle Style { get; } = style;
    public int Height => (int)Math.Ceiling(Px * 1.36);
    public FontFamily Family => (Style & TextStyle.Bold) != 0 ? Look.BoldFamily : Look.Family;
    public FontWeight Weight => (Style & TextStyle.Bold) != 0 ? FontWeight.SemiBold : FontWeight.Normal;
}

/// <summary>圓頭線條。</summary>
internal sealed class Pen(Color c, float width = 1)
{
    public bool Dash { get; init; }
    public Av.Media.Pen Make() => new(Graphics.Brush(c), width, Dash ? new DashStyle([3, 2], 0) : null, PenLineCap.Round, PenLineJoin.Round);
}

/// <summary>把 Windows 版用到的繪圖指令轉給 Avalonia。ctx 為 null 時只用來量文字。</summary>
internal sealed class Graphics(DrawingContext? ctx)
{
    public DrawingContext Context => ctx!;
    public static readonly Graphics Measure = new(null);
    static readonly Dictionary<int, IBrush> Brushes = [];
    public static IBrush Brush(Color c)
    {
        int k = c.ToArgb();
        if (!Brushes.TryGetValue(k, out var b)) Brushes[k] = b = new Av.Media.Immutable.ImmutableSolidColorBrush(Av.Media.Color.FromUInt32((uint)k));
        return b;
    }
    static Av.Point P(PointF p) => new(p.X, p.Y);
    static Av.Rect R(RectangleF r) => new(r.X, r.Y, Math.Max(0, r.Width), Math.Max(0, r.Height));

    public void DrawLine(Pen p, float x1, float y1, float x2, float y2) => ctx!.DrawLine(p.Make(), new(x1, y1), new(x2, y2));
    public void DrawLine(Pen p, PointF a, PointF b) => ctx!.DrawLine(p.Make(), P(a), P(b));
    public void DrawLines(Pen p, PointF[] pts) => ctx!.DrawGeometry(null, p.Make(), new PolylineGeometry(pts.Select(P), false));
    public void DrawRectangle(Pen p, float x, float y, float w, float h) => ctx!.DrawRectangle(p.Make(), new(x, y, w, h));
    public void FillRectangle(Color c, RectangleF r) => ctx!.FillRectangle(Brush(c), R(r));
    public void FillPolygon(Color c, PointF[] pts) => ctx!.DrawGeometry(Brush(c), null, new PolylineGeometry(pts.Select(P), true));
    public void FillEllipse(Color c, float x, float y, float w, float h) => ctx!.DrawEllipse(Brush(c), null, new Av.Rect(x, y, w, h));
    public void DrawEllipse(Pen p, float x, float y, float w, float h) => ctx!.DrawEllipse(null, p.Make(), new Av.Rect(x, y, w, h));
    public void DrawBezier(Pen p, PointF a, PointF b, PointF c, PointF d)
    {
        var g = new StreamGeometry();
        using (var s = g.Open()) { s.BeginFigure(P(a), false); s.CubicBezierTo(P(b), P(c), P(d)); s.EndFigure(false); }
        ctx!.DrawGeometry(null, p.Make(), g);
    }
    public void DrawArc(Pen p, float x, float y, float w, float h, float from, float sweep)
    {
        Av.Point At(float a) => new(x + w / 2 + w / 2 * Math.Cos(a * Math.PI / 180), y + h / 2 + h / 2 * Math.Sin(a * Math.PI / 180));
        var g = new StreamGeometry();
        using (var s = g.Open()) { s.BeginFigure(At(from), false); s.ArcTo(At(from + sweep), new Av.Size(w / 2, h / 2), 0, sweep > 180, SweepDirection.Clockwise); s.EndFigure(false); }
        ctx!.DrawGeometry(null, p.Make(), g);
    }
    /// <summary>圓角矩形。d 是圓角直徑。</summary>
    public void Fill(RectangleF r, float d, Color fill, Color? line = null, float width = 1)
    {
        float q = Math.Max(1, Math.Min(d, Math.Min(r.Width, r.Height))) / 2;
        ctx!.DrawRectangle(Brush(fill), line is { } c ? new Pen(c, width).Make() : null, new Av.RoundedRect(R(r), q));
    }

    static FormattedText Make(string s, Font f, Color c, double width, TextFormatFlags flags)
    {
        var t = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(f.Family, Av.Media.FontStyle.Normal, f.Weight), f.Px, Brush(c)) { LineHeight = f.Height };
        bool wrap = (flags & TextFormatFlags.WordBreak) != 0;
        if ((f.Style & TextStyle.Strikeout) != 0) t.SetTextDecorations(TextDecorations.Strikethrough);
        if (wrap || (flags & (TextFormatFlags.EndEllipsis | TextFormatFlags.HorizontalCenter)) != 0) t.MaxTextWidth = Math.Max(1, width);
        if (!wrap) t.MaxLineCount = 1;
        t.Trimming = (flags & TextFormatFlags.EndEllipsis) != 0 ? TextTrimming.CharacterEllipsis : TextTrimming.None;
        if ((flags & TextFormatFlags.HorizontalCenter) != 0) t.TextAlignment = TextAlignment.Center;
        return t;
    }

    /// <summary>換行後的高度，一定是行高的整數倍。</summary>
    public int TextHeight(string s, Font f, int width) => Math.Max(f.Height, (int)Math.Round(Make(s, f, Color.Black, width, TextFormatFlags.WordBreak).Height / f.Height) * f.Height);

    public void Text(string s, Font f, Rectangle r, Color c, TextFormatFlags flags)
    {
        if (r.Width <= 0 || s == "") return;
        bool wrap = (flags & TextFormatFlags.WordBreak) != 0;
        var t = Make(wrap ? s : s.Replace('\n', ' '), f, c, r.Width, flags);
        if (wrap) t.MaxLineCount = Math.Max(1, r.Height / f.Height);
        double y = (flags & TextFormatFlags.VerticalCenter) != 0 ? r.Y + (r.Height - t.Height) / 2 : r.Y;
        ctx!.DrawText(t, new(r.X, y));
    }
}
