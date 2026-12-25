using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BrakeTrainer.Core.Telemetry;

namespace BrakeTrainer.App.Controls;

/// <summary>Trecho já percorrido pelo carro, pintado pelo desvio da pressão. Posições em metros na volta.</summary>
public readonly record struct ColorSegment(double StartM, double EndM, bool Good);

/// <summary>Estado da vista da pista. CarM é nulo quando o carro ainda não está na pista.</summary>
public sealed record Track2DState(
    TrackReplay Track,
    double ZoneStartM,
    double ZoneEndM,
    double? CarM,
    double? CarHeading,
    IReadOnlyList<ColorSegment> Segments);

/// <summary>
/// Vista em perspectiva atrás do carro, no estilo de corrida: céu, grama, faixa de asfalto com zebras e o carro de trás.
/// A pista é projetada a partir do traçado importado, então vale para qualquer pista.
/// Símbolo, não física: a faixa tem 2,5 carros de largura e o carro só anda ao longo do traçado.
/// </summary>
public sealed class TrackView2D : FrameworkElement
{
    public const double CameraBackM = 7;      // câmera atrás do carro
    public const double CameraHeightM = 2.2;  // altura da câmera
    public const double ViewAheadM = 220;     // até onde a pista é desenhada
    public const double ViewBehindM = 12;     // um pouco atrás do carro, para não aparecer um buraco
    public const double HalfWidthM = 2.25;    // faixa de 4,5 m (2,5 carros)
    public const double CarWidthM = 1.8;      // largura de um carro (a faixa tem 2,5 carros)
    public const double KerbM = 0.9;          // largura da zebra
    public const double StepM = 2.0;          // espaçamento dos segmentos da pista
    public const double HorizonFrac = 0.40;   // posição do horizonte na altura da vista
    public const double FocalFrac = 0.9;      // distância focal relativa à largura
    private const int SmoothHalfWindow = 3;

    private static readonly Brush SkyBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x5E, 0xA8, 0xE0)));
    private static readonly Brush GrassBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x4E, 0x9A, 0x3A)));
    private static readonly Brush AsphaltBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x5A, 0x5F, 0x66)));
    private static readonly Brush KerbRedBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xD4, 0x2A, 0x2A)));
    private static readonly Brush KerbWhiteBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2)));
    private static readonly Brush ZoneBrush = Frozen(new SolidColorBrush(Color.FromArgb(0xAA, 0x3B, 0x82, 0xF6)));
    private static readonly Brush GoodBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x39, 0xFF, 0x88)));
    private static readonly Brush BadBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0x5A, 0x5A)));
    private static readonly Brush CarBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xD9, 0x2B, 0x2B)));
    private static readonly Brush CarDarkBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x1B, 0x1E, 0x23)));
    private static readonly Brush TyreBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x12, 0x13, 0x16)));
    private static readonly Brush RimBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x9A, 0xA1, 0xAB)));
    private static readonly Brush StripeBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xF5, 0xF5, 0xF5)));
    private static readonly Brush HelmetBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x2B, 0x2F, 0x38)));
    private static readonly Brush ShadowBrush = Frozen(new SolidColorBrush(Color.FromArgb(0x66, 0x00, 0x00, 0x00)));
    private static readonly Brush TextBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x8B, 0x94, 0xA3)));
    private static readonly Pen ZonePen = MakePen(ZoneBrush, 4);
    private static readonly Pen GoodPen = MakePen(GoodBrush, 3);
    private static readonly Pen BadPen = MakePen(BadBrush, 3);

    private Track2DState? _state;

    // Traçado suavizado para o desenho (o GPS é ruidoso). Recalculado só quando a pista muda.
    private TrackReplay? _src;
    private double[] _d = Array.Empty<double>();
    private double[] _x = Array.Empty<double>();
    private double[] _y = Array.Empty<double>();
    private double _lap = 1;

    private readonly record struct Cam(double X, double Y, double Fx, double Fy, double Rx, double Ry, double W, double H, double Horizon);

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

        double horizon = h * HorizonFrac;
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
        dc.DrawRectangle(SkyBrush, null, new Rect(0, 0, w, horizon));
        dc.DrawRectangle(GrassBrush, null, new Rect(0, horizon, w, h - horizon));

        if (_state is null)
        {
            DrawText(dc, "Escolha um treino importado de telemetria para ver a pista.", w, h);
            dc.Pop();
            return;
        }

        EnsureSmooth(_state.Track);
        double carM = _state.CarM ?? (_state.ZoneStartM - 40);
        (double cx, double cy) = At(carM);
        (double ax, double ay) = At(carM + 2);
        (double bx, double by) = At(carM - 2);
        double tx = ax - bx;
        double ty = ay - by;
        double len = Math.Sqrt(tx * tx + ty * ty);
        if (len < 1e-6)
        {
            dc.Pop();
            return;
        }

        double fx = tx / len;
        double fy = ty / len;
        var cam = new Cam(cx - fx * CameraBackM, cy - fy * CameraBackM, fx, fy, fy, -fx, w, h, horizon);

        DrawRoad(dc, carM, cam);
        DrawSegments(dc, carM, cam);
        if (_state.CarM is not null)
        {
            DrawCar(dc, w, h);
        }

        dc.Pop();
    }

    /// <summary>Asfalto e zebras, do mais longe para o mais perto.</summary>
    private void DrawRoad(DrawingContext dc, double carM, Cam cam)
    {
        var asphalt = new List<Point[]>();
        var red = new List<Point[]>();
        var white = new List<Point[]>();
        double start = carM - ViewBehindM;
        int n = (int)((ViewBehindM + ViewAheadM) / StepM);

        for (int k = n - 1; k >= 0; k--)
        {
            (double px, double py) = At(start + k * StepM);
            (double qx, double qy) = At(start + (k + 1) * StepM);
            double tx = qx - px;
            double ty = qy - py;
            double len = Math.Sqrt(tx * tx + ty * ty);
            if (len < 1e-6)
            {
                continue;
            }

            // direita da pista neste segmento, mesma convenção do carro: (ty, -tx)
            double rx = ty / len;
            double ry = -tx / len;
            double e = HalfWidthM;
            double k2 = HalfWidthM + KerbM;

            var pts = new[]
            {
                new Point(px - rx * e, py - ry * e), new Point(px + rx * e, py + ry * e),
                new Point(qx + rx * e, qy + ry * e), new Point(qx - rx * e, qy - ry * e),
                new Point(px - rx * k2, py - ry * k2), new Point(px - rx * e, py - ry * e),
                new Point(qx - rx * e, qy - ry * e), new Point(qx - rx * k2, qy - ry * k2),
                new Point(px + rx * e, py + ry * e), new Point(px + rx * k2, py + ry * k2),
                new Point(qx + rx * k2, qy + ry * k2), new Point(qx + rx * e, qy + ry * e),
            };

            if (!TryProjectAll(pts, cam, out Point[] s))
            {
                continue;
            }

            asphalt.Add(new[] { s[0], s[1], s[2], s[3] });
            var kerbColor = (k % 2 == 0) ? red : white;
            kerbColor.Add(new[] { s[4], s[5], s[6], s[7] });
            kerbColor.Add(new[] { s[8], s[9], s[10], s[11] });
        }

        FillQuads(dc, asphalt, AsphaltBrush);
        FillQuads(dc, red, KerbRedBrush);
        FillQuads(dc, white, KerbWhiteBrush);
    }

    /// <summary>Zona de frenagem e o trecho já percorrido, pintados no centro da pista.</summary>
    private void DrawSegments(DrawingContext dc, double carM, Cam cam)
    {
        double lo = carM - ViewBehindM;
        double hi = carM + ViewAheadM;
        DrawCenterLine(dc, _state!.ZoneStartM, _state.ZoneEndM, lo, hi, cam, ZonePen);
        foreach (ColorSegment seg in _state.Segments)
        {
            DrawCenterLine(dc, seg.StartM, seg.EndM, lo, hi, cam, seg.Good ? GoodPen : BadPen);
        }
    }

    private void DrawCenterLine(DrawingContext dc, double fromM, double toM, double lo, double hi, Cam cam, Pen pen)
    {
        double a = Math.Max(fromM, lo);
        double b = Math.Min(toM, hi);
        if (b <= a)
        {
            return;
        }

        var pts = new List<Point>();
        for (double d = a; d <= b; d += StepM)
        {
            (double x, double y) = At(d);
            if (Project(x, y, cam, out Point s, out _))
            {
                pts.Add(s);
            }
        }

        if (pts.Count < 2)
        {
            return;
        }

        var g = new StreamGeometry();
        using (StreamGeometryContext ctx = g.Open())
        {
            ctx.BeginFigure(pts[0], isFilled: false, isClosed: false);
            ctx.PolyLineTo(pts.Skip(1).ToList(), isStroked: true, isSmoothJoin: false);
        }

        g.Freeze();
        dc.DrawGeometry(null, pen, g);
    }

    private static void FillQuads(DrawingContext dc, List<Point[]> quads, Brush brush)
    {
        if (quads.Count == 0)
        {
            return;
        }

        var g = new StreamGeometry();
        using (StreamGeometryContext ctx = g.Open())
        {
            foreach (Point[] q in quads)
            {
                ctx.BeginFigure(q[0], isFilled: true, isClosed: true);
                ctx.LineTo(q[1], isStroked: true, isSmoothJoin: false);
                ctx.LineTo(q[2], isStroked: true, isSmoothJoin: false);
                ctx.LineTo(q[3], isStroked: true, isSmoothJoin: false);
            }
        }

        g.Freeze();
        dc.DrawGeometry(brush, null, g);
    }

    /// <summary>
    /// Carro de corrida visto de trás, no centro inferior da vista: pneus traseiros, asa com placas laterais,
    /// carroceria afunilada com listra central, capacete e uma sombra embaixo.
    /// </summary>
    private static void DrawCar(DrawingContext dc, double w, double h)
    {
        double sc = Math.Clamp(h / 220, 0.6, 1.6);
        double cx = w / 2;
        double bottom = h - 3 * sc;

        // Sprite do carro visto de trás (renderizado offline do modelo da Kenney, CC0). Sem ele, o desenho abaixo.
        if (CarSprite is not null)
        {
            // Tamanho pela pista na linha onde o carro toca o chão. Pela projeção, a faixa nessa linha tem
            // 2 × HalfWidthM × (ground − horizonte) / CameraHeightM pixels; o carro (1,8 m) ocupa CarWidthM / (2 × HalfWidthM) disso.
            double horizon = h * HorizonFrac;
            double ground = h - 2 * sc;
            double carW = (ground - horizon) * CarWidthM / CameraHeightM;
            double carH = carW * CarSprite.PixelHeight / CarSprite.PixelWidth;
            dc.DrawEllipse(ShadowBrush, null, new Point(cx, ground), carW * 0.46, 4 * sc);
            dc.DrawImage(CarSprite, new Rect(cx - carW / 2, ground - carH, carW, carH));
            return;
        }

        // sombra no chão
        dc.DrawEllipse(ShadowBrush, null, new Point(cx, bottom - 4 * sc), 30 * sc, 5 * sc);

        // pneus traseiros (largos, com aro cinza)
        DrawTyre(dc, cx - 25 * sc, bottom - 30 * sc, sc);
        DrawTyre(dc, cx + 17 * sc, bottom - 30 * sc, sc);

        // difusor embaixo da carroceria
        dc.DrawRectangle(CarDarkBrush, null, new Rect(cx - 15 * sc, bottom - 12 * sc, 30 * sc, 4 * sc));

        // carroceria afunilada, mais larga embaixo
        var body = new StreamGeometry();
        using (StreamGeometryContext ctx = body.Open())
        {
            ctx.BeginFigure(new Point(cx - 14 * sc, bottom - 9 * sc), isFilled: true, isClosed: true);
            ctx.LineTo(new Point(cx + 14 * sc, bottom - 9 * sc), isStroked: true, isSmoothJoin: false);
            ctx.LineTo(new Point(cx + 10 * sc, bottom - 26 * sc), isStroked: true, isSmoothJoin: false);
            ctx.LineTo(new Point(cx + 7 * sc, bottom - 36 * sc), isStroked: true, isSmoothJoin: false);
            ctx.LineTo(new Point(cx - 7 * sc, bottom - 36 * sc), isStroked: true, isSmoothJoin: false);
            ctx.LineTo(new Point(cx - 10 * sc, bottom - 26 * sc), isStroked: true, isSmoothJoin: false);
        }

        body.Freeze();
        dc.DrawGeometry(CarBrush, null, body);

        // listra central branca
        dc.DrawRectangle(StripeBrush, null, new Rect(cx - 1.5 * sc, bottom - 35 * sc, 3 * sc, 22 * sc));

        // capacete
        dc.DrawEllipse(HelmetBrush, null, new Point(cx, bottom - 30 * sc), 4.5 * sc, 4.5 * sc);
        dc.DrawEllipse(StripeBrush, null, new Point(cx - 1.2 * sc, bottom - 31.5 * sc), 1.2 * sc, 1.2 * sc);

        // asa traseira com placas laterais
        dc.DrawRectangle(CarDarkBrush, null, new Rect(cx - 22 * sc, bottom - 42 * sc, 44 * sc, 4 * sc));
        dc.DrawRectangle(CarDarkBrush, null, new Rect(cx - 23.5 * sc, bottom - 48 * sc, 2.5 * sc, 11 * sc));
        dc.DrawRectangle(CarDarkBrush, null, new Rect(cx + 21 * sc, bottom - 48 * sc, 2.5 * sc, 11 * sc));
    }

    private static void DrawTyre(DrawingContext dc, double x, double y, double sc)
    {
        dc.DrawRoundedRectangle(TyreBrush, null, new Rect(x, y, 9 * sc, 22 * sc), 2.5 * sc, 2.5 * sc);
        dc.DrawRectangle(RimBrush, null, new Rect(x + 3 * sc, y + 5 * sc, 3 * sc, 12 * sc));
    }

    private static readonly BitmapSource? CarSprite = LoadSprite("raceCarGreen_rear.png");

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
            return null;
        }
    }

    private (double X, double Y) At(double d)
    {
        double L = _lap > 0 ? _lap : 1;
        d %= L;
        if (d < 0)
        {
            d += L;
        }

        int n = _d.Length;
        if (n == 0)
        {
            return (0, 0);
        }

        if (d <= _d[0]) return (_x[0], _y[0]);
        if (d >= _d[n - 1]) return (_x[n - 1], _y[n - 1]);

        int lo = 0;
        int hi = n - 1;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            if (_d[mid] <= d) lo = mid; else hi = mid;
        }

        double span = _d[hi] - _d[lo];
        double f = span <= 0 ? 0 : (d - _d[lo]) / span;
        return (_x[lo] + (_x[hi] - _x[lo]) * f, _y[lo] + (_y[hi] - _y[lo]) * f);
    }

    private void EnsureSmooth(TrackReplay track)
    {
        if (ReferenceEquals(_src, track))
        {
            return;
        }

        IReadOnlyList<ReplaySample> raw = track.Samples;
        int n = raw.Count;
        _d = new double[n];
        _x = new double[n];
        _y = new double[n];
        for (int i = 0; i < n; i++)
        {
            int a = Math.Max(0, i - SmoothHalfWindow);
            int b = Math.Min(n - 1, i + SmoothHalfWindow);
            double sx = 0;
            double sy = 0;
            for (int k = a; k <= b; k++)
            {
                sx += raw[k].X;
                sy += raw[k].Y;
            }

            int c = b - a + 1;
            _d[i] = raw[i].D;
            _x[i] = sx / c;
            _y[i] = sy / c;
        }

        _lap = track.LapLengthM;
        _src = track;
    }

    /// <summary>Projeta um ponto do chão na tela. Falso quando o ponto está atrás da câmera.</summary>
    private static bool Project(double px, double py, Cam cam, out Point s, out double z)
    {
        double dx = px - cam.X;
        double dy = py - cam.Y;
        z = dx * cam.Fx + dy * cam.Fy;
        double x = dx * cam.Rx + dy * cam.Ry;
        s = default;
        if (z < 0.5)
        {
            return false;
        }

        double f = cam.W * FocalFrac;
        s = new Point(cam.W / 2 + f * x / z, cam.Horizon + f * CameraHeightM / z);
        return true;
    }

    private static bool TryProjectAll(Point[] world, Cam cam, out Point[] screen)
    {
        screen = new Point[world.Length];
        for (int i = 0; i < world.Length; i++)
        {
            if (!Project(world[i].X, world[i].Y, cam, out screen[i], out _))
            {
                return false;
            }
        }

        return true;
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
