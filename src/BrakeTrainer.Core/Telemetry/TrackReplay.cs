using System.Text.Json;
using System.Text.Json.Serialization;

namespace BrakeTrainer.Core.Telemetry;

/// <summary>Um ponto do traçado: tempo (s) desde o início da volta, distância na volta (m), posição local (m), velocidade (km/h) e freio (%).</summary>
public sealed record ReplaySample(
    [property: JsonPropertyName("t")] double T,
    [property: JsonPropertyName("d")] double D,
    [property: JsonPropertyName("x")] double X,
    [property: JsonPropertyName("y")] double Y,
    [property: JsonPropertyName("v")] double SpeedKmh,
    [property: JsonPropertyName("f")] double BrakePct);

/// <summary>
/// Traçado de uma volta gravada: posição em metros locais (x para leste, y para norte), amostrada a 20 Hz.
/// Serve para desenhar a pista e o carro. Não depende da interface.
/// </summary>
public sealed record TrackReplay(
    [property: JsonPropertyName("voltaM")] double LapLengthM,
    [property: JsonPropertyName("amostras")] IReadOnlyList<ReplaySample> Samples)
{
    public const double TargetHz = 20.0;

    private const double EarthRadiusM = 6371000.0;
    private static readonly double MetersPerDegreeLat = EarthRadiusM * Math.PI / 180.0;
    private static readonly JsonSerializerOptions Options = new();

    public double DurationSeconds => Samples[^1].T;

    /// <summary>Monta o traçado de uma volta. Nulo se a volta não tem latitude, longitude e distância na volta.</summary>
    public static TrackReplay? FromLap(IReadOnlyList<IbtSample> lap)
    {
        var valid = lap.Where(s => !double.IsNaN(s.Lat) && !double.IsNaN(s.Lon) && !double.IsNaN(s.LapDistM)).ToList();
        if (valid.Count < 10)
        {
            return null;
        }

        double lat0 = valid[0].Lat;
        double lon0 = valid[0].Lon;
        double kx = MetersPerDegreeLat * Math.Cos(lat0 * Math.PI / 180.0);
        double ky = MetersPerDegreeLat;
        double t0 = valid[0].SessionTime;
        double step = 1.0 / TargetHz;
        double next = 0;
        double maxD = 0;
        var samples = new List<ReplaySample>();

        foreach (IbtSample s in valid)
        {
            double t = s.SessionTime - t0;
            if (samples.Count > 0 && t < next - 1e-6) // tolerância: 0,05 s em ponto flutuante
            {
                continue;
            }

            next = t + step;
            double speed = double.IsNaN(s.SpeedMs) ? 0 : s.SpeedMs * 3.6;
            samples.Add(new ReplaySample(
                Math.Round(t, 3),
                Math.Round(s.LapDistM, 2),
                Math.Round((s.Lon - lon0) * kx, 2),
                Math.Round((s.Lat - lat0) * ky, 2),
                Math.Round(speed, 1),
                Math.Round(s.Brake * 100, 1)));
            maxD = Math.Max(maxD, s.LapDistM);
        }

        if (samples.Count < 2)
        {
            return null;
        }

        return new TrackReplay(Math.Round(maxD, 1), samples);
    }

    /// <summary>Ponto da volta em um instante (interpolado).</summary>
    public ReplaySample AtTime(double t) => Interpolate(t, s => s.T);

    /// <summary>Ponto da volta numa distância (interpolado). Use para desenhar a pista sem depender do tempo.</summary>
    public ReplaySample AtDistance(double d) => Interpolate(d, s => s.D);

    /// <summary>Instante em que o carro passa pela distância informada.</summary>
    public double TimeAtDistance(double d) => AtDistance(d).T;

    /// <summary>Direção do movimento em torno do instante t, em radianos (0 = norte, sentido horário).</summary>
    public double HeadingAt(double t)
    {
        ReplaySample a = AtTime(t - 0.15);
        ReplaySample b = AtTime(t + 0.15);
        return Math.Atan2(b.X - a.X, b.Y - a.Y);
    }

    /// <summary>Direção do traçado na distância d, em radianos (0 = norte, sentido horário).</summary>
    public double HeadingAtDistance(double d)
    {
        ReplaySample a = AtDistance(d - 1);
        ReplaySample b = AtDistance(d + 1);
        return Math.Atan2(b.X - a.X, b.Y - a.Y);
    }

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <summary>Lê um traçado salvo. Nulo se o conteúdo for inválido ou tiver menos de 2 pontos.</summary>
    public static TrackReplay? FromJson(string json)
    {
        try
        {
            TrackReplay? r = JsonSerializer.Deserialize<TrackReplay>(json, Options);
            return r is { Samples.Count: >= 2 } ? r : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private ReplaySample Interpolate(double value, Func<ReplaySample, double> key)
    {
        IReadOnlyList<ReplaySample> list = Samples;
        if (value <= key(list[0])) return list[0];
        if (value >= key(list[^1])) return list[^1];

        int lo = 0;
        int hi = list.Count - 1;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            if (key(list[mid]) <= value) lo = mid; else hi = mid;
        }

        ReplaySample a = list[lo];
        ReplaySample b = list[hi];
        double span = key(b) - key(a);
        double f = span <= 0 ? 0 : (value - key(a)) / span;
        return new ReplaySample(
            Lerp(a.T, b.T, f),
            Lerp(a.D, b.D, f),
            Lerp(a.X, b.X, f),
            Lerp(a.Y, b.Y, f),
            Lerp(a.SpeedKmh, b.SpeedKmh, f),
            Lerp(a.BrakePct, b.BrakePct, f));
    }

    private static double Lerp(double a, double b, double f) => a + (b - a) * f;
}
