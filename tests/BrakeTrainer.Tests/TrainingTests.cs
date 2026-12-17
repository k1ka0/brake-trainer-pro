using BrakeTrainer.Core.Training;
using Xunit;

namespace BrakeTrainer.Tests;

public class ReferenceCurveTests
{
    [Fact]
    public void Interpola_linearmente_entre_pontos()
    {
        var c = ReferenceCurve.Hold60();
        Assert.Equal(0, c.ValueAt(0), 6);
        Assert.Equal(30, c.ValueAt(0.25), 6);   // meio da rampa de 0 a 60 em 0,5 s
        Assert.Equal(60, c.ValueAt(2), 6);      // patamar
        Assert.Equal(30, c.ValueAt(3.75), 6);   // meio da soltura de 60 a 0 entre 3,5 s e 4 s
    }

    [Fact]
    public void Fora_do_intervalo_vale_o_primeiro_ou_o_ultimo_ponto()
    {
        var c = ReferenceCurve.ProgressiveRamp();
        Assert.Equal(0, c.ValueAt(-1), 6);
        Assert.Equal(100, c.ValueAt(99), 6);
        Assert.Equal(5, c.Duration, 6);
    }

    [Fact]
    public void Curva_regressiva_desce_de_100_para_0()
    {
        var c = ReferenceCurve.RegressiveRamp();
        Assert.Equal(100, c.ValueAt(0), 6);
        Assert.Equal(50, c.ValueAt(2.5), 6);
        Assert.Equal(0, c.ValueAt(5), 6);
    }

    [Fact]
    public void Rejeita_curva_com_tempos_nao_crescentes()
    {
        Assert.Throws<ArgumentException>(() => new ReferenceCurve("x",
            [new CurvePoint(0, 0), new CurvePoint(2, 50), new CurvePoint(1, 80)]));
    }

    [Fact]
    public void Rejeita_pressao_fora_de_0_a_100()
    {
        Assert.Throws<ArgumentException>(() => new ReferenceCurve("x",
            [new CurvePoint(0, 0), new CurvePoint(1, 120)]));
    }

    [Fact]
    public void Rejeita_curva_que_nao_comeca_em_zero()
    {
        Assert.Throws<ArgumentException>(() => new ReferenceCurve("x",
            [new CurvePoint(1, 0), new CurvePoint(2, 50)]));
    }
}

public class DeviationTests
{
    [Theory]
    [InlineData(60, 60, DeviationZone.Inside)]
    [InlineData(62.9, 60, DeviationZone.Inside)]
    [InlineData(63.5, 60, DeviationZone.Above)]
    [InlineData(56.9, 60, DeviationZone.Below)]
    [InlineData(57, 60, DeviationZone.Inside)]
    public void Classifica_pela_tolerancia_de_3_pontos(double actual, double ideal, DeviationZone expected)
    {
        Assert.Equal(expected, Deviation.Classify(actual, ideal, 3));
    }

    [Fact]
    public void Resumo_calcula_erro_medio_e_tempo_dentro_da_tolerancia()
    {
        // erros: 1, 2, 10, 0 => média 3,25; dentro de 3 pontos: 3 de 4 amostras = 75%
        var pairs = new (double, double)[] { (61, 60), (62, 60), (70, 60), (60, 60) };
        var s = TrialSummaryCalculator.Summarize(pairs, 3);
        Assert.Equal(4, s.Samples);
        Assert.Equal(3.25, s.MeanAbsoluteError, 6);
        Assert.Equal(75, s.PercentInsideTolerance, 6);
    }

    [Fact]
    public void Resumo_vazio_nao_quebra()
    {
        var s = TrialSummaryCalculator.Summarize(Array.Empty<(double, double)>(), 3);
        Assert.Equal(0, s.Samples);
    }
}
