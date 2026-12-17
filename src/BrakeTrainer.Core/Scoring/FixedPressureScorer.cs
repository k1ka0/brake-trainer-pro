using BrakeTrainer.Core.Exercises;

namespace BrakeTrainer.Core.Scoring;

/// <summary>
/// Motor de pontuação de 0 a 100 para exercícios de pressão. Fórmulas em docs/pontuacao.md.
/// As amostras precisam estar em ordem crescente de tempo.
/// </summary>
public static class FixedPressureScorer
{
    public const double GridStep = 0.01;

    public static ScoreResult Score(
        IReadOnlyList<(double T, double Pct)> samples,
        ExerciseDefinition ex,
        IReadOnlyList<double>? attemptMeanErrors = null)
    {
        double[] s = SmoothedGrid(samples, ex.TotalSeconds);
        int n = s.Length;
        double target = ex.TargetPercent;

        // 1) Resposta: primeiro instante dentro da tolerância, dentro da janela.
        int maxRespIndex = Math.Min(n - 1, (int)Math.Round(ex.ResponseWindowSeconds / GridStep));
        int? reachIndex = null;
        for (int k = 0; k <= maxRespIndex; k++)
        {
            if (Math.Abs(s[k] - target) <= ex.TolerancePp)
            {
                reachIndex = k;
                break;
            }
        }

        // 2) Métricas sobre a janela de manutenção.
        ScoreMetrics metrics;
        double? precision, stability, smoothness;
        double? responseSeconds = reachIndex is int r ? r * GridStep : null;

        if (reachIndex is int start)
        {
            int end = Math.Min(n - 1, start + (int)Math.Round(ex.DurationSeconds / GridStep));
            int count = end - start + 1;

            double meanErr = 0;
            double mean = 0;
            for (int k = start; k <= end; k++)
            {
                meanErr += Math.Abs(s[k] - target);
                mean += s[k];
            }

            meanErr /= count;
            mean /= count;

            double variance = 0;
            for (int k = start; k <= end; k++)
            {
                double d = s[k] - mean;
                variance += d * d;
            }

            double stdDev = Math.Sqrt(variance / count);

            double smooth = 0;
            int steps = end - start;
            for (int k = start; k < end; k++)
            {
                smooth += Math.Abs(s[k + 1] - s[k]) / GridStep;
            }

            smooth = steps > 0 ? smooth / steps : 0;

            metrics = new ScoreMetrics(meanErr, stdDev, responseSeconds, smooth);
            precision = Clamp01(1 - meanErr / ex.MaxMeanErrorPp);
            stability = Clamp01(1 - stdDev / ex.MaxStdDevPp);
            smoothness = Clamp01(1 - smooth / ex.MaxSmoothnessPpPerSecond);
        }
        else
        {
            metrics = new ScoreMetrics(null, null, null, null);
            precision = 0;
            stability = 0;
            smoothness = 0;
        }

        double responseScore = responseSeconds is double sec ? ResponseScore(sec, ex) : 0;
        double? consistency = ConsistencyScore(attemptMeanErrors, ex);

        var w = ex.Weights;
        var indicators = new List<IndicatorScore>
        {
            new("precisao", "Precisão", precision, w.Precisao),
            new("estabilidade", "Estabilidade", stability, w.Estabilidade),
            new("tempoResposta", "Tempo de resposta", responseScore, w.TempoResposta),
            new("suavidade", "Suavidade", smoothness, w.Suavidade),
            new("consistencia", "Consistência", consistency, w.Consistencia),
        };

        // 3) Nota: média ponderada só com os indicadores disponíveis.
        var available = indicators.Where(i => i.Score is not null).ToList();
        double weightSum = available.Sum(i => i.Weight);
        double? total = weightSum > 0
            ? 100.0 * available.Sum(i => i.Score!.Value * i.Weight) / weightSum
            : null;

        return new ScoreResult(
            total is double t ? Math.Round(t, 1) : null,
            indicators,
            metrics,
            BuildTips(reachIndex is not null, metrics, indicators, ex));
    }

    /// <summary>Grade de 100 Hz por retenção de ordem zero, com mediana móvel de 5 pontos.</summary>
    public static double[] SmoothedGrid(IReadOnlyList<(double T, double Pct)> samples, double totalSeconds)
    {
        int n = (int)Math.Round(totalSeconds / GridStep) + 1;
        var raw = new double[n];
        int j = 0;
        double last = 0;
        for (int k = 0; k < n; k++)
        {
            double t = k * GridStep;
            while (j < samples.Count && samples[j].T <= t)
            {
                last = samples[j].Pct;
                j++;
            }

            raw[k] = last;
        }

        var smoothed = new double[n];
        var window = new double[5];
        for (int k = 0; k < n; k++)
        {
            int lo = Math.Max(0, k - 2);
            int hi = Math.Min(n - 1, k + 2);
            int c = 0;
            for (int i = lo; i <= hi; i++)
            {
                window[c++] = raw[i];
            }

            Array.Sort(window, 0, c);
            smoothed[k] = window[c / 2];
        }

        return smoothed;
    }

    public static double ResponseScore(double seconds, ExerciseDefinition ex)
    {
        if (seconds <= ex.GoodResponseSeconds) return 1;
        if (seconds >= ex.MaxResponseSeconds) return 0;
        return 1 - (seconds - ex.GoodResponseSeconds) / (ex.MaxResponseSeconds - ex.GoodResponseSeconds);
    }

    /// <summary>Consistência entre tentativas: desvio padrão dos erros médios. Exige pelo menos 2 tentativas.</summary>
    public static double? ConsistencyScore(IReadOnlyList<double>? meanErrors, ExerciseDefinition ex)
    {
        if (meanErrors is null || meanErrors.Count < 2)
        {
            return null;
        }

        double mean = meanErrors.Average();
        double sd = Math.Sqrt(meanErrors.Sum(e => (e - mean) * (e - mean)) / meanErrors.Count);
        return Clamp01(1 - sd / ex.MaxMeanErrorPp);
    }

    internal static List<string> BuildTips(bool reached, ScoreMetrics m, List<IndicatorScore> indicators, ExerciseDefinition ex)
    {
        var tips = new List<string>();
        if (!reached)
        {
            tips.Add($"A pressão não chegou a {ex.TargetPercent:0}% (±{ex.TolerancePp:0} pp) em {ex.ResponseWindowSeconds:0} s.");
            return tips;
        }

        var weak = indicators
            .Where(i => i.Score is double sc && sc < 0.8)
            .OrderBy(i => i.Score)
            .Select(i => i.Key)
            .ToList();

        foreach (string key in weak)
        {
            tips.Add(key switch
            {
                "precisao" => $"Erro médio de {m.MeanErrorPp:0.0} pp: procure manter o pé no alvo olhando a curva.",
                "estabilidade" => $"Oscilação de {m.StdDevPp:0.0} pp: mantenha o pé firme, sem pulsar.",
                "tempoResposta" => $"Resposta em {m.ResponseSeconds:0.0} s: comece a pressionar logo após o início.",
                "suavidade" => $"Variação de {m.SmoothnessPpPerSecond:0} pp/s: aplique e mantenha a pressão com mais suavidade.",
                _ => string.Empty,
            });
        }

        tips.RemoveAll(string.IsNullOrEmpty);
        if (tips.Count == 0)
        {
            tips.Add("Ótima execução: todos os indicadores disponíveis acima de 80.");
        }

        return tips;
    }

    private static double Clamp01(double v) => Math.Clamp(v, 0, 1);
}
