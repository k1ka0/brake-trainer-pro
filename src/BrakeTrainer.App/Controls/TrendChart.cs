using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BrakeTrainer.App.Controls;

/// <summary>Notas de um exercício em ordem de tempo e um resumo textual.</summary>
public sealed record TrendSnapshot(IReadOnlyList<double> Scores, string Summary);

/// <summary>
/// Gráfico de evolução: nota de cada tentativa (0 a 100) e a média móvel das últimas 3.
/// </summary>
public sealed class TrendChart : FrameworkElement
{
    public static readonly DependencyProperty SnapshotProperty = DependencyProperty.Register(
        nameof(Snapshot), typeof(TrendSnapshot), typeof(TrendChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private const double Left = 40;
    private const double Right = 12;
    private const double Top = 10;
    private const double Bottom = 22;

    private static readonly Brush BackgroundBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x0C, 0x0E, 0x11)));
    private static readonly Brush GridBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x2A, 0x2F, 0x37)));
    private static readonly Brush TextBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x8B, 0x94, 0xA3)));
    private static readonly Brush DotBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x9A, 0xA3, 0xAE)));
    private static readonly Brush AvgBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x39, 0xFF, 0x88)));
    private static readonly Pen LinePen = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromRgb(0x5A, 0x62, 0x6E))), 1.5));
    private static readonly Pen AvgPen = Frozen(new Pen(AvgBrush, 2.5));

    public TrendSnapshot? Snapshot
    {
        get => (TrendSnapshot?)GetValue(SnapshotProperty);
        set => SetValue(SnapshotProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 0 || h <= 0)
        {
            return;
        }

        dc.DrawRectangle(BackgroundBrush, null, new Rect(0, 0, w, h));
        var plot = new Rect(Left, Top, Math.Max(1, w - Left - Right), Math.Max(1, h - Top - Bottom));
        for (int v = 0; v <= 100; v += 25)
        {
            double y = plot.Bottom - v / 100.0 * plot.Height;
            dc.DrawLine(new Pen(GridBrush, 1), new Point(plot.Left, y), new Point(plot.Right, y));
            DrawText(dc, $"{v}", new Point(plot.Left - 6, y), TextBrush, right: true, vcenter: true);
        }

        IReadOnlyList<double>? scores = Snapshot?.Scores;
        if (scores is null || scores.Count == 0)
        {
            DrawText(dc, "Sem tentativas para esta curva ainda.", new Point(plot.Left + plot.Width / 2, plot.Top + plot.Height / 2), TextBrush, center: true);
            return;
        }

        var pts = new List<Point>(scores.Count);
        for (int i = 0; i < scores.Count; i++)
        {
            pts.Add(new Point(X(plot, i, scores.Count), Y(plot, scores[i])));
        }

        if (pts.Count > 1)
        {
            dc.DrawGeometry(null, LinePen, Polyline(pts));
        }

        for (int i = 0; i < scores.Count; i++)
        {
            dc.DrawEllipse(DotBrush, null, pts[i], 3.5, 3.5);
        }

        var avg = new List<Point>();
        for (int i = 0; i < scores.Count; i++)
        {
            int from = Math.Max(0, i - 2);
            double m = scores.Skip(from).Take(i - from + 1).Average();
            avg.Add(new Point(X(plot, i, scores.Count), Y(plot, m)));
        }

        if (avg.Count > 1)
        {
            dc.DrawGeometry(null, AvgPen, Polyline(avg));
        }

        DrawText(dc, $"{scores.Count} tentativa(s)", new Point(plot.Right, plot.Bottom + 4), TextBrush, right: true);
    }

    private static double X(Rect plot, int i, int n) => n <= 1 ? plot.Left + plot.Width / 2 : plot.Left + plot.Width * i / (n - 1);

    private static double Y(Rect plot, double score) => plot.Bottom - Math.Clamp(score, 0, 100) / 100.0 * plot.Height;

    private static StreamGeometry Polyline(IReadOnlyList<Point> pts)
    {
        var g = new StreamGeometry();
        using (StreamGeometryContext ctx = g.Open())
        {
            ctx.BeginFigure(pts[0], isFilled: false, isClosed: false);
            ctx.PolyLineTo(pts.Skip(1).ToList(), isStroked: true, isSmoothJoin: false);
        }

        g.Freeze();
        return g;
    }

    private void DrawText(DrawingContext dc, string text, Point at, Brush brush, bool right = false, bool vcenter = false, bool center = false)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            11, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        double x = at.X;
        double y = at.Y;
        if (right) x -= ft.Width;
        if (vcenter) y -= ft.Height / 2;
        if (center) { x -= ft.Width / 2; y -= ft.Height / 2; }
        dc.DrawText(ft, new Point(x, y));
    }

    private static T Frozen<T>(T f) where T : Freezable
    {
        f.Freeze();
        return f;
    }
}
