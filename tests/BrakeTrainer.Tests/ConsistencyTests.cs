using BrakeTrainer.Core.Scoring;
using Xunit;

namespace BrakeTrainer.Tests;

public class ConsistencyScoreTests
{
    private static List<(double T, double Pct)> Curve(Func<double, double> f, double seconds = 3)
    {
        var list = new List<(double, double)>();
        for (int i = 0; i <= (int)(seconds * 100); i++)
        {
            double t = i / 100.0;
            list.Add((t, f(t)));
        }

        return list;
    }

    [Fact]
    public void Dez_repeticoes_iguais_dao_nota_maxima()
    {
        var attempts = Enumerable.Range(0, 10).Select(_ => (IReadOnlyList<(double T, double Pct)>)Curve(t => Math.Min(80, t * 80))).ToList();
        var r = ConsistencyScore.Compute(attempts, 3)!;
        Assert.Equal(100, r.Grade, 6);
        Assert.Equal(0, r.MeanRmsPp, 6);
    }

    [Fact]
    public void Desvio_de_dez_pontos_em_torno_da_media_da_nota_cinquenta()
    {
        // Metade sobe 10 pp acima da média, metade 10 pp abaixo, durante todo o tempo.
        var up = (IReadOnlyList<(double T, double Pct)>)Curve(t => 60);
        var down = (IReadOnlyList<(double T, double Pct)>)Curve(t => 40);
        var attempts = new List<IReadOnlyList<(double T, double Pct)>> { up, down, up, down };
        var r = ConsistencyScore.Compute(attempts, 3)!;
        Assert.Equal(10, r.MeanRmsPp, 2);
        Assert.Equal(50, r.Grade, 2);
    }

    [Fact]
    public void Desvio_grande_zera_a_nota()
    {
        var a = (IReadOnlyList<(double T, double Pct)>)Curve(t => 0);
        var b = (IReadOnlyList<(double T, double Pct)>)Curve(t => 100);
        var r = ConsistencyScore.Compute(new[] { a, b }, 3)!;
        Assert.Equal(0, r.Grade, 6);
    }

    [Fact]
    public void Menos_de_duas_tentativas_nao_tem_nota()
    {
        Assert.Null(ConsistencyScore.Compute(new[] { (IReadOnlyList<(double T, double Pct)>)Curve(t => 50) }, 3));
    }

    [Fact]
    public void Amostras_com_tempos_diferentes_sao_comparadas_no_mesmo_instante()
    {
        // Mesma curva, mas uma tentativa foi amostrada a cada 10 ms e a outra a cada 20 ms.
        var fine = (IReadOnlyList<(double T, double Pct)>)Curve(t => t * 30, 2);
        var coarse = new List<(double T, double Pct)>();
        for (int i = 0; i <= 100; i++) coarse.Add((i * 0.02, i * 0.02 * 30));
        var r = ConsistencyScore.Compute(new IReadOnlyList<(double T, double Pct)>[] { fine, coarse }, 2)!;
        Assert.True(r.Grade > 99, $"nota {r.Grade}");
    }
}
