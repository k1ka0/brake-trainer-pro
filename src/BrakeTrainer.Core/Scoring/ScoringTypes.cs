using System.Text.Json.Serialization;

namespace BrakeTrainer.Core.Scoring;

/// <summary>Pesos dos indicadores. Não precisam somar 100: o motor renormaliza.</summary>
public sealed record ScoringWeights(
    double Precisao,
    double Estabilidade,
    double TempoResposta,
    double Suavidade,
    double Consistencia);

/// <summary>Resultado de um indicador. Score nulo significa "n/d" (não disponível).</summary>
public sealed record IndicatorScore(string Key, string Label, double? Score, double Weight);

/// <summary>Métricas brutas usadas nas contas, para a tela e para o CSV.</summary>
public sealed record ScoreMetrics(
    double? MeanErrorPp,
    double? StdDevPp,
    double? ResponseSeconds,
    double? SmoothnessPpPerSecond,
    double? PercentInsideTolerance = null);

public sealed record ScoreResult(
    double? Total,
    IReadOnlyList<IndicatorScore> Indicators,
    ScoreMetrics Metrics,
    IReadOnlyList<string> Tips);
