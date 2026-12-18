namespace BrakeTrainer.Core.Scoring;

public sealed record ConsistencyResult(double Grade, double MeanRmsPp, IReadOnlyList<double> AttemptRmsPp);

/// <summary>
/// Consistência de repetições: cada tentativa é comparada, ponto a ponto, com a média de todas.
/// O desvio médio (RMS, em pontos percentuais) vira nota: 100 − 5 × desvio, limitada entre 0 e 100.
/// Ou seja, desvio de 0 pp dá 100, de 10 pp dá 50 e de 20 pp ou mais dá 0. Valores de partida.
/// </summary>
public static class ConsistencyScore
{
    public const double GridHz = 50.0;
    public const double PenaltyPerPp = 5.0;

    /// <param name="attempts">Pressão de cada tentativa, com tempo desde o início da tentativa.</param>
    /// <param name="duration">Duração da curva, em segundos.</param>
    /// <returns>Nulo com menos de duas tentativas.</returns>
    public static ConsistencyResult? Compute(IReadOnlyList<IReadOnlyList<(double T, double Pct)>> attempts, double duration)
    {
        if (attempts.Count < 2 || duration <= 0)
        {
            return null;
        }

        int n = (int)Math.Ceiling(duration * GridHz) + 1;
        var curves = attempts.Select(a => Resample(a, n, duration)).ToList();

        var mean = new double[n];
        foreach (var c in curves)
        {
            for (int i = 0; i < n; i++) mean[i] += c[i] / curves.Count;
        }

        var rms = new List<double>();
        foreach (var c in curves)
        {
            double sq = 0;
            for (int i = 0; i < n; i++) sq += (c[i] - mean[i]) * (c[i] - mean[i]);
            rms.Add(Math.Sqrt(sq / n));
        }

        double meanRms = rms.Average();
        double grade = Math.Clamp(100 - PenaltyPerPp * meanRms, 0, 100);
        return new ConsistencyResult(Math.Round(grade, 1), Math.Round(meanRms, 2), rms.Select(r => Math.Round(r, 2)).ToList());
    }

    /// <summary>Reamostra a tentativa numa grade regular. Interpola linearmente; fora do intervalo usa o valor da borda.</summary>
    private static double[] Resample(IReadOnlyList<(double T, double Pct)> a, int n, double duration)
    {
        var result = new double[n];
        if (a.Count == 0)
        {
            return result;
        }

        int j = 0;
        for (int i = 0; i < n; i++)
        {
            double t = Math.Min(duration, i / GridHz);
            while (j < a.Count - 2 && a[j + 1].T < t) j++;
            if (t <= a[0].T)
            {
                result[i] = a[0].Pct;
            }
            else if (t >= a[^1].T)
            {
                result[i] = a[^1].Pct;
            }
            else
            {
                var p0 = a[j];
                var p1 = a[j + 1];
                double span = p1.T - p0.T;
                double f = span <= 0 ? 0 : (t - p0.T) / span;
                result[i] = p0.Pct + (p1.Pct - p0.Pct) * f;
            }
        }

        return result;
    }
}
