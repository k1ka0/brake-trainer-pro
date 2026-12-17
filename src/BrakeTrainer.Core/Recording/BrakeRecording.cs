using BrakeTrainer.Core.Input;

namespace BrakeTrainer.Core.Recording;

/// <summary>
/// Grava as amostras brutas do eixo do freio a partir do início do treino.
/// Recebe as amostras na thread do leitor (~1 kHz) e guarda os valores com carimbo de tempo real;
/// a interface lê depois, na frequência que quiser, sem afetar a captura.
/// </summary>
public sealed class BrakeRecording
{
    /// <summary>Tolerância de tempo além da duração antes de encerrar sozinho.</summary>
    private const double GraceSeconds = 0.5;

    private readonly object _lock = new();
    private readonly List<(long Ticks, int Raw)> _samples = new();
    private readonly int _axisIndex;
    private readonly long _startTicks;
    private readonly long _ticksPerSecond;
    private readonly double _durationSeconds;
    private bool _active = true;

    public BrakeRecording(int axisIndex, long startTicks, long ticksPerSecond, double durationSeconds)
    {
        if (ticksPerSecond <= 0) throw new ArgumentOutOfRangeException(nameof(ticksPerSecond));
        if (durationSeconds <= 0) throw new ArgumentOutOfRangeException(nameof(durationSeconds));
        _axisIndex = axisIndex;
        _startTicks = startTicks;
        _ticksPerSecond = ticksPerSecond;
        _durationSeconds = durationSeconds;
    }

    /// <summary>Verdadeiro enquanto a gravação está em andamento.</summary>
    public bool IsActive
    {
        get { lock (_lock) return _active; }
    }

    /// <summary>Tenta gravar a amostra. Retorna falso quando ignorada (antes do início, depois do fim ou gravação parada).</summary>
    public bool TryCapture(PedalSample sample)
    {
        lock (_lock)
        {
            if (!_active)
            {
                return false;
            }

            double t = (sample.TimestampTicks - _startTicks) / (double)_ticksPerSecond;
            if (t < 0)
            {
                return false;
            }

            if (t > _durationSeconds + GraceSeconds)
            {
                _active = false;
                return false;
            }

            if (_axisIndex < 0 || _axisIndex >= sample.RawAxes.Length)
            {
                return false;
            }

            _samples.Add((sample.TimestampTicks, sample.RawAxes[_axisIndex]));
            return true;
        }
    }

    public void Stop()
    {
        lock (_lock) _active = false;
    }

    public int Count
    {
        get { lock (_lock) return _samples.Count; }
    }

    /// <summary>Amostras a partir do índice informado, com tempo em segundos desde o início.</summary>
    public List<(double T, int Raw)> ReadFrom(int index)
    {
        lock (_lock)
        {
            var result = new List<(double T, int Raw)>(Math.Max(0, _samples.Count - index));
            for (int i = Math.Max(0, index); i < _samples.Count; i++)
            {
                var (ticks, raw) = _samples[i];
                result.Add(((ticks - _startTicks) / (double)_ticksPerSecond, raw));
            }

            return result;
        }
    }
}
