using BrakeTrainer.Core.Audio;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace BrakeTrainer.App.Audio;

/// <summary>Tom contínuo de uma onda senoidal. A altura é trocada pelo PitchMapper a cada amostra.</summary>
public sealed class TonePlayer : IDisposable
{
    private readonly SignalGenerator _generator;
    private readonly WaveOut _output;
    private double _gain = 0.12;

    public TonePlayer()
    {
        _generator = new SignalGenerator
        {
            Type = SignalGeneratorType.Sin,
            Frequency = PitchMapper.ReferenceHz,
            Gain = 0,
        };
        _output = new WaveOut();
        _output.Init(_generator);
        _output.Play();
    }

    /// <summary>Volume do tom, de 0 a 100 (o ganho máximo é baixo para não incomodar).</summary>
    public void SetVolume(int volume) => _gain = Math.Clamp(volume, 0, 100) / 100.0 * 0.15;

    /// <summary>Atualiza a altura. Com <paramref name="active"/> falso, fica em silêncio.</summary>
    public void Update(double frequencyHz, bool active)
    {
        _generator.Frequency = frequencyHz;
        _generator.Gain = active ? _gain : 0;
    }

    public void Silence() => _generator.Gain = 0;

    public void Dispose()
    {
        _output.Stop();
        _output.Dispose();
    }
}
