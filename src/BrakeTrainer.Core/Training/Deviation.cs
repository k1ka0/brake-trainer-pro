namespace BrakeTrainer.Core.Training;

public enum DeviationZone
{
    Inside,
    Above,
    Below,
}

/// <summary>Classifica a pressão real em relação ao alvo, considerando a tolerância em pontos percentuais.</summary>
public static class Deviation
{
    public static DeviationZone Classify(double actual, double ideal, double tolerance)
    {
        double diff = actual - ideal;
        if (diff > tolerance)
        {
            return DeviationZone.Above;
        }

        if (diff < -tolerance)
        {
            return DeviationZone.Below;
        }

        return DeviationZone.Inside;
    }
}

/// <summary>Resumo simples de uma tentativa. A nota de pontuação completa é a Fase 3.</summary>
public sealed record TrialSummary(int Samples, double MeanAbsoluteError, double PercentInsideTolerance);

public static class TrialSummaryCalculator
{
    public static TrialSummary Summarize(IEnumerable<(double Actual, double Ideal)> pairs, double tolerance)
    {
        int n = 0;
        int inside = 0;
        double sumAbs = 0;
        foreach (var (actual, ideal) in pairs)
        {
            n++;
            double err = Math.Abs(actual - ideal);
            sumAbs += err;
            if (err <= tolerance)
            {
                inside++;
            }
        }

        if (n == 0)
        {
            return new TrialSummary(0, 0, 0);
        }

        return new TrialSummary(n, sumAbs / n, 100.0 * inside / n);
    }
}
