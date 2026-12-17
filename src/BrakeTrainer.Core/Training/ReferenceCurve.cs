namespace BrakeTrainer.Core.Training;

/// <summary>Ponto de uma curva: tempo em segundos e pressão alvo em percentual (0..100).</summary>
public readonly record struct CurvePoint(double Time, double Percent);

/// <summary>Curva de referência de um exercício, com interpolação linear entre os pontos.</summary>
public sealed class ReferenceCurve
{
    private readonly CurvePoint[] _points;

    public ReferenceCurve(string name, IReadOnlyList<CurvePoint> points)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("A curva precisa de nome.", nameof(name));
        }

        if (points.Count < 2)
        {
            throw new ArgumentException("A curva precisa de pelo menos 2 pontos.", nameof(points));
        }

        if (points[0].Time != 0)
        {
            throw new ArgumentException("A curva deve começar em t = 0.", nameof(points));
        }

        for (int i = 0; i < points.Count; i++)
        {
            if (points[i].Percent < 0 || points[i].Percent > 100)
            {
                throw new ArgumentException("A pressão da curva deve estar entre 0 e 100.", nameof(points));
            }

            if (i > 0 && points[i].Time <= points[i - 1].Time)
            {
                throw new ArgumentException("Os tempos da curva devem ser crescentes.", nameof(points));
            }
        }

        Name = name;
        _points = points.ToArray();
    }

    public string Name { get; }

    public IReadOnlyList<CurvePoint> Points => _points;

    /// <summary>Duração total em segundos (tempo do último ponto).</summary>
    public double Duration => _points[^1].Time;

    /// <summary>Pressão de referência no instante t. Fora do intervalo, vale o primeiro ou o último ponto.</summary>
    public double ValueAt(double t)
    {
        if (t <= 0)
        {
            return _points[0].Percent;
        }

        if (t >= Duration)
        {
            return _points[^1].Percent;
        }

        for (int i = 1; i < _points.Length; i++)
        {
            CurvePoint a = _points[i - 1];
            CurvePoint b = _points[i];
            if (t <= b.Time)
            {
                double f = (t - a.Time) / (b.Time - a.Time);
                return a.Percent + f * (b.Percent - a.Percent);
            }
        }

        return _points[^1].Percent;
    }

    public override string ToString() => Name;

    /// <summary>Exemplo da especificação: manter 60% por 3 s.</summary>
    public static ReferenceCurve Hold60() => new(
        "Manter 60% por 3 s",
        [new CurvePoint(0, 0), new CurvePoint(0.5, 60), new CurvePoint(3.5, 60), new CurvePoint(4, 0)]);

    public static ReferenceCurve ProgressiveRamp() => new(
        "Frenagem progressiva 0 a 100% em 5 s",
        [new CurvePoint(0, 0), new CurvePoint(5, 100)]);

    public static ReferenceCurve RegressiveRamp() => new(
        "Frenagem regressiva 100 a 0% em 5 s",
        [new CurvePoint(0, 100), new CurvePoint(5, 0)]);

    public static IReadOnlyList<ReferenceCurve> Presets() => [Hold60(), ProgressiveRamp(), RegressiveRamp()];
}
