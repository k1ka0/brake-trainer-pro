using BrakeTrainer.Core.Exercises;
using BrakeTrainer.Core.Scoring;
using Xunit;

namespace BrakeTrainer.Tests;

public class FixedPressureScorerTests
{
    private const string PressaoFixaJson = """
    {
      "id": "pressao-fixa-60",
      "nome": "Pressão fixa 60%",
      "descricao": "teste",
      "categoria": "Precisão",
      "dificuldade": "Iniciante",
      "duracaoSegundos": 3,
      "janelaRespostaSegundos": 5,
      "pressaoAlvo": 60,
      "toleranciaPp": 3,
      "erroMedioMaximoPp": 10,
      "desvioMaximoPp": 4,
      "respostaBoaSegundos": 1,
      "respostaMaximaSegundos": 5,
      "suavidadeMaximaPpPorSegundo": 30,
      "pesos": { "precisao": 40, "estabilidade": 20, "tempoResposta": 15, "suavidade": 15, "consistencia": 10 }
    }
    """;

    private static readonly ExerciseDefinition Ex = ExerciseLoader.Parse(PressaoFixaJson);

    /// <summary>Gera amostras a 100 Hz de 0 a 8 s a partir de uma função pressão(t).</summary>
    private static List<(double T, double Pct)> Make(Func<double, double> f)
    {
        var list = new List<(double, double)>();
        for (int i = 0; i <= 800; i++)
        {
            double t = i * 0.01;
            list.Add((t, f(t)));
        }

        return list;
    }

    private static double Indicator(ScoreResult r, string key) =>
        r.Indicators.Single(i => i.Key == key).Score!.Value;

    [Fact]
    public void Execucao_perfeita_tem_nota_maxima()
    {
        var r = FixedPressureScorer.Score(Make(t => t < 0.5 ? 0 : 60), Ex);
        Assert.InRange(r.Total!.Value, 99.9, 100.0);
        Assert.Equal(0.5, r.Metrics.ResponseSeconds!.Value, 6);
    }

    [Fact]
    public void Erro_constante_de_2_pp_reduz_so_a_precisao()
    {
        // Precisão = 1 − 2/10 = 0,8; demais indicadores = 1. Nota = (40×0,8 + 20 + 15 + 15) / 90 × 100 = 91,1
        var r = FixedPressureScorer.Score(Make(t => t < 0.5 ? 0 : 62), Ex);
        Assert.Equal(0.8, Indicator(r, "precisao"), 2);
        Assert.Equal(1.0, Indicator(r, "estabilidade"), 2);
        Assert.Equal(91.1, r.Total!.Value, 1);
    }

    [Fact]
    public void Oscilacao_reduz_a_estabilidade()
    {
        // 58 e 62 alternando: desvio padrão ≈ 2 pp; estabilidade = 1 − 2/4 = 0,5
        var r = FixedPressureScorer.Score(Make(t => t < 0.5 ? 0 : (((int)Math.Round(t * 100)) % 2 == 0 ? 58 : 62)), Ex);
        double stab = Indicator(r, "estabilidade");
        Assert.InRange(stab, 0.35, 0.65);
        Assert.InRange(r.Metrics.StdDevPp!.Value, 1.7, 2.3);
    }

    [Fact]
    public void Resposta_atrasada_perde_pontos_linearmente()
    {
        // Atinge o alvo em 3 s: resposta = 1 − (3 − 1) / (5 − 1) = 0,5
        var r = FixedPressureScorer.Score(Make(t => t < 3.0 ? 0 : 60), Ex);
        Assert.Equal(0.5, Indicator(r, "tempoResposta"), 2);
        Assert.Equal(3.0, r.Metrics.ResponseSeconds!.Value, 2);
    }

    [Fact]
    public void Nunca_atingir_o_alvo_da_zero()
    {
        var r = FixedPressureScorer.Score(Make(_ => 20), Ex);
        Assert.Equal(0, r.Total!.Value, 6);
        Assert.Null(r.Metrics.MeanErrorPp);
        Assert.Contains(r.Tips, t => t.Contains("não chegou"));
    }

    [Fact]
    public void Consistencia_entra_com_duas_tentativas()
    {
        // Erros médios 1 e 3 => desvio padrão 1 => consistência = 1 − 1/10 = 0,9
        // Nota = (40 + 20 + 15 + 15 + 10×0,9) / 100 × 100 = 99
        var r = FixedPressureScorer.Score(Make(t => t < 0.5 ? 0 : 60), Ex, new[] { 1.0, 3.0 });
        Assert.Equal(0.9, Indicator(r, "consistencia"), 6);
        Assert.Equal(99.0, r.Total!.Value, 1);
    }

    [Fact]
    public void Sem_duas_tentativas_consistencia_fica_fora_da_conta()
    {
        var r = FixedPressureScorer.Score(Make(t => t < 0.5 ? 0 : 60), Ex, new[] { 1.0 });
        Assert.Null(r.Indicators.Single(i => i.Key == "consistencia").Score);
    }

    [Fact]
    public void Soltar_o_pedal_no_meio_derruba_a_nota()
    {
        // Atinge 60% e solta em 2 s: metade da manutenção fica em 0%
        var r = FixedPressureScorer.Score(Make(t => t < 0.5 ? 0 : t < 2.0 ? 60 : 0), Ex);
        Assert.True(r.Total!.Value < 40, $"nota {r.Total}");
        Assert.Equal(0, Indicator(r, "precisao"), 2);
    }

    [Fact]
    public void Ruido_pontual_nao_pesa_por_causa_da_mediana()
    {
        // Um pico isolado de 90% no meio da manutenção é filtrado pela mediana móvel
        var r = FixedPressureScorer.Score(Make(t => Math.Abs(t - 2.0) < 0.005 ? 90 : (t < 0.5 ? 0 : 60)), Ex);
        Assert.Equal(1.0, Indicator(r, "estabilidade"), 2);
        Assert.InRange(r.Total!.Value, 99.0, 100.0);
    }
}

public class ExerciseLoaderTests
{
    [Fact]
    public void Carrega_exercicio_valido()
    {
        var ex = ExerciseLoader.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "BrakeTrainer.App", "Exercises", "pressao-fixa-60.json")));
        Assert.Equal("pressao-fixa-60", ex.Id);
        Assert.Equal(60, ex.TargetPercent);
        Assert.Equal(8, ex.TotalSeconds, 6);
    }

    [Fact]
    public void Rejeita_pesos_zerados()
    {
        string json = """
        {"id":"x","nome":"x","descricao":"","categoria":"","dificuldade":"","duracaoSegundos":3,
         "janelaRespostaSegundos":5,"pressaoAlvo":60,"toleranciaPp":3,"erroMedioMaximoPp":10,
         "desvioMaximoPp":4,"respostaBoaSegundos":1,"respostaMaximaSegundos":5,
         "suavidadeMaximaPpPorSegundo":30,
         "pesos":{"precisao":0,"estabilidade":0,"tempoResposta":0,"suavidade":0,"consistencia":0}}
        """;
        Assert.Throws<InvalidDataException>(() => ExerciseLoader.Parse(json));
    }

    [Fact]
    public void Rejeita_alvo_fora_de_0_a_100()
    {
        string json = """
        {"id":"x","nome":"x","duracaoSegundos":3,"janelaRespostaSegundos":5,"pressaoAlvo":150,
         "toleranciaPp":3,"erroMedioMaximoPp":10,"desvioMaximoPp":4,"respostaBoaSegundos":1,
         "respostaMaximaSegundos":5,"suavidadeMaximaPpPorSegundo":30,
         "pesos":{"precisao":1,"estabilidade":1,"tempoResposta":1,"suavidade":1,"consistencia":1}}
        """;
        Assert.Throws<InvalidDataException>(() => ExerciseLoader.Parse(json));
    }

    [Fact]
    public void JSON_quebrado_gera_erro_claro()
    {
        Assert.Throws<InvalidDataException>(() => ExerciseLoader.Parse("{ quebrado"));
    }
}
