using BrakeTrainer.Core.Calibration;
using BrakeTrainer.Core.Input;
using BrakeTrainer.Core.Recording;
using BrakeTrainer.Core.Training;
using Xunit;

namespace BrakeTrainer.Tests;

public class BrakeRecordingTests
{
    private const long Freq = 1_000_000; // 1 tick = 1 µs

    private static PedalSample S(long tsMicros, int raw) => new(tsMicros, [raw]);

    [Fact]
    public void Ignora_amostras_antes_do_inicio_e_grava_tempo_relativo()
    {
        var rec = new BrakeRecording(0, startTicks: 1_000_000, Freq, durationSeconds: 3);
        Assert.False(rec.TryCapture(S(900_000, 10)));  // antes do início
        Assert.True(rec.TryCapture(S(1_000_000, 20)));
        Assert.True(rec.TryCapture(S(1_500_000, 30)));

        var data = rec.ReadFrom(0);
        Assert.Equal(2, data.Count);
        Assert.Equal(0.0, data[0].T, 6);
        Assert.Equal(0.5, data[1].T, 6);
        Assert.Equal(30, data[1].Raw);
    }

    [Fact]
    public void Encerra_sozinha_depois_da_duracao_mais_tolerancia()
    {
        var rec = new BrakeRecording(0, 0, Freq, durationSeconds: 1);
        Assert.True(rec.TryCapture(S(900_000, 1)));
        Assert.False(rec.TryCapture(S(1_700_000, 1))); // 1,7 s > 1 + 0,5
        Assert.False(rec.IsActive);
    }

    [Fact]
    public void Usa_o_eixo_informado()
    {
        var rec = new BrakeRecording(1, 0, Freq, durationSeconds: 5);
        rec.TryCapture(new PedalSample(100_000, [111, 222]));
        Assert.Equal(222, rec.ReadFrom(0)[0].Raw);
    }

    [Fact]
    public void ReadFrom_retorna_apenas_as_novas_amostras()
    {
        var rec = new BrakeRecording(0, 0, Freq, durationSeconds: 5);
        rec.TryCapture(S(100_000, 1));
        rec.TryCapture(S(200_000, 2));
        Assert.Single(rec.ReadFrom(1));
        Assert.Equal(2, rec.ReadFrom(1)[0].Raw);
    }

    [Fact]
    public void Stop_interrompe_a_gravacao()
    {
        var rec = new BrakeRecording(0, 0, Freq, durationSeconds: 5);
        rec.Stop();
        Assert.False(rec.TryCapture(S(100_000, 1)));
    }
}

public class RecordingExportTests
{
    [Fact]
    public void Exporta_cabecalho_e_uma_linha_por_amostra_com_decimal_virgula()
    {
        var samples = new List<(double, int)> { (0.0, 0), (2.5, 65535) };
        var csv = RecordingExport.ToCsv(samples, AxisCalibration.Default, ReferenceCurve.ProgressiveRamp());
        var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal("tempo_s;pressao_pct;referencia_pct;desvio_pp", lines[0]);
        Assert.Equal(3, lines.Length);
        Assert.Equal("0,000;0,00;0,00;0,00", lines[1]);
        Assert.Equal("2,500;100,00;50,00;50,00", lines[2]);
    }
}
