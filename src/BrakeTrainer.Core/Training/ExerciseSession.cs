using BrakeTrainer.Core.Exercises;
using BrakeTrainer.Core.Scoring;

namespace BrakeTrainer.Core.Training;

/// <summary>Resultado de uma tentativa. Score nulo quando a tentativa foi descartada.</summary>
public sealed record AttemptResult(int Number, ScoreResult Score);

/// <summary>
/// Sessão de um exercício com N repetições. Cada tentativa gera um resultado individual.
/// A consistência usa os erros médios das tentativas já feitas na sessão.
/// </summary>
public sealed class ExerciseSession
{
    private readonly List<AttemptResult> _attempts = new();

    public ExerciseSession(ExerciseDefinition exercise)
    {
        Exercise = exercise;
    }

    public ExerciseDefinition Exercise { get; }

    public IReadOnlyList<AttemptResult> Attempts => _attempts;

    public int Repetitions => Exercise.Repetitions;

    /// <summary>Número da próxima tentativa (começa em 1).</summary>
    public int NextAttemptNumber => _attempts.Count + 1;

    public bool HasRemainingAttempts => NextAttemptNumber <= Repetitions;

    /// <summary>Pontua uma tentativa de exercício de pressão fixa ou curva.</summary>
    public AttemptResult Record(IReadOnlyList<(double T, double Pct)> samples) =>
        Record(samples, ExerciseInstantiator.Instantiate(Exercise, 0));

    /// <summary>
    /// Pontua uma tentativa com o desenho que foi gravado (sorteado ou de reação).
    /// Para reação, o tempo é medido a partir do sinal.
    /// </summary>
    public AttemptResult Record(IReadOnlyList<(double T, double Pct)> samples, ExerciseInstantiator.Instance instance)
    {
        // Erros médios das tentativas anteriores + a atual, para a consistência.
        var means = _attempts
            .Where(a => a.Score.Metrics.MeanErrorPp is double)
            .Select(a => a.Score.Metrics.MeanErrorPp!.Value)
            .ToList();

        double? current = Score(samples, instance, null).Metrics.MeanErrorPp;
        if (current is double c)
        {
            means.Add(c);
        }

        ScoreResult score = Score(samples, instance, means);
        var result = new AttemptResult(NextAttemptNumber, score);
        _attempts.Add(result);
        return result;
    }

    private ScoreResult Score(IReadOnlyList<(double T, double Pct)> samples, ExerciseInstantiator.Instance instance, IReadOnlyList<double>? means) =>
        instance.SignalSeconds is double signal
            ? ReactionScorer.Score(samples, Exercise, signal, means)
            : instance.Interactive is { } live
                ? CurveScorer.ScoreAgainst(samples, live, live.Duration, instance.Concrete, means)
                : ExerciseScorer.Score(samples, instance.Concrete, means);

    /// <summary>Resumo para a tela: notas das tentativas, média e melhor nota.</summary>
    public string Summary()
    {
        var notas = _attempts.Where(a => a.Score.Total is not null).Select(a => a.Score.Total!.Value).ToList();
        if (notas.Count == 0)
        {
            return "Nenhuma tentativa pontuada.";
        }

        string lista = string.Join(" · ", _attempts.Select(a =>
            $"#{a.Number}: {(a.Score.Total is double t ? t.ToString("0") : "—")}"));
        return $"{lista} · Média: {notas.Average():0.0} · Melhor: {notas.Max():0}";
    }
}
