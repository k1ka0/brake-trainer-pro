using BrakeTrainer.Core.Calibration;
using Xunit;

namespace BrakeTrainer.Tests;

public class GuidedCalibratorTests
{
    private const long Freq = 1000; // 1 tick = 1 ms, para simplificar

    private static (GuidedCalibrator cal, long t) NewCal() => (new GuidedCalibrator(Freq, windowSeconds: 1.0), 0);

    // Alimenta amostras a 100 Hz (10 ms) com valor fixo por "duration" ms.
    private static long Feed(GuidedCalibrator cal, long t, int value, int durationMs, int noise = 0)
    {
        var rnd = new Random(1);
        for (int i = 0; i < durationMs / 10; i++)
        {
            t += 10;
            cal.AddSample(value + (noise == 0 ? 0 : rnd.Next(-noise, noise + 1)), t);
        }
        return t;
    }

    [Fact]
    public void Calibra_repouso_e_curso_total_quando_estaveis()
    {
        var (cal, t) = NewCal();
        t = Feed(cal, t, 0, 1500);
        Assert.Equal(CalibrationPhase.Full, cal.Phase);
        Assert.Equal(0, cal.RawMin);

        t = Feed(cal, t, 65535, 1500);
        Assert.Equal(CalibrationPhase.Done, cal.Phase);
        Assert.Equal(65535, cal.RawMax);
    }

    [Fact]
    public void Nao_aceita_repouso_com_sinal_oscilando()
    {
        var (cal, t) = NewCal();
        // Oscilação de +/-5000 (acima da tolerância): não estabiliza.
        t = Feed(cal, t, 20000, 2000, noise: 5000);
        Assert.Equal(CalibrationPhase.Rest, cal.Phase);
    }

    [Fact]
    public void Aceita_repouso_com_ruido_pequeno_do_sensor()
    {
        var (cal, t) = NewCal();
        t = Feed(cal, t, 3000, 1500, noise: 200);
        Assert.Equal(CalibrationPhase.Full, cal.Phase);
        Assert.InRange(cal.RawMin, 2800, 3200);
    }

    [Fact]
    public void Nao_aceita_curso_total_sem_deslocamento_minimo()
    {
        var (cal, t) = NewCal();
        t = Feed(cal, t, 0, 1500);
        // Pisou só um pouco (2%): não conta como curso total.
        t = Feed(cal, t, 1300, 2000);
        Assert.Equal(CalibrationPhase.Full, cal.Phase);
    }

    [Fact]
    public void Calibra_pedal_que_diminui_ao_pisar()
    {
        var (cal, t) = NewCal();
        t = Feed(cal, t, 60000, 1500);
        t = Feed(cal, t, 5000, 1500);
        Assert.Equal(CalibrationPhase.Done, cal.Phase);
        Assert.Equal(60000, cal.RawMin);
        Assert.Equal(5000, cal.RawMax);
    }

    [Fact]
    public void Ignora_amostras_depois_de_concluir()
    {
        var (cal, t) = NewCal();
        t = Feed(cal, t, 0, 1500);
        t = Feed(cal, t, 65535, 1500);
        t = Feed(cal, t, 100, 3000);
        Assert.Equal(65535, cal.RawMax);
        Assert.Equal(0, cal.RawMin);
    }
}
