// GKR Forge icon (Galatasaray red #A90432 + yellow #FDB912, layout "B"), drawn as vectors on a 1024 grid: split ring (the wheel), flame drop, GKR, anvil.
// Small sizes use a simpler mark (ring + flame + G).
//   dotnet run --project tools/IconMaker -- GKRStudio/Assets assets   -> logo.png, app.ico, tray.png
//   dotnet run --project tools/IconMaker -- <dir>                     -> colour layout previews
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

string outDir = args.Length > 0 ? args[0] : "out";
Directory.CreateDirectory(outDir);

var Bg = Color.FromRgb(0x1B, 0x1E, 0x24);
var Orange = Color.FromRgb(0xF5, 0x7C, 0x1F);
var Amber = Color.FromRgb(0xFA, 0x9E, 0x2C);
var Yellow = Color.FromRgb(0xFF, 0xC2, 0x4B);
Brush B(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

const double C = 512; // centre x
Geometry Arc(double cx, double cy, double r, double thick, double fromDeg, double toDeg)
{
    // angles in degrees, 0 = right, counter-clockwise (screen y grows down, so negate)
    Point P(double rad, double deg) => new(cx + rad * Math.Cos(deg * Math.PI / 180), cy - rad * Math.Sin(deg * Math.PI / 180));
    double ro = r + thick / 2, ri = r - thick / 2;
    bool large = Math.Abs(toDeg - fromDeg) > 180;
    var fig = new PathFigure { StartPoint = P(ro, fromDeg), IsClosed = true };
    var sweepOuter = toDeg > fromDeg ? SweepDirection.Counterclockwise : SweepDirection.Clockwise;
    var sweepInner = sweepOuter == SweepDirection.Counterclockwise ? SweepDirection.Clockwise : SweepDirection.Counterclockwise;
    fig.Segments.Add(new ArcSegment(P(ro, toDeg), new Size(ro, ro), 0, large, sweepOuter, true));
    fig.Segments.Add(new LineSegment(P(ri, toDeg), true));
    fig.Segments.Add(new ArcSegment(P(ri, fromDeg), new Size(ri, ri), 0, large, sweepInner, true));
    return new PathGeometry([fig]);
}

Geometry Drop(double cx, double tipY, double bottomY, double width)
{
    // teardrop: pointed tip on top, round belly
    double r = width / 2, cy = bottomY - r;
    var fig = new PathFigure { StartPoint = new Point(cx, tipY), IsClosed = true };
    fig.Segments.Add(new BezierSegment(new Point(cx + r * 0.25, tipY + (cy - tipY) * 0.45), new Point(cx + r, cy - r * 0.55), new Point(cx + r, cy), true));
    fig.Segments.Add(new ArcSegment(new Point(cx - r, cy), new Size(r, r), 0, false, SweepDirection.Clockwise, true));
    fig.Segments.Add(new BezierSegment(new Point(cx - r, cy - r * 0.55), new Point(cx - r * 0.25, tipY + (cy - tipY) * 0.45), new Point(cx, tipY), true));
    return new PathGeometry([fig]);
}

Geometry Anvil(double cx, double top, double w)
{
    double s = w / 340.0;
    Point P(double x, double y) => new(cx + x * s, top + y * s);
    var fig = new PathFigure { StartPoint = P(-170, 6), IsClosed = true };   // horn tip
    fig.Segments.Add(new QuadraticBezierSegment(P(-110, -2), P(-70, 0), true));
    fig.Segments.Add(new LineSegment(P(150, 0), true));                      // top face
    fig.Segments.Add(new LineSegment(P(150, 46), true));
    fig.Segments.Add(new LineSegment(P(60, 46), true));
    fig.Segments.Add(new QuadraticBezierSegment(P(36, 52), P(36, 92), true)); // waist
    fig.Segments.Add(new LineSegment(P(95, 120), true));                     // foot
    fig.Segments.Add(new LineSegment(P(95, 140), true));
    fig.Segments.Add(new LineSegment(P(-95, 140), true));
    fig.Segments.Add(new LineSegment(P(-95, 120), true));
    fig.Segments.Add(new LineSegment(P(-36, 92), true));
    fig.Segments.Add(new QuadraticBezierSegment(P(-36, 52), P(-60, 46), true));
    fig.Segments.Add(new LineSegment(P(-70, 46), true));
    fig.Segments.Add(new QuadraticBezierSegment(P(-110, 40), P(-170, 6), true));
    return new PathGeometry([fig]);
}

var font = new Typeface(new FontFamily("Bahnschrift"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
Geometry Letters(string text, double size, double centreY, double tracking, out Rect bounds)
{
    var group = new GeometryGroup { FillRule = FillRule.Nonzero };
    double x = 0;
    var parts = new List<Geometry>();
    foreach (char ch in text)
    {
        var ft = new FormattedText(ch.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, font, size, Brushes.White, 1.0);
        var g = ft.BuildGeometry(new Point(x, 0));
        parts.Add(g);
        x += ft.WidthIncludingTrailingWhitespace + tracking;
    }
    foreach (var p in parts) group.Children.Add(p);
    var b = group.Bounds;
    group.Transform = new TranslateTransform(C - (b.Left + b.Width / 2), centreY - (b.Top + b.Height / 2));
    bounds = group.Bounds;
    return group;
}

var Red = Color.FromRgb(0xA9, 0x04, 0x32);      // "vişneye çalan koyuca tatlı bir kırmızı"
var GsYellow = Color.FromRgb(0xFD, 0xB9, 0x12); // "içinde turuncudan iz taşıyan tok bir sarı"
var palettes = new Dictionary<string, Pal>
{
    ["A"] = new(Bg, Red, GsYellow, Red, GsYellow, Red, GsYellow),
    ["B"] = new(Red, GsYellow, GsYellow, GsYellow, GsYellow, GsYellow, GsYellow),
    ["C"] = new(GsYellow, Red, Red, Red, Red, Red, Red),
};
Pal pal = palettes["B"];

// ---------- full icon (>= 48 px) ----------
bool fullBleed = false;
void DrawFull(DrawingContext dc, bool background)
{
    if (background) { if (fullBleed) dc.DrawRoundedRectangle(B(pal.Bg), null, new Rect(0, 0, 1024, 1024), 230, 230); else dc.DrawRoundedRectangle(B(pal.Bg), null, new Rect(40, 40, 944, 944), 210, 210); }
    double cy = 520, r = 330, t = 64;
    dc.DrawGeometry(B(pal.Left), null, Arc(C, cy, r, t, 101, 214));
    dc.DrawGeometry(B(pal.Right), null, Arc(C, cy, r, t, 79, -34));
    dc.DrawGeometry(B(pal.Bottom), null, Arc(C, cy, r, t, 232, 308));
    var letters = Letters("GKR", 255, cy - 6, 20, out var lb);
    var anvil = Anvil(C, 648, 300);
    var drop = Drop(C, 150, 352, 108);
    if (background) dc.DrawGeometry(null, new Pen(B(pal.Bg), 22) { LineJoin = PenLineJoin.Round }, drop);
    dc.DrawGeometry(B(pal.Anvil), null, anvil);
    dc.DrawGeometry(B(pal.Letters), null, letters);
    dc.DrawGeometry(B(pal.Drop), null, drop);
}

// ---------- small mark (<= 32 px): ring + flame + G ----------
void DrawSmall(DrawingContext dc, bool background)
{
    if (background) dc.DrawRoundedRectangle(B(pal.Bg), null, new Rect(0, 0, 1024, 1024), 190, 190);
    double cy = 540, r = 370, t = 120;
    dc.DrawGeometry(B(pal.Left), null, Arc(C, cy, r, t, 104, 222));
    dc.DrawGeometry(B(pal.Right), null, Arc(C, cy, r, t, 76, -42));
    dc.DrawGeometry(B(pal.Bottom), null, Arc(C, cy, r, t, 240, 300));
    dc.DrawGeometry(B(pal.Letters), null, Letters("G", 520, cy + 60, 0, out _));
    var drop = Drop(C, 70, 330, 150);
    dc.DrawGeometry(null, new Pen(B(pal.Bg), 36), drop);
    dc.DrawGeometry(B(pal.Drop), null, drop);
}

BitmapSource Render(Action<DrawingContext, bool> draw, int px, bool background)
{
    var v = new DrawingVisual();
    using (var dc = v.RenderOpen())
    {
        dc.PushTransform(new ScaleTransform(px / 1024.0, px / 1024.0));
        draw(dc, background);
        dc.Pop();
    }
    RenderOptions.SetEdgeMode(v, EdgeMode.Unspecified);
    var rtb = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32);
    rtb.Render(v);
    rtb.Freeze();
    return rtb;
}

void Save(BitmapSource b, string name)
{
    var enc = new PngBitmapEncoder();
    enc.Frames.Add(BitmapFrame.Create(b));
    using var fs = File.Create(Path.Combine(outDir, name));
    enc.Save(fs);
}

if (args.Length > 1 && args[1] == "assets")
{
    // GKRStudio/Assets: logo.png (1024 tile), app.ico (small mark at 16-32, full icon from 48), tray.png (small mark)
    pal = palettes["B"]; fullBleed = true;
    Save(Render(DrawFull, 1024, true), "logo.png");
    Save(Render(DrawSmall, 64, true), "tray.png");
    var entries = new List<(int Size, byte[] Png)>();
    foreach (int sz in new[] { 16, 20, 24, 32, 48, 64, 128, 256 })
    {
        var bmp = sz <= 32 ? Render(DrawSmall, sz, true) : Render(DrawFull, sz, true);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream(); enc.Save(ms); entries.Add((sz, ms.ToArray()));
    }
    using (var fs = File.Create(Path.Combine(outDir, "app.ico")))
    using (var bw = new BinaryWriter(fs))
    {
        bw.Write((ushort)0); bw.Write((ushort)1); bw.Write((ushort)entries.Count);
        int offset = 6 + 16 * entries.Count;
        foreach (var (sz, png) in entries)
        {
            bw.Write((byte)(sz >= 256 ? 0 : sz)); bw.Write((byte)(sz >= 256 ? 0 : sz)); bw.Write((byte)0); bw.Write((byte)0);
            bw.Write((ushort)1); bw.Write((ushort)32); bw.Write(png.Length); bw.Write(offset);
            offset += png.Length;
        }
        foreach (var (_, png) in entries) bw.Write(png);
    }
    Console.WriteLine("done");
    return;
}
foreach (var (key, p) in palettes)
{
    pal = p;
    Save(Render(DrawFull, 1024, true), $"gkr-forge-{key}-1024.png");
}
{
    int W = 1500, H = 640;
    var v = new DrawingVisual();
    using (var dc = v.RenderOpen())
    {
        dc.DrawRectangle(B(Color.FromRgb(0xEE, 0xEE, 0xEE)), null, new Rect(0, 0, W, H));
        dc.DrawRectangle(B(Color.FromRgb(0x2A, 0x2D, 0x34)), null, new Rect(0, 470, W, 170));
        void Img(BitmapSource b, double x, double y, double size) { var g = new DrawingGroup(); RenderOptions.SetBitmapScalingMode(g, BitmapScalingMode.NearestNeighbor); using (var c = g.Open()) c.DrawImage(b, new Rect(x, y, size, size)); dc.DrawDrawing(g); }
        void Label(string s, double x, double y, Color col) => dc.DrawText(new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI Semibold"), 22, B(col), 1.0), new Point(x, y));
        double x = 40;
        foreach (var (key, p) in palettes)
        {
            pal = p;
            Img(Render(DrawFull, 320, true), x, 40, 320);
            Label(key, x + 150, 372, Colors.Black);
            double xs = x; double y = 420;
            foreach (int s in new[] { 16, 24, 32 }) { Img(Render(DrawSmall, s, true), xs, y + 8, s); xs += s + 18; }
            foreach (int s in new[] { 48 }) { Img(Render(DrawFull, s, true), xs, y - 8, s); xs += s + 18; }
            xs = x; y = 510;
            foreach (int s in new[] { 16, 24, 32 }) { Img(Render(DrawSmall, s, true), xs, y + 30, s); xs += s + 18; }
            foreach (int s in new[] { 48, 64 }) { Img(Render(DrawFull, s, true), xs, y + 10, s); xs += s + 18; }
            x += 490;
        }
    }
    var rtb = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
    rtb.Render(v);
    Save(rtb, "preview-gs.png");
}
Console.WriteLine("done");

record Pal(Color Bg, Color Left, Color Right, Color Bottom, Color Letters, Color Anvil, Color Drop);
