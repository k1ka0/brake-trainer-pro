using BrakeTrainer.Core.Training;

namespace BrakeTrainer.Core.Audio;

public sealed record CoachOptions(
    bool Enabled = true,
    bool Discreet = false,
    double CooldownSeconds = 3.0,
    double StableSeconds = 0.4,
    double DiscreetStableSeconds = 2.0);

/// <summary>
/// Decide quando falar durante uma tentativa. Não fala a cada amostra: só quando a zona
/// (acima, abaixo ou dentro da tolerância) se mantém por tempo suficiente, e sem repetir o mesmo aviso
/// dentro do intervalo de cooldown. Não depende da interface nem do motor de voz.
/// </summary>
public sealed class CoachEngine
{
    /// <summary>Intervalo mínimo entre quaisquer dois avisos, para não empilhar frases.</summary>
    private const double GlobalGapSeconds = 1.0;

    private readonly CoachOptions _options;
    private readonly ICueSpeaker _speaker;
    private readonly Dictionary<CoachCue, double> _lastByCue = new();
    private DeviationZone _announced = DeviationZone.Inside;
    private DeviationZone _candidate = DeviationZone.Inside;
    private double _candidateSince;
    private double _lastSpeech = double.NegativeInfinity;

    public CoachEngine(CoachOptions options, ICueSpeaker speaker)
    {
        _options = options;
        _speaker = speaker;
    }

    /// <summary>Zera o estado para uma nova tentativa. Não fala nada.</summary>
    public void Reset(DeviationZone initial = DeviationZone.Inside)
    {
        _announced = initial;
        _candidate = initial;
        _candidateSince = 0;
        _lastSpeech = double.NegativeInfinity;
        _lastByCue.Clear();
    }

    /// <summary>
    /// Avalia uma amostra. <paramref name="trend"/> é o sentido da referência (+1 sobe, −1 desce, 0 estável),
    /// usado para escolher entre "aumente a pressão" e "aumente gradualmente".
    /// </summary>
    public void Update(double t, double pct, double reference, double tolerance, int trend)
    {
        DeviationZone zone = Deviation.Classify(pct, reference, tolerance);
        if (zone != _candidate)
        {
            _candidate = zone;
            _candidateSince = t;
            return;
        }

        if (zone == _announced)
        {
            return;
        }

        double stable = _options.Discreet && zone != DeviationZone.Inside
            ? _options.DiscreetStableSeconds
            : _options.StableSeconds;
        if (t - _candidateSince < stable)
        {
            return;
        }

        _announced = zone;
        CoachCue? cue = zone switch
        {
            DeviationZone.Above => trend < 0 ? CoachCue.ReduzaGradualmente : CoachCue.ReduzaAPressao,
            DeviationZone.Below => trend > 0 ? CoachCue.AumenteGradualmente : CoachCue.AumenteAPressao,
            _ => CoachCue.Mantenha,
        };
        Emit(cue.Value, t);
    }

    /// <summary>Fala um aviso respeitando cooldown. Usado para avisos de fim de tentativa.</summary>
    public bool Emit(CoachCue cue, double t)
    {
        if (!_options.Enabled)
        {
            return false;
        }

        if (t - _lastSpeech < GlobalGapSeconds)
        {
            return false;
        }

        if (_lastByCue.TryGetValue(cue, out double last) && t - last < _options.CooldownSeconds)
        {
            return false;
        }

        _lastByCue[cue] = t;
        _lastSpeech = t;
        _speaker.Speak(CuePhrases.Text(cue), interrupt: true);
        return true;
    }

    /// <summary>Fala sem cooldown. Usado na contagem regressiva, que tem ritmo próprio.</summary>
    public void SpeakNow(CoachCue cue)
    {
        if (_options.Enabled)
        {
            _speaker.Speak(CuePhrases.Text(cue), interrupt: true);
        }
    }
}
