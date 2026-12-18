namespace BrakeTrainer.Core.Calibration;

public enum CalibrationPhase
{
    /// <summary>Aguardando o pedal chegar até o fim e ficar estável (100%).</summary>
    Full,

    /// <summary>Curso total capturado. Aguardando o pedal ser solto e ficar estável (0%).</summary>
    Rest,

    /// <summary>Calibração completa. RawMin (0%) e RawMax (100%) estão definidos.</summary>
    Done,
}

/// <summary>
/// Calibração guiada: só aceita uma posição depois que o sinal ficou estável por uma janela de tempo.
/// Não depende da interface; recebe amostras (valor bruto + carimbo) e informa a próxima ação.
/// </summary>
public sealed class GuidedCalibrator
{
    private readonly long _windowTicks;
    private readonly int _stableRange;
    private readonly int _minTravel;
    private readonly long _ticksPerSecond;
    private readonly List<(long Ticks, int Raw)> _window = new();

    /// <param name="ticksPerSecond">Frequência do carimbo de tempo (Stopwatch.Frequency).</param>
    /// <param name="windowSeconds">Tempo que o sinal precisa ficar estável.</param>
    /// <param name="stableRange">Variação máxima aceita dentro da janela, em unidades brutas.</param>
    /// <param name="minTravel">Deslocamento mínimo entre repouso e curso total, em unidades brutas.</param>
    public GuidedCalibrator(long ticksPerSecond, double windowSeconds = 1.0, int stableRange = 1300, int minTravel = 3277)
    {
        _ticksPerSecond = ticksPerSecond;
        _windowTicks = (long)(windowSeconds * ticksPerSecond);
        _stableRange = stableRange;
        _minTravel = minTravel;
    }

    public CalibrationPhase Phase { get; private set; } = CalibrationPhase.Full;

    public int RawMin { get; private set; }

    public int RawMax { get; private set; }

    /// <summary>Instrução para o usuário, de acordo com a fase atual.</summary>
    public string Instruction => Phase switch
    {
        CalibrationPhase.Full => "Pise o pedal até o fim e segure por 1 segundo.",
        CalibrationPhase.Rest => "Solte o pedal e deixe parado por 1 segundo.",
        _ => "Calibração concluída. Revise os valores e salve o perfil.",
    };

    public void Restart()
    {
        Phase = CalibrationPhase.Full;
        _window.Clear();
    }

    public void AddSample(int raw, long timestampTicks)
    {
        if (Phase == CalibrationPhase.Done)
        {
            return;
        }

        _window.Add((timestampTicks, raw));
        long cutoff = timestampTicks - _windowTicks;
        _window.RemoveAll(s => s.Ticks < cutoff);

        if (!IsStable())
        {
            return;
        }

        int median = Median(_window.Select(s => s.Raw));
        if (Phase == CalibrationPhase.Full)
        {
            RawMax = median;
            Phase = CalibrationPhase.Rest;
            _window.Clear();
        }
        else if (Math.Abs(median - RawMax) >= _minTravel)
        {
            RawMin = median;
            Phase = CalibrationPhase.Done;
            _window.Clear();
        }
    }

    private bool IsStable()
    {
        if (_window.Count < 2)
        {
            return false;
        }

        // A janela precisa cobrir o tempo pedido, não só algumas amostras.
        if (_window[^1].Ticks - _window[0].Ticks < _windowTicks * 9 / 10)
        {
            return false;
        }

        int min = _window.Min(s => s.Raw);
        int max = _window.Max(s => s.Raw);
        return max - min <= _stableRange;
    }

    private static int Median(IEnumerable<int> values)
    {
        var sorted = values.OrderBy(v => v).ToArray();
        return sorted[sorted.Length / 2];
    }
}
