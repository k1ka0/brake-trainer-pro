using BrakeTrainer.Core.Exercises;

namespace BrakeTrainer.Core.Scoring;

/// <summary>
/// Pontua a reação: o tempo de resposta é medido a partir do sinal. Pressionar antes do sinal
/// é falso início: zera o tempo de resposta e avisa. O resto (alvo, estabilidade, suavidade)
/// usa o mesmo motor da pressão fixa, com o tempo deslocado para o sinal.
/// </summary>
public static class ReactionScorer
{
    /// <summary>Pressão acima disto antes do sinal conta como falso início.</summary>
    public const double FalseStartPercent = 10;

    public static ScoreResult Score(
        IReadOnlyList<(double T, double Pct)> samples,
        ExerciseDefinition reaction,
        double signalSeconds,
        IReadOnlyList<double>? attemptMeanErrors = null)
    {
        bool falseStart = samples.Any(s => s.T < signalSeconds && s.Pct > FalseStartPercent);

        var after = samples
            .Where(s => s.T >= signalSeconds)
            .Select(s => (T: s.T - signalSeconds, s.Pct))
            .ToList();

        ExerciseDefinition fixedEx = reaction with
        {
            Type = ExerciseTypes.PressaoFixa,
            TargetPercent = reaction.Reacao!.AlvoPercent,
            DurationSeconds = reaction.Reacao.ManterSegundos,
            ResponseWindowSeconds = reaction.MaxResponseSeconds,
            Curve = null,
            Sorteio = null,
            Reacao = null,
        };

        ScoreResult result = FixedPressureScorer.Score(after, fixedEx, attemptMeanErrors);

        if (falseStart)
        {
            return Penalize(result, "Frenagem antes do sinal: falso início. O tempo de reação não conta.");
        }

        if (result.Metrics.ResponseSeconds is double r)
        {
            var tips = new List<string> { $"Tempo de reação: {r * 1000:0} ms." };
            tips.AddRange(result.Tips);
            return result with { Tips = tips };
        }

        return result;
    }

    private static ScoreResult Penalize(ScoreResult r, string tip)
    {
        var indicators = r.Indicators
            .Select(i => i.Key == "tempoResposta" ? i with { Score = 0 } : i)
            .ToList();
        var available = indicators.Where(i => i.Score is not null).ToList();
        double weightSum = available.Sum(i => i.Weight);
        double? total = weightSum > 0
            ? Math.Round(100.0 * available.Sum(i => i.Score!.Value * i.Weight) / weightSum, 1)
            : null;

        return new ScoreResult(total, indicators, r.Metrics, new List<string> { tip });
    }
}
