using System.Globalization;
using System.Windows;
using System.Windows.Media;
using BrakeTrainer.Core.Telemetry;

namespace BrakeTrainer.App.Controls;

/// <summary>Trecho já percorrido pelo carro, pintado pelo desvio da pressão. Posições em metros na volta.</summary>
public readonly record struct ColorSegment(double StartM, double EndM, bool Good);

/// <summary>Estado da vista 2D. CarM e CarHeading são nulos quando o carro não está na pista.</summary>
public sealed record Track2DState(
    TrackReplay Track,
    double ZoneStartM,
    double ZoneEndM,
    double? CarM,
    double? CarHeading,
    IReadOnlyList<ColorSegment> Segments);

/// <summary>
/// Vista 2D simbólica da pista, de cima, com a câmera seguindo o carro. A faixa tem 2,5 carros de largura.
/// É desenhada em metros da pista e depois transformada para a tela, então vale para qualquer traçado importado.
/// Não é simulação física: o carro só anda ao longo do traçado.
/// </summary>
public sealed class TrackView2D : FrameworkElement
{
    public const double ViewRadiusM = 60;   // ~120 m visíveis: o carro fica legível
    public const double TrackWidthM = 4.5;   // 2,5 carros de ~1,8 m
    public const double CarWidthM = 1.8;
    public const double CarLengthM = 4.5;
    public const double LineWidthM = 0.9;
    private const double SampleStepM = 2.0;
    private const int SmoothHalfWindow = 3;

    private static readonly Brush BackgroundBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x0C, 0x0E, 0x11)));
    private static readonly Brush AsphaltBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x2A, 0x2F, 0x36)));
    private static readonly Brush ZoneBrush = Frozen(new SolidColorBrush(Color.FromArgb(0x66, 0x3B, 0x82, 0xF6)));
    private static readonly Brush GoodBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x39, 0xFF, 0x88)));
    private static readonly Brush BadBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0x5A, 0x5A)));
    private static readonly Brush CarBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xE5, 0xE7, 0xEB)));
    private static readonly Brush TextBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x8B, 0x94, 0xA3)));
    private static readonly Pen AsphaltPen = MakePen(AsphaltBrush, TrackWidthM);
    private static readonly Pen ZonePen = MakePen(ZoneBrush, TrackWidthM);
    private static readonly Pen GoodPen = MakePen(GoodBrush, LineWidthM);
    private static readonly Pen BadPen = MakePen(BadBrush, LineWidthM);

    private Track2DState? _state;
    private TrackReplay? _geomSource;
    private StreamGeometry? _trackGeom;

    public void SetData(Track2DState? state)
    {
        _state = state;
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

        dc.DrawRectangle(BackgroundBrush, null, new Rect(0, 0, w, h));
        if (_state is null)
        {
            DrawText(dc, "Escolha um treino importado de telemetria para ver a pista.", w, h);
            return;
        }

        TrackReplay track = _state.Track;
        double d = _state.CarM ?? (_state.ZoneStartM + _state.ZoneEndM) / 2;
        ReplaySample center = track.AtDistance(d);
        double scale = Math.Min(w, h) / (2 * ViewRadiusM);

        // Desenha em metros da pista; a matriz leva para a tela (y cresce para baixo, por isso o sinal negativo).
        var toScreen = new MatrixTransform(scale, 0, 0, -scale, w / 2 - center.X * scale, h / 2 + center.Y * scale);

        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        dc.PushTransform(toScreen);
        dc.DrawGeometry(null, AsphaltPen, TrackGeometry(track));
        dc.DrawGeometry(null, ZonePen, PathGeometry(track, _state.ZoneStartM, _state.ZoneEndM));
        foreach (ColorSegment seg in _state.Segments)
        {
            dc.DrawGeometry(null, seg.Good ? GoodPen : BadPen, PathGeometry(track, seg.StartM, seg.EndM));
        }

        if (_state.CarM is double carM && _state.CarHeading is double heading)
        {
            DrawCar(dc, track.AtDistance(carM), heading);
        }

        dc.Pop();
        dc.Pop();
    }

    /// <summary>Traçado suavizado para o desenho (o GPS é ruidoso). Cacheado enquanto a pista não muda.</summary>
    private StreamGeometry TrackGeometry(TrackReplay track)
    {
        if (_trackGeom is not null && ReferenceEquals(_geomSource, track))
        {
            return _trackGeom;
        }

        IReadOnlyList<ReplaySample> raw = track.Samples;
        var pts = new List<Point>(raw.Count);
        for (int i = 0; i < raw.Count; i++)
        {
            int a = Math.Max(0, i - SmoothHalfWindow);
            int b = Math.Min(raw.Count - 1, i + SmoothHalfWindow);
            double sx = 0;
            double sy = 0;
            for (int k = a; k <= b; k++)
            {
                sx += raw[k].X;
                sy += raw[k].Y;
            }

            int n = b - a + 1;
            pts.Add(new Point(sx / n, sy / n));
        }

        _geomSource = track;
        _trackGeom = Polyline(pts);
        return _trackGeom;
    }

    /// <summary>Trecho do traçado entre duas distâncias na volta (sem suavizar, para bater com a posição do carro).</summary>
    private static Geometry PathGeometry(TrackReplay track, double fromM, double toM)
    {
        if (toM <= fromM)
        {
            return Geometry.Empty;
        }

        var pts = new List<Point>();
        for (double d = fromM; d < toM; d += SampleStepM)
        {
            ReplaySample s = track.AtDistance(d);
            pts.Add(new Point(s.X, s.Y));
        }

        ReplaySample end = track.AtDistance(toM);
        pts.Add(new Point(end.X, end.Y));
        return Polyline(pts);
    }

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

    /// <summary>Retângulo do carro na direção do movimento (heading: radianos, 0 = norte, sentido horário).</summary>
    private static void DrawCar(DrawingContext dc, ReplaySample c, double heading)
    {
        double fx = Math.Sin(heading);
        double fy = Math.Cos(heading);
        double rx = Math.Cos(heading);
        double ry = -Math.Sin(heading);
        double hl = CarLengthM / 2;
        double hw = CarWidthM / 2;
        var nose = new Point(c.X + fx * hl, c.Y + fy * hl);
        var tail = new Point(c.X - fx * hl, c.Y - fy * hl);
        var corners = new[]
        {
            new Point(nose.X + rx * hw, nose.Y + ry * hw),
            new Point(nose.X - rx * hw, nose.Y - ry * hw),
            new Point(tail.X - rx * hw, tail.Y - ry * hw),
            new Point(tail.X + rx * hw, tail.Y + ry * hw),
        };

        var g = new StreamGeometry();
        using (StreamGeometryContext ctx = g.Open())
        {
            ctx.BeginFigure(corners[0], isFilled: true, isClosed: true);
            ctx.PolyLineTo(corners.Skip(1).ToList(), isStroked: true, isSmoothJoin: false);
        }

        g.Freeze();
        dc.DrawGeometry(CarBrush, null, g);
    }

    private void DrawText(DrawingContext dc, string text, double w, double h)
    {
        var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 13,
            TextBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        {
            MaxTextWidth = w,
        };
        dc.DrawText(ft, new Point(w / 2 - ft.Width / 2, h / 2 - ft.Height / 2));
    }

    private static Pen MakePen(Brush brush, double width) => Frozen(new Pen(brush, width)
    {
        StartLineCap = PenLineCap.Round,
        EndLineCap = PenLineCap.Round,
        LineJoin = PenLineJoin.Round,
    });

    private static T Frozen<T>(T f) where T : Freezable
    {
        f.Freeze();
        return f;
    }
}
