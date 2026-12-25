namespace BrakeTrainer.Core.Training;

/// <summary>
/// Diagnóstico recalculado a partir das amostras gravadas de uma tentativa (pressão e referência por tempo).
/// Permite olhar o histórico com as mesmas regras da tentativa, sem guardar o diagnóstico separado.
/// </summary>
public static class StoredDiagnosis
{
    public static IReadOnlyList<DiagnosisFinding> Analyze(IReadOnlyList<(double T, double Pressure, double Reference)> samples, double tolerance)
    {
        if (samples.Count < 2)
        {
            return Array.Empty<DiagnosisFinding>();
        }

        var pct = samples.Select(s => (s.T, s.Pressure)).ToList();
        return Diagnosis.AnalyzeFindings(pct, t => Interpolate(samples, t), tolerance);
    }

    private static double Interpolate(IReadOnlyList<(double T, double Pressure, double Reference)> s, double t)
    {
        if (t <= s[0].T) return s[0].Reference;
        if (t >= s[^1].T) return s[^1].Reference;
        int lo = 0;
        int hi = s.Count - 1;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            if (s[mid].T <= t) lo = mid; else hi = mid;
        }

        double span = s[hi].T - s[lo].T;
        double f = span <= 0 ? 0 : (t - s[lo].T) / span;
        return s[lo].Reference + (s[hi].Reference - s[lo].Reference) * f;
    }
}
