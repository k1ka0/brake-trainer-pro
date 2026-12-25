using BrakeTrainer.Core.Exercises;
using BrakeTrainer.Core.Telemetry;

namespace BrakeTrainer.Core.Training;

/// <summary>Ponto da referência de uma frenagem importada, em metros a partir do início da janela.</summary>
public sealed record RefPoint(double RelM, double Pct, double SpeedKmh);

/// <summary>
/// Dados da frenagem de referência para o modo interativo: o carro começa a LeadM antes da zona,
/// na velocidade do piloto de referência, e a desaceleração máxima vem do próprio piloto.
/// </summary>
public sealed record InteractiveSetup(
    double StartM,
    double LengthM,
    double EntrySpeedMs,
    double MaxDecelMs2,
    double ZoneStartRelM,
    double ZoneEndRelM,
    IReadOnlyList<RefPoint> Reference);

/// <summary>
/// Modelo simples do carro controlado pelo pedal. Com pedal 0% o carro mantém a velocidade (sem acelerar);
/// com pedal p, a desaceleração é p × desaceleração máxima. Não modela pneu, peso nem ABS.
/// Serve para treinar o controle do pedal, não a física real do carro.
/// </summary>
public sealed class CarModel
{
    private readonly double _maxDecel;
    private readonly double _length;
    private double? _lastT;

    public CarModel(double entrySpeedMs, double maxDecelMs2, double lengthM)
    {
        Speed = entrySpeedMs;
        _maxDecel = maxDecelMs2;
        _length = lengthM;
    }

    /// <summary>Distância percorrida desde o início da janela (m).</summary>
    public double Position { get; private set; }

    /// <summary>Velocidade atual (m/s).</summary>
    public double Speed { get; private set; }

    /// <summary>Verdadeiro ao chegar ao fim da janela. Parar não encerra: o carro fica parado enquanto o pedal estiver apertado.</summary>
    public bool Finished { get; private set; }

    /// <summary>Tempo parado seguido (s).</summary>
    public double StoppedSeconds { get; private set; }

    /// <summary>Instante (s) em que o carro chegou ao fim da janela.</summary>
    public double? ReachedEndT { get; private set; }

    /// <summary>Instante (s) em que o carro parou pela primeira vez.</summary>
    public double? StoppedAtT { get; private set; }

    /// <summary>Avança o carro até o instante t, com o pedal na pressão indicada (0 a 100%).</summary>
    public void Advance(double t, double pedalPct)
    {
        if (Finished)
        {
            return;
        }

        if (_lastT is not double last)
        {
            _lastT = t;
            return;
        }

        double dt = t - last;
        _lastT = t;
        if (dt <= 0)
        {
            return;
        }

        double decel = Math.Clamp(pedalPct, 0, 100) / 100.0 * _maxDecel;
        double v0 = Speed;
        double v1 = Math.Max(0, v0 - decel * dt);
        Position += (v0 + v1) / 2 * dt;
        Speed = v1;
        StoppedSeconds = v1 < 0.05 ? StoppedSeconds + dt : 0;
        if (v1 < 0.05)
        {
            StoppedAtT ??= t;
        }

        if (Position >= _length)
        {
            Position = _length;
            Finished = true;
            ReachedEndT ??= t;
        }
    }
}

/// <summary>
/// Um quadro do replay da tentativa: posição do seu carro e do piloto de referência no mesmo instante.
/// T é o tempo desde o primeiro quadro. Distâncias são na volta (m).
/// </summary>
public sealed record ReplayFrame(double T, double UserM, double PilotM, double UserKmh, double PilotKmh, double UserPct, double PilotPct);

public static class InteractiveBrake
{
    /// <summary>O carro começa este tanto antes da zona de frenagem.</summary>
    public const double LeadM = 150;

    /// <summary>A janela termina este tanto depois do fim da zona.</summary>
    public const double TailM = 60;

    /// <summary>Tempo máximo de uma tentativa interativa (a tentativa encerra antes se o carro chegar ao fim).</summary>
    public const double MaxDurationSeconds = 60;

    public const double DefaultDecelMs2 = 9.0;
    public const double MinDecelMs2 = 3.0;
    public const double MaxDecelLimitMs2 = 15.0;

    /// <summary>Monta a referência a partir do traçado. Nulo se a janela for pequena demais.</summary>
    public static InteractiveSetup? Build(TrackReplay track, double zoneStartM, double zoneEndM)
    {
        double startM = Math.Max(0, zoneStartM - LeadM);
        double endM = Math.Min(track.LapLengthM, zoneEndM + TailM);
        if (zoneEndM <= zoneStartM || endM - startM < 20)
        {
            return null;
        }

        var window = track.Samples.Where(s => s.D >= startM && s.D <= endM).ToList();
        if (window.Count < 2)
        {
            return null;
        }

        // Desaceleração do piloto de referência com freio forte (≥ 80%): percentil 95.
        var decel = new List<double>();
        for (int i = 1; i < window.Count; i++)
        {
            double dt = window[i].T - window[i - 1].T;
            if (dt <= 0 || window[i].BrakePct < 80)
            {
                continue;
            }

            double a = (window[i - 1].SpeedKmh - window[i].SpeedKmh) / 3.6 / dt;
            if (a > 0)
            {
                decel.Add(a);
            }
        }

        double maxDecel = decel.Count >= 5 ? Percentile(decel, 0.95) : DefaultDecelMs2;
        maxDecel = Math.Clamp(maxDecel, MinDecelMs2, MaxDecelLimitMs2);

        var reference = window
            .Select(s => new RefPoint(s.D - startM, s.BrakePct, s.SpeedKmh))
            .OrderBy(p => p.RelM)
            .ToList();

        return new InteractiveSetup(
            StartM: startM,
            LengthM: endM - startM,
            EntrySpeedMs: track.AtDistance(startM).SpeedKmh / 3.6,
            MaxDecelMs2: maxDecel,
            ZoneStartRelM: zoneStartM - startM,
            ZoneEndRelM: zoneEndM - startM,
            Reference: reference);
    }

    /// <summary>Referência interpolada numa posição relativa (m). Fora da janela usa a borda.</summary>
    public static RefPoint RefAt(InteractiveSetup setup, double relM)
    {
        IReadOnlyList<RefPoint> r = setup.Reference;
        if (relM <= r[0].RelM) return r[0];
        if (relM >= r[^1].RelM) return r[^1];

        int lo = 0;
        int hi = r.Count - 1;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            if (r[mid].RelM <= relM) lo = mid; else hi = mid;
        }

        RefPoint a = r[lo];
        RefPoint b = r[hi];
        double span = b.RelM - a.RelM;
        double f = span <= 0 ? 0 : (relM - a.RelM) / span;
        return new RefPoint(relM, a.Pct + (b.Pct - a.Pct) * f, a.SpeedKmh + (b.SpeedKmh - a.SpeedKmh) * f);
    }

    /// <summary>
    /// Quadros do replay de uma tentativa. Seu carro usa a mesma regra da tentativa; o piloto anda pelo traçado
    /// no tempo dele, a partir do mesmo ponto de início.
    /// </summary>
    public static IReadOnlyList<ReplayFrame> Frames(InteractiveSetup setup, TrackReplay track, IReadOnlyList<(double T, double Pct)> samples)
    {
        var frames = new List<ReplayFrame>(samples.Count);
        if (samples.Count < 2)
        {
            return frames;
        }

        var car = new CarModel(setup.EntrySpeedMs, setup.MaxDecelMs2, setup.LengthM);
        double t0 = track.TimeAtDistance(setup.StartM);
        double first = samples[0].T;
        foreach ((double t, double pct) in samples)
        {
            car.Advance(t, pct);
            double pilotM = track.AtTime(t0 + (t - first)).D;
            RefPoint pilot = RefAt(setup, pilotM - setup.StartM);
            frames.Add(new ReplayFrame(
                T: t - first,
                UserM: setup.StartM + car.Position,
                PilotM: pilotM,
                UserKmh: car.Speed * 3.6,
                PilotKmh: pilot.SpeedKmh,
                UserPct: pct,
                PilotPct: pilot.Pct));
        }

        return frames;
    }

    /// <summary>Posição do carro (m) em cada amostra, com a mesma regra usada durante a tentativa.</summary>
    public static IReadOnlyList<double> Simulate(InteractiveSetup setup, IReadOnlyList<(double T, double Pct)> samples)
    {
        var car = new CarModel(setup.EntrySpeedMs, setup.MaxDecelMs2, setup.LengthM);
        var positions = new List<double>(samples.Count);
        foreach ((double t, double pct) in samples)
        {
            car.Advance(t, pct);
            positions.Add(car.Position);
        }

        return positions;
    }

    /// <summary>
    /// Curva de referência por tempo da tentativa: para cada instante, a pressão do piloto de referência
    /// na posição em que o carro estava. Assim o pontuador compara pela posição na pista.
    /// </summary>
    public static ReferenceCurve? TimeCurve(string name, InteractiveSetup setup,
        IReadOnlyList<(double T, double Pct)> samples, IReadOnlyList<double> positions)
    {
        if (samples.Count < 2 || positions.Count != samples.Count)
        {
            return null;
        }

        double baseT = samples[0].T;
        var points = new List<CurvePoint> { new(0, RefAt(setup, positions[0]).Pct) };
        for (int i = 1; i < samples.Count; i++)
        {
            double t = samples[i].T - baseT;
            if (t < points[^1].Time + StepSeconds)
            {
                continue;
            }

            points.Add(new CurvePoint(t, Math.Clamp(RefAt(setup, positions[i]).Pct, 0, 100)));
        }

        double last = samples[^1].T - baseT;
        if (last > points[^1].Time)
        {
            points.Add(new CurvePoint(last, Math.Clamp(RefAt(setup, positions[^1]).Pct, 0, 100)));
        }

        return points.Count < 2 ? null : new ReferenceCurve(name, points);
    }

    /// <summary>Curva de referência por distância (x em metros): o gráfico mostra a pressão ao longo da pista.</summary>
    public static ReferenceCurve ToDistanceCurve(string name, InteractiveSetup setup)
    {
        var points = new List<CurvePoint>();
        for (double d = 0; d < setup.LengthM; d += 1.0)
        {
            points.Add(new CurvePoint(d, Math.Clamp(RefAt(setup, d).Pct, 0, 100)));
        }

        points.Add(new CurvePoint(setup.LengthM, Math.Clamp(RefAt(setup, setup.LengthM).Pct, 0, 100)));
        return new ReferenceCurve(name, points);
    }

    public const double StepSeconds = 0.05;

    /// <summary>
    /// Pressão do piloto de referência no tempo dele (0 = início da janela). Mostra a frenagem antes de você começar.
    /// </summary>
    public static IReadOnlyList<(double T, double Pct)> NominalTimeline(InteractiveSetup setup, TrackReplay track)
    {
        double t0 = track.TimeAtDistance(setup.StartM);
        return setup.Reference
            .Select(p => (T: track.TimeAtDistance(setup.StartM + p.RelM) - t0, Pct: p.Pct))
            .ToList();
    }

    /// <summary>Instante do primeiro e do último ponto com freio acima de 1% na linha do tempo.</summary>
    public static (double? Start, double? End) BrakeWindow(IReadOnlyList<(double T, double Pct)> timeline)
    {
        var on = timeline.Where(p => p.Pct > 1).ToList();
        return on.Count == 0 ? (null, null) : (on[0].T, on[^1].T);
    }

    /// <summary>Duração da janela de gravação: tempo de sobra para atravessar a janela em ~2× a velocidade de entrada.</summary>
    public static double EstimateDuration(InteractiveSetup setup) =>
        Math.Min(MaxDurationSeconds, Math.Max(10, setup.LengthM / Math.Max(1, setup.EntrySpeedMs) * 2 + 2));

    private static double Percentile(List<double> values, double p)
    {
        var sorted = values.OrderBy(v => v).ToList();
        int idx = (int)Math.Floor(p * (sorted.Count - 1));
        return sorted[idx];
    }
}
