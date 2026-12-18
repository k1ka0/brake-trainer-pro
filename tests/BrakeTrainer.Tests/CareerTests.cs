using BrakeTrainer.Core.Career;
using Xunit;

namespace BrakeTrainer.Tests;

public class CareerTests
{
    private static readonly DateTime Today = new(2026, 12, 17, 10, 0, 0);

    private static CareerAttempt A(string id, double score, DateTime? when = null) =>
        new(id, "Ex " + id, score, when ?? Today.AddMinutes(-1));

    private static List<CareerAttempt> Repeat(string id, int n, double score, DateTime? start = null)
    {
        var list = new List<CareerAttempt>();
        var t0 = start ?? Today.AddDays(-n);
        for (int i = 0; i < n; i++) list.Add(A(id, score, t0.AddMinutes(i)));
        return list;
    }

    [Fact]
    public void Nivel_sobe_com_dez_tentativas_com_media_70()
    {
        Assert.Equal(Level.Iniciante, CareerEngine.EvaluateLevel(Repeat("a", 9, 90)));
        Assert.Equal(Level.Intermediario, CareerEngine.EvaluateLevel(Repeat("a", 10, 70)));
        Assert.Equal(Level.Iniciante, CareerEngine.EvaluateLevel(Repeat("a", 10, 69)));
    }

    [Fact]
    public void Nivel_avancado_exige_intermediario_e_vinte_tentativas_com_media_80()
    {
        var list = Repeat("a", 10, 75).Concat(Repeat("a", 10, 85, Today.AddDays(-5))).ToList();
        Assert.Equal(Level.Avancado, CareerEngine.EvaluateLevel(list));
    }

    [Fact]
    public void Conquistas_refletem_as_regras()
    {
        var status = CareerEngine.Evaluate(
            [A("a", 95), A("a", 85), A("a", 81), A("a", 82)],
            [new CatalogItem("a", "Ex a")],
            Today);
        Assert.True(status.Achievements.Single(x => x.Key == "primeira").Unlocked);
        Assert.True(status.Achievements.Single(x => x.Key == "excelente").Unlocked);
        Assert.True(status.Achievements.Single(x => x.Key == "consistente").Unlocked);
        Assert.False(status.Achievements.Single(x => x.Key == "dez").Unlocked);
    }

    [Fact]
    public void Tres_dias_seguidos_destrava_a_conquista()
    {
        var list = new List<CareerAttempt>
        {
            A("a", 50, new DateTime(2026, 12, 15, 9, 0, 0)),
            A("a", 50, new DateTime(2026, 12, 16, 9, 0, 0)),
            A("a", 50, new DateTime(2026, 12, 17, 9, 0, 0)),
        };
        var status = CareerEngine.Evaluate(list, [new CatalogItem("a", "Ex a")], Today);
        Assert.True(status.Achievements.Single(x => x.Key == "tres-dias").Unlocked);
    }

    [Fact]
    public void Desafio_do_dia_e_deterministico_e_some_quando_cumprido()
    {
        var catalog = new List<CatalogItem> { new("a", "Ex a"), new("b", "Ex b") };
        var s1 = CareerEngine.Evaluate([], catalog, Today);
        var s2 = CareerEngine.Evaluate([], catalog, Today);
        Assert.Equal(s1.Challenge!.ExerciseId, s2.Challenge!.ExerciseId);
        Assert.False(s1.Challenge!.Completed);

        // Cumpre: tentativa hoje do exercício sorteado com nota acima do alvo (60 no nível inicial)
        var done = CareerEngine.Evaluate(
            [new CareerAttempt(s1.Challenge!.ExerciseId, "x", 70, Today.AddMinutes(-5))],
            catalog, Today);
        Assert.True(done.Challenge!.Completed);
    }

    [Fact]
    public void Recomenda_exercicio_nunca_treinado_e_depois_o_de_menor_media()
    {
        var catalog = new List<CatalogItem> { new("a", "Ex a"), new("b", "Ex b") };
        var untried = CareerEngine.Evaluate([A("a", 90)], catalog, Today);
        Assert.Equal("b", untried.Recommendation!.ExerciseId);

        var weakest = CareerEngine.Evaluate([A("a", 90), A("b", 40)], catalog, Today);
        Assert.Equal("b", weakest.Recommendation!.ExerciseId);
    }

    [Fact]
    public void Sem_catalogo_nao_ha_desafio_nem_recomendacao()
    {
        var status = CareerEngine.Evaluate([], [], Today);
        Assert.Null(status.Challenge);
        Assert.Null(status.Recommendation);
    }
}
