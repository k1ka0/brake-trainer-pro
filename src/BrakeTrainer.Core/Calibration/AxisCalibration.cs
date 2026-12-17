namespace BrakeTrainer.Core.Calibration;

/// <summary>
/// Calibração de um eixo. Converte o valor bruto em 0..1 usando o repouso (RawMin)
/// e o curso total (RawMax). Para célula de carga, RawMin é a leitura em repouso.
/// </summary>
/// <param name="RawMin">Valor bruto correspondente a 0%.</param>
/// <param name="RawMax">Valor bruto correspondente a 100%. Deve ser diferente de RawMin.</param>
/// <param name="DeadzoneLow">Fração inicial ignorada (0..1). Pressão abaixo disso vale 0%.</param>
/// <param name="DeadzoneHigh">Fração final ignorada (0..1). Pressão acima disso vale 100%.</param>
/// <param name="Inverted">Inverte o sentido do eixo.</param>
public sealed record AxisCalibration(
    int RawMin,
    int RawMax,
    double DeadzoneLow = 0,
    double DeadzoneHigh = 0,
    bool Inverted = false)
{
    public const int DefaultRawMin = 0;
    public const int DefaultRawMax = 65535;

    public static AxisCalibration Default => new(DefaultRawMin, DefaultRawMax);

    public AxisCalibration Validate()
    {
        if (RawMin == RawMax)
        {
            throw new ArgumentException("O valor de 0% e o de 100% não podem ser iguais.");
        }

        if (double.IsNaN(DeadzoneLow) || double.IsNaN(DeadzoneHigh)
            || DeadzoneLow < 0 || DeadzoneHigh < 0 || DeadzoneLow + DeadzoneHigh >= 1)
        {
            throw new ArgumentException("As zonas mortas devem ser >= 0 e somar menos que 1.");
        }

        return this;
    }

    /// <summary>Converte um valor bruto em fração 0..1 (já com zonas mortas e inversão).</summary>
    public double Normalize(int raw)
    {
        double t = (double)(raw - RawMin) / (RawMax - RawMin);
        t = Math.Clamp(t, 0, 1);

        double span = 1 - DeadzoneLow - DeadzoneHigh;
        t = Math.Clamp((t - DeadzoneLow) / span, 0, 1);

        return Inverted ? 1 - t : t;
    }

    /// <summary>Converte um valor bruto em percentual 0..100.</summary>
    public double Percent(int raw) => Normalize(raw) * 100.0;
}
