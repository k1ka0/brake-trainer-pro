using BrakeTrainer.Core.Exercises;
using BrakeTrainer.Core.Training;

namespace BrakeTrainer.Core.Scoring;

/// <summary>
/// Pontuação de exercícios do tipo "curva": compara a pressão com a referência em cada instante.
/// Não há janela de resposta, então o indicador de tempo de resposta fica "n/d".
/// Fórmulas em docs/pontuacao.md (seção 9).
/// </summary>
public static class CurveScorer
{
    public static ScoreResult Score(
        IReadOnlyList<(double T, double Pct)> samples,
        ExerciseDefinition ex,
        IReadOnlyList<double>? attemptMeanErrors = null) =>
        ScoreAgainst(samples, ex.ToReferenceCurve(), ex.TotalSeconds, ex, attemptMeanErrors);

    /// <summary>Pontua contra uma curva dada (ex.: referência pela posição do carro no modo interativo).</summary>
    public static ScoreResult ScoreAgainst(
        IReadOnlyList<(double T, double Pct)> samples,
        ReferenceCurve curve,
        double totalSeconds,
        ExerciseDefinition ex,
        IReadOnlyList<double>? attemptMeanErrors = null)
    {
        double[] s = FixedPressureScorer.SmoothedGrid(samples, totalSeconds);
        int n = s.Length;
        var d = new double[n];   // erro com sinal: pressão − referência

        double meanAbs = 0;
        int inside = 0;
        for (int k = 0; k < n; k++)
        {
            double reference = curve.ValueAt(k * FixedPressureScorer.GridStep);
            d[k] = s[k] - reference;
            double abs = Math.Abs(d[k]);
            meanAbs += abs;
            if (abs <= ex.TolerancePp)
            {
                inside++;
            }
        }

        meanAbs /= n;

        double mean = d.Average();
        double sd = Math.Sqrt(d.Sum(v => (v - mean) * (v - mean)) / n);

        double smooth = 0;
        for (int k = 0; k < n - 1; k++)
        {
            smooth += Math.Abs(d[k + 1] - d[k]) / FixedPressureScorer.GridStep;
        }

        smooth = n > 1 ? smooth / (n - 1) : 0;

        var metrics = new ScoreMetrics(meanAbs, sd, null, smooth, 100.0 * inside / n);

        double precision = Clamp01(1 - meanAbs / ex.MaxMeanErrorPp);
        double stability = Clamp01(1 - sd / ex.MaxStdDevPp);
        double smoothness = Clamp01(1 - smooth / ex.MaxSmoothnessPpPerSecond);
        double? consistency = FixedPressureScorer.ConsistencyScore(attemptMeanErrors, ex);

        var w = ex.Weights;
        var indicators = new List<IndicatorScore>
        {
            new("precisao", "Precisão", precision, w.Precisao),
            new("estabilidade", "Estabilidade", stability, w.Estabilidade),
            new("tempoResposta", "Tempo de resposta", null, w.TempoResposta),
            new("suavidade", "Suavidade", smoothness, w.Suavidade),
            new("consistencia", "Consistência", consistency, w.Consistencia),
        };

        var available = indicators.Where(i => i.Score is not null).ToList();
        double weightSum = available.Sum(i => i.Weight);
        double? total = weightSum > 0
            ? 100.0 * available.Sum(i => i.Score!.Value * i.Weight) / weightSum
            : null;

        return new ScoreResult(
            total is double t ? Math.Round(t, 1) : null,
            indicators,
            metrics,
            FixedPressureScorer.BuildTips(true, metrics, indicators, ex));
    }

    private static double Clamp01(double v) => Math.Clamp(v, 0, 1);
}

/// <summary>Escolhe o motor de pontuação conforme o tipo do exercício.</summary>
public static class ExerciseScorer
{
    public static ScoreResult Score(
        IReadOnlyList<(double T, double Pct)> samples,
        ExerciseDefinition ex,
        IReadOnlyList<double>? attemptMeanErrors = null) =>
        ex.IsCurve
            ? CurveScorer.Score(samples, ex, attemptMeanErrors)
            : FixedPressureScorer.Score(samples, ex, attemptMeanErrors);
}
