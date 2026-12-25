using BrakeTrainer.Core.Persistence;
using BrakeTrainer.Core.Training;
using Xunit;

namespace BrakeTrainer.Tests;

public class CurveAdviceTests
{
    private static StoredAttempt Attempt(long id, Func<double, double> pressure)
    {
        var samples = new List<(double, double, double)>();
        for (int i = 0; i <= 600; i++)
        {
            double t = i / 100.0;
            samples.Add((t, pressure(t), 60));
        }

        return new StoredAttempt(id, DateTime.Now, 50, samples);
    }

    private static StoredAttempt Good(long id) => Attempt(id, _ => 60);
    private static StoredAttempt LateStart(long id) => Attempt(id, t => t < 2.5 ? 0 : 60);

    [Fact]
    public void Erro_repetido_em_metade_das_tentativas_vira_recomendacao()
    {
        var h = new CurveHistory("Frenagem 3", 3, false, new[] { LateStart(1), LateStart(2), LateStart(3), Good(4) });
        // Começar tarde também deixa a pressão abaixo da curva no intervalo: as duas recomendações são legítimas.
        var advice = CurveAdviceBuilder.Build(new[] { h });
        var late = Assert.Single(advice, x => x.Kind == DiagnosisKind.ComecoTardio);
        Assert.Equal(3, late.Count);
        Assert.Equal(4, late.Total);
        Assert.Contains("tarde", late.Text);
        Assert.Contains("3 de 4", late.Text);
    }

    [Fact]
    public void Tentativa_ruim_isolada_nao_gera_recomendacao()
    {
        var h = new CurveHistory("Frenagem 3", 3, false, new[] { Good(1), Good(2), LateStart(3), Good(4) });
        Assert.Empty(CurveAdviceBuilder.Build(new[] { h }));
    }

    [Fact]
    public void Curva_com_poucas_tentativas_nao_gera_recomendacao()
    {
        var h = new CurveHistory("Frenagem 3", 3, false, new[] { LateStart(1), LateStart(2) });
        Assert.Empty(CurveAdviceBuilder.Build(new[] { h }));
    }

    [Fact]
    public void Exercicio_de_reacao_fica_de_fora()
    {
        var h = new CurveHistory("Reação", 3, true, new[] { LateStart(1), LateStart(2), LateStart(3) });
        Assert.Empty(CurveAdviceBuilder.Build(new[] { h }));
    }

    [Fact]
    public void Limita_o_numero_de_recomendacoes()
    {
        var many = Enumerable.Range(0, 5).Select(i => new CurveHistory($"Curva {i}", 3, false,
            new[] { LateStart(1), LateStart(2), LateStart(3) })).ToList();
        Assert.Equal(CurveAdviceBuilder.MinAttempts > 0 ? 3 : 0, CurveAdviceBuilder.Build(many).Count);
    }
}
