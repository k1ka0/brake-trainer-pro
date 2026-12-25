using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BrakeTrainer.Core.Telemetry;

namespace BrakeTrainer.App.Controls;

/// <summary>Estado do mapa: traçado da volta, zona de frenagem (metros na volta) e carro (nulo quando parado).</summary>
public sealed record TrackMapState(TrackReplay Track, double ZoneStartM, double ZoneEndM, ReplaySample? Car, double? CarHeading, IReadOnlyList<ColorSegment>? Segments = null, ReplaySample? PilotCar = null, double? PilotHeading = null);

/// <summary>
/// Mapa da pista acima do gráfico: traçado da volta em cinza, zona de frenagem em azul e o carro.
/// A câmera acompanha o carro; parado, centraliza na zona. Desenhado diretamente, sem biblioteca externa.
/// </summary>
public sealed class TrackMap : FrameworkElement
{
    private const double ViewRadiusM = 130;

    private static readonly Brush BackgroundBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x0C, 0x0E, 0x11)));
    private static readonly Pen TrackPen = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromRgb(0x4B, 0x55, 0x63))), 2));
    private static readonly Pen ZonePen = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6))), 4));
    private static readonly Brush CarBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x39, 0xFF, 0x88)));
    private static readonly Brush PilotBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6)));
    private static readonly Brush TextBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x8B, 0x94, 0xA3)));
    private static readonly Pen GoodTrailPen = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromRgb(0x39, 0xFF, 0x88))), 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
    private static readonly Pen BadTrailPen = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0x5A, 0x5A))), 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });

    private static readonly BitmapSource? UserSprite = LoadSprite("raceCarGreen_N.png");
    private static readonly BitmapSource? PilotSprite = LoadSprite("raceCarWhite_N.png");

    private static BitmapSource? LoadSprite(string file)
    {
        try
        {
            var img = new BitmapImage(new Uri($"pack://application:,,,/Assets/cars/{file}"));
            img.Freeze();
            return img;
        }
        catch (Exception)
        {
            return null; // sem sprite, o mapa desenha o triângulo
        }
    }

    private TrackMapState? _state;

    public void SetData(TrackMapState? state)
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
            DrawText(dc, "Escolha um treino importado de telemetria para ver a pista.", new Point(w / 2, h / 2), w, center: true);
            return;
        }

        // Recorta tudo na área do mapa: o traçado inteiro pode sair do quadro.
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));

        TrackReplay track = _state.Track;
        // Mesmo referencial da vista em perspectiva: a frente do carro fica para cima e o centro é o carro.
        // Sem carro, usa o ponto 40 m antes da zona, que é onde a perspectiva começa.
        double refM = _state.ZoneStartM - 40;
        ReplaySample center = _state.Car ?? track.AtDistance(refM);
        double dirRad = _state.CarHeading ?? track.HeadingAtDistance(refM);
        double fx = Math.Sin(dirRad);
        double fy = Math.Cos(dirRad);
        double rx = fy;   // direita do carro
        double ry = -fx;
        double scale = Math.Min(w, h) / (2 * ViewRadiusM);

        Point ToScreen(double x, double y)
        {
            double dx = x - center.X;
            double dy = y - center.Y;
            return new(w / 2 + (dx * rx + dy * ry) * scale, h / 2 - (dx * fx + dy * fy) * scale);
        }

        DrawPolyline(dc, track.Samples.Select(s => ToScreen(s.X, s.Y)).ToList(), TrackPen);

        var zone = track.Samples
            .Where(s => s.D >= _state.ZoneStartM && s.D <= _state.ZoneEndM)
            .Select(s => ToScreen(s.X, s.Y))
            .ToList();
        DrawPolyline(dc, zone, ZonePen);

        // Rastro do carro: verde dentro da tolerância, vermelho fora. Fica no mapa porque a vista em perspectiva não mostra o que já passou.
        foreach (ColorSegment seg in _state.Segments ?? Array.Empty<ColorSegment>())
        {
            var trail = new List<Point>();
            for (double d = seg.StartM; d <= seg.EndM; d += 2)
            {
                ReplaySample p = track.AtDistance(d);
                trail.Add(ToScreen(p.X, p.Y));
            }

            ReplaySample e = track.AtDistance(seg.EndM);
            trail.Add(ToScreen(e.X, e.Y));
            DrawPolyline(dc, trail, seg.Good ? GoodTrailPen : BadTrailPen);
        }

        if (_state.Car is not null && _state.CarHeading is double heading)
        {
            DrawMarker(dc, new Point(w / 2, h / 2), 0, UserSprite, CarBrush); // com o mapa girado, o carro sempre aponta para cima
            // Piloto de referência (replay da tentativa): a direção é relativa à do seu carro
            if (_state.PilotCar is not null && _state.PilotHeading is double ph)
            {
                DrawMarker(dc, ToScreen(_state.PilotCar.X, _state.PilotCar.Y), ph - heading, PilotSprite, PilotBrush);
            }
        }

        DrawText(dc, $"Zona de frenagem: {_state.ZoneEndM - _state.ZoneStartM:0} m", new Point(10, 8), w, center: false);
        dc.Pop();
    }

    private static void DrawPolyline(DrawingContext dc, IReadOnlyList<Point> pts, Pen pen)
    {
        if (pts.Count < 2)
        {
            return;
        }

        var geometry = new StreamGeometry();
        using (StreamGeometryContext ctx = geometry.Open())
        {
            ctx.BeginFigure(pts[0], isFilled: false, isClosed: false);
            ctx.PolyLineTo(pts.Skip(1).ToList(), isStroked: true, isSmoothJoin: false);
        }

        geometry.Freeze();
        dc.DrawGeometry(null, pen, geometry);
    }

    /// <summary>Sprite do carro girado na direção do movimento; sem sprite, o triângulo.</summary>
    private static void DrawMarker(DrawingContext dc, Point c, double angleRad, BitmapSource? sprite, Brush brush)
    {
        if (sprite is null)
        {
            DrawCar(dc, c, angleRad, brush);
            return;
        }

        const double heightPx = 30;
        double width = heightPx * sprite.PixelWidth / sprite.PixelHeight;
        var rect = new Rect(c.X - width / 2, c.Y - heightPx / 2, width, heightPx);
        dc.PushTransform(new RotateTransform(angleRad * 180.0 / Math.PI, c.X, c.Y));
        dc.DrawImage(sprite, rect);
        dc.Pop();
    }

    /// <summary>Triângulo apontando na direção do movimento (heading: radianos, 0 = norte, sentido horário).</summary>
    private static void DrawCar(DrawingContext dc, Point c, double heading, Brush? brush = null)
    {
        double dx = Math.Sin(heading);
        double dy = -Math.Cos(heading); // a tela cresce para baixo
        var tip = new Point(c.X + dx * 12, c.Y + dy * 12);
        var left = new Point(c.X - dx * 7 - dy * 6, c.Y - dy * 7 + dx * 6);
        var right = new Point(c.X - dx * 7 + dy * 6, c.Y - dy * 7 - dx * 6);

        var geometry = new StreamGeometry();
        using (StreamGeometryContext ctx = geometry.Open())
        {
            ctx.BeginFigure(tip, isFilled: true, isClosed: true);
            ctx.LineTo(left, isStroked: true, isSmoothJoin: false);
            ctx.LineTo(right, isStroked: true, isSmoothJoin: false);
        }

        geometry.Freeze();
        dc.DrawGeometry(brush ?? CarBrush, null, geometry);
    }

    private void DrawText(DrawingContext dc, string text, Point anchor, double maxWidth, bool center)
    {
        var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 13,
            TextBrush, VisualTreeHelper.GetDpi(this).PixelsPerDip)
        {
            MaxTextWidth = maxWidth,
        };
        Point origin = center ? new Point(anchor.X - ft.Width / 2, anchor.Y - ft.Height / 2) : anchor;
        dc.DrawText(ft, origin);
    }

    private static T Frozen<T>(T f) where T : Freezable
    {
        f.Freeze();
        return f;
    }
}
