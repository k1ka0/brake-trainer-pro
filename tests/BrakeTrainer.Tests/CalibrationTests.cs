using BrakeTrainer.Core.Calibration;
using Xunit;

namespace BrakeTrainer.Tests;

public class CalibrationTests
{
    [Fact]
    public void Extremos_do_curso_viram_0_e_100_por_cento()
    {
        var c = new AxisCalibration(0, 65535);
        Assert.Equal(0, c.Percent(0), 6);
        Assert.Equal(100, c.Percent(65535), 6);
    }

    [Fact]
    public void Meio_do_curso_vira_50_por_cento()
    {
        var c = new AxisCalibration(0, 65535);
        Assert.Equal(50, c.Percent(32768), 0);
    }

    [Fact]
    public void Valores_fora_da_faixa_sao_limitados()
    {
        var c = new AxisCalibration(1000, 5000);
        Assert.Equal(0, c.Percent(0), 6);
        Assert.Equal(100, c.Percent(99999), 6);
    }

    [Fact]
    public void Repouso_com_valor_nao_zero_load_cell_funciona()
    {
        // Célula de carga: repouso lê 3000, curso total lê 40000.
        var c = new AxisCalibration(3000, 40000);
        Assert.Equal(0, c.Percent(3000), 6);
        Assert.Equal(50, c.Percent(21500), 6);
        Assert.Equal(100, c.Percent(40000), 6);
    }

    [Fact]
    public void Zona_morta_inicial_ignora_o_comeco_e_reescala()
    {
        // 10% ignorados no início: 5% bruto => 0%, 55% bruto => 50%.
        var c = new AxisCalibration(0, 100, DeadzoneLow: 0.10);
        Assert.Equal(0, c.Percent(5), 6);
        Assert.Equal(50, c.Percent(55), 6);
        Assert.Equal(100, c.Percent(100), 6);
    }

    [Fact]
    public void Zona_morta_final_satura_em_100_antes_do_fim()
    {
        var c = new AxisCalibration(0, 100, DeadzoneHigh: 0.20);
        Assert.Equal(100, c.Percent(80), 6);
        Assert.Equal(50, c.Percent(40), 6);
    }

    [Fact]
    public void Inversao_troca_o_sentido()
    {
        var c = new AxisCalibration(0, 100, Inverted: true);
        Assert.Equal(100, c.Percent(0), 6);
        Assert.Equal(0, c.Percent(100), 6);
    }

    [Fact]
    public void Faixa_bruta_invertida_tambem_funciona()
    {
        // RawMin > RawMax: o eixo sobe ao soltar; a conta continua correta.
        var c = new AxisCalibration(100, 0);
        Assert.Equal(0, c.Percent(100), 6);
        Assert.Equal(100, c.Percent(0), 6);
    }

    [Fact]
    public void Validacao_rejeita_faixa_vazia()
    {
        Assert.Throws<ArgumentException>(() => new AxisCalibration(5, 5).Validate());
    }

    [Fact]
    public void Validacao_rejeita_zonas_mortas_que_somam_100()
    {
        Assert.Throws<ArgumentException>(() => new AxisCalibration(0, 100, 0.6, 0.4).Validate());
    }
}
