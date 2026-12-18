namespace BrakeTrainer.Core.Audio;

/// <summary>
/// Converte o desvio da pressão em altura de tom, para treinar de olhos fechados.
/// Dentro da tolerância: tom de referência (440 Hz). Acima: sobe. Abaixo: desce.
/// Cada ponto percentual além da tolerância muda 0,25 semitom; o limite é uma oitava.
/// </summary>
public static class PitchMapper
{
    public const double ReferenceHz = 440.0;
    public const double SemitonesPerPp = 0.25;
    public const double MaxSemitones = 12.0;

    public static double FrequencyHz(double pct, double reference, double tolerance)
    {
        double error = pct - reference;
        double beyond = Math.Abs(error) - Math.Max(0, tolerance);
        if (beyond <= 0)
        {
            return ReferenceHz;
        }

        double semitones = Math.Min(MaxSemitones, beyond * SemitonesPerPp);
        double sign = error > 0 ? 1 : -1;
        return ReferenceHz * Math.Pow(2, sign * semitones / 12.0);
    }
}
