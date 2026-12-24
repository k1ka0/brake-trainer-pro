using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BrakeTrainer.App.Controls;

/// <summary>Dados prontos para desenhar: X em segundos, Y em percentual 0..100.</summary>
public sealed record ChartSnapshot(
    double Duration,
    double Tolerance,
    IReadOnlyList<Point> Reference,
    IReadOnlyList<Point> User,
    IReadOnlyList<Point> Errors,
    IReadOnlyList<Point>? Ghost = null,
    bool ReferenceHidden = false,
    IReadOnlyList<IReadOnlyList<Point>>? Overlays = null,
    double? Cursor = null,
    double? MarkStart = null,
    double? MarkEnd = null);

/// <summary>
/// Gráfico de frenagem desenhado diretamente (sem biblioteca externa).
/// Mostra a curva de referência (azul), a faixa de tolerância, a pressão real (verde)
/// e os pontos fora da tolerância (vermelho).
/// </summary>
public sealed class BrakeChart : FrameworkElement
{
    private static readonly Pen MarkerPen = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromArgb(0xAA, 0xFF, 0xFF, 0xFF))), 1)
    {
        DashStyle = new DashStyle(new double[] { 4, 4 }, 0),
    });
    private static readonly Pen CursorPen = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromRgb(0xF5, 0xF5, 0xF5))), 2));

    private const double Left = 48;
    private const double Right = 14;
    private const double Top = 12;
    private const double Bottom = 26;

    private static readonly Brush GridBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x2A, 0x2F, 0x37)));
    private static readonly Brush AxisTextBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x9A, 0xA3, 0xAE)));
    private static readonly Brush BandBrush = Frozen(new SolidColorBrush(Color.FromArgb(0x33, 0x3B, 0x82, 0xF6)));
    private static readonly Brush ErrorBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0x4D, 0x4D)));
    private static readonly Pen GridPen = Frozen(new Pen(GridBrush, 1));
    private static readonly Pen FramePen = Frozen(new Pen(GridBrush, 1));
    private static readonly Pen ReferencePen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6)), 2.2));
    private static readonly Pen GhostPen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0xB0, 0xE5, 0xE7, 0xEB)), 1.6)
    {
        DashStyle = new DashStyle(new double[] { 4, 4 }, 0),
    });
    private static readonly Pen OverlayPen = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(0x59, 0x7D, 0xD3, 0xFC)), 1));
    private static readonly Pen UserPen = Frozen(new Pen(new SolidColorBrush(Color.FromRgb(0x39, 0xFF, 0x88)), 2));

    private ChartSnapshot? _data;

    public void SetData(ChartSnapshot? data)
    {
        _data = data;
        InvalidateVisual();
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

        var plot = new Rect(Left, Top, Math.Max(1, w - Left - Right), Math.Max(1, h - Top - Bottom));
        double duration = _data is { Duration: > 0 } d ? d.Duration : 5;

        Point ToScreen(double t, double pct) =>
            new(plot.Left + t / duration * plot.Width, plot.Top + (1 - pct / 100.0) * plot.Height);

        DrawGrid(dc, plot, duration);

        if (_data is null)
        {
            DrawText(dc, "Inicie um treino para ver a curva", new Point(plot.Left + plot.Width / 2, plot.Top + plot.Height / 2), AxisTextBrush, center: true);
            return;
        }

        // Modo memória: sem referência nem linha do piloto, só a indicação
        if (_data.ReferenceHidden)
        {
            DrawText(dc, "Modo memória: reproduza a curva de memória", new Point(plot.Left + plot.Width / 2, plot.Top + plot.Height / 2), AxisTextBrush, center: true);
            return;
        }

        // Tudo abaixo é recortado na área do gráfico: a gravação pode passar do fim da curva
        dc.PushClip(new RectangleGeometry(plot));

        // Faixa de tolerância ao redor da referência
        var upper = _data.Reference.Select(p => ToScreen(p.X, Math.Min(100, p.Y + _data.Tolerance))).ToList();
        var lower = _data.Reference.Select(p => ToScreen(p.X, Math.Max(0, p.Y - _data.Tolerance))).ToList();
        if (upper.Count > 1)
        {
            var band = new StreamGeometry();
            using (var ctx = band.Open())
            {
                ctx.BeginFigure(upper[0], isFilled: true, isClosed: true);
                ctx.PolyLineTo(upper.Skip(1).ToList(), isStroked: false, isSmoothJoin: false);
                var back = lower.AsEnumerable().Reverse().ToList();
                ctx.PolyLineTo(back, isStroked: false, isSmoothJoin: false);
            }

            band.Freeze();
            dc.DrawGeometry(BandBrush, null, band);
        }

        // Consistência: as tentativas da sessão, sobrepostas e discretas
        if (_data.Overlays is { } overlays)
        {
            foreach (var line in overlays)
            {
                if (line.Count > 1) DrawPolyline(dc, line.Select(p => ToScreen(p.X, p.Y)).ToList(), OverlayPen);
            }
        }

        // Fantasma: sua melhor tentativa anterior, tracejada e discreta
        if (_data.Ghost is { Count: > 1 } ghost)
        {
            DrawPolyline(dc, ghost.Select(p => ToScreen(p.X, p.Y)).ToList(), GhostPen);
        }

        // Curva de referência
        DrawPolyline(dc, _data.Reference.Select(p => ToScreen(p.X, p.Y)).ToList(), ReferencePen);

        // Pressão real
        DrawPolyline(dc, _data.User.Select(p => ToScreen(p.X, p.Y)).ToList(), UserPen);

        // Pontos fora da tolerância
        foreach (Point e in _data.Errors)
        {
            dc.DrawEllipse(ErrorBrush, null, ToScreen(e.X, e.Y), 2.6, 2.6);
        }

        // Marcas de início e fim da frenagem da referência, e a barra de tempo que anda com a tentativa
        if (_data.MarkStart is double ms) DrawMarker(dc, plot, ms, duration, "frear");
        if (_data.MarkEnd is double me) DrawMarker(dc, plot, me, duration, "soltar");
        if (_data.Cursor is double cur)
        {
            double x = plot.Left + Math.Clamp(cur / duration, 0, 1) * plot.Width;
            dc.DrawLine(CursorPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
        }

        dc.Pop();
        dc.DrawRectangle(null, FramePen, plot);
    }

    private void DrawMarker(DrawingContext dc, Rect plot, double t, double duration, string label)
    {
        double x = plot.Left + Math.Clamp(t / duration, 0, 1) * plot.Width;
        dc.DrawLine(MarkerPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
        DrawText(dc, label, new Point(x + 3, plot.Top + 2), AxisTextBrush);
    }

    private void DrawGrid(DrawingContext dc, Rect plot, double duration)
    {
        for (int pct = 0; pct <= 100; pct += 20)
        {
            double y = plot.Top + (1 - pct / 100.0) * plot.Height;
            dc.DrawLine(GridPen, new Point(plot.Left, y), new Point(plot.Right, y));
            DrawText(dc, $"{pct}%", new Point(plot.Left - 6, y), AxisTextBrush, rightAlign: true, vcenter: true);
        }

        double step = duration <= 6 ? 1 : duration <= 15 ? 2 : 5;
        for (double t = 0; t <= duration + 1e-9; t += step)
        {
            double x = plot.Left + t / duration * plot.Width;
            dc.DrawLine(GridPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
            DrawText(dc, $"{t:0}s", new Point(x, plot.Bottom + 4), AxisTextBrush, center: true);
        }
    }

    private static void DrawPolyline(DrawingContext dc, List<Point> points, Pen pen)
    {
        if (points.Count < 2)
        {
            return;
        }

        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(points[0], isFilled: false, isClosed: false);
            ctx.PolyLineTo(points.Skip(1).ToList(), isStroked: true, isSmoothJoin: false);
        }

        g.Freeze();
        dc.DrawGeometry(null, pen, g);
    }

    private void DrawText(DrawingContext dc, string text, Point anchor, Brush brush,
        bool rightAlign = false, bool vcenter = false, bool center = false)
    {
        var ft = new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            11,
            brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);

        double x = anchor.X;
        double y = anchor.Y;
        if (rightAlign) x -= ft.Width;
        if (center) x -= ft.Width / 2;
        if (vcenter) y -= ft.Height / 2;
        dc.DrawText(ft, new Point(x, y));
    }

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
