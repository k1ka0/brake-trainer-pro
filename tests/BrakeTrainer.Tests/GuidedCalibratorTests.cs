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
    public void Comeca_pedindo_o_curso_total()
    {
        var (cal, _) = NewCal();
        Assert.Equal(CalibrationPhase.Full, cal.Phase);
    }

    [Fact]
    public void Pisar_ate_o_fim_e_soltar_define_100_e_0_por_cento()
    {
        var (cal, t) = NewCal();
        t = Feed(cal, t, 65535, 1500);
        Assert.Equal(CalibrationPhase.Rest, cal.Phase);
        Assert.Equal(65535, cal.RawMax);

        t = Feed(cal, t, 0, 1500);
        Assert.Equal(CalibrationPhase.Done, cal.Phase);
        Assert.Equal(0, cal.RawMin);
    }

    [Fact]
    public void Funciona_igual_para_sensor_que_diminui_ao_pisar()
    {
        // Mesmo procedimento: pisa até o fim (lê 5000) e solta (lê 60000).
        var (cal, t) = NewCal();
        t = Feed(cal, t, 5000, 1500);
        t = Feed(cal, t, 60000, 1500);
        Assert.Equal(CalibrationPhase.Done, cal.Phase);
        Assert.Equal(5000, cal.RawMax);
        Assert.Equal(60000, cal.RawMin);
    }

    [Fact]
    public void Nao_aceita_curso_total_com_sinal_oscilando()
    {
        var (cal, t) = NewCal();
        t = Feed(cal, t, 20000, 2000, noise: 5000);
        Assert.Equal(CalibrationPhase.Full, cal.Phase);
    }

    [Fact]
    public void Aceita_curso_total_com_ruido_pequeno_do_sensor()
    {
        var (cal, t) = NewCal();
        t = Feed(cal, t, 60000, 1500, noise: 200);
        Assert.Equal(CalibrationPhase.Rest, cal.Phase);
        Assert.InRange(cal.RawMax, 59800, 60200);
    }

    [Fact]
    public void Nao_aceita_soltar_sem_deslocamento_minimo()
    {
        var (cal, t) = NewCal();
        // Pisou só um pouco (2%): não conta como curso total.
        t = Feed(cal, t, 1300, 1500);
        Assert.Equal(CalibrationPhase.Rest, cal.Phase);
        // Soltou sem ter deslocamento de 5%: continua aguardando o repouso.
        t = Feed(cal, t, 1000, 2000);
        Assert.Equal(CalibrationPhase.Rest, cal.Phase);
    }

    [Fact]
    public void Ignora_amostras_depois_de_concluir()
    {
        var (cal, t) = NewCal();
        t = Feed(cal, t, 65535, 1500);
        t = Feed(cal, t, 0, 1500);
        t = Feed(cal, t, 100, 3000);
        Assert.Equal(65535, cal.RawMax);
        Assert.Equal(0, cal.RawMin);
    }
}
