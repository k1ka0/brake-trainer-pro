using BrakeTrainer.Core.Exercises;
using BrakeTrainer.Core.Scoring;
using BrakeTrainer.Core.Training;
using Xunit;

namespace BrakeTrainer.Tests;

public class SortedExerciseTests
{
    private const string AleatorioJson = """
    {"id":"aleatorio","nome":"Aleatório","descricao":"","categoria":"Precisão","dificuldade":"Intermediário",
     "toleranciaPp":3,"erroMedioMaximoPp":10,"desvioMaximoPp":4,"respostaBoaSegundos":1,
     "respostaMaximaSegundos":5,"suavidadeMaximaPpPorSegundo":30,
     "pesos":{"precisao":40,"estabilidade":20,"tempoResposta":15,"suavidade":15,"consistencia":10},
     "tipo":"aleatoria","repeticoes":3,"descansoSegundos":5,
     "sorteio":{"minimo":20,"maximo":80,"quantidade":3,"manterMinimoSegundos":2,"manterMaximoSegundos":4}}
    """;

    private const string ReacaoJson = """
    {"id":"reacao","nome":"Reação","descricao":"","categoria":"Tempo de reação","dificuldade":"Iniciante",
     "toleranciaPp":5,"erroMedioMaximoPp":10,"desvioMaximoPp":4,"respostaBoaSegundos":0.25,
     "respostaMaximaSegundos":1.0,"suavidadeMaximaPpPorSegundo":30,
     "pesos":{"precisao":40,"estabilidade":20,"tempoResposta":15,"suavidade":15,"consistencia":10},
     "tipo":"reacao","reacao":{"esperaMinimaSegundos":1,"esperaMaximaSegundos":3,"alvoPercent":100,"manterSegundos":1}}
    """;

    [Fact]
    public void Sorteio_e_reprodutivel_com_a_mesma_semente()
    {
        var ex = ExerciseLoader.Parse(AleatorioJson);
        var a = ExerciseInstantiator.Instantiate(ex, 42).Concrete.Curve!;
        var b = ExerciseInstantiator.Instantiate(ex, 42).Concrete.Curve!;
        Assert.Equal(a.Select(p => (p.Time, p.Percent)), b.Select(p => (p.Time, p.Percent)));
    }

    [Fact]
    public void Sorteio_usa_alvos_multiplos_de_5_dentro_da_faixa_e_manutencoes_de_2_a_4_s()
    {
        var ex = ExerciseLoader.Parse(AleatorioJson);
        for (int seed = 1; seed <= 30; seed++)
        {
            var curve = ExerciseInstantiator.Instantiate(ex, seed).Concrete.Curve!;
            // Patamares: pares de pontos com mesma pressão (início e fim do patamar)
            var plateaus = curve.Zip(curve.Skip(1))
                .Where(pair => pair.First.Percent == pair.Second.Percent && pair.First.Percent > 0
                               && pair.Second.Time - pair.First.Time >= 1.5) // ignora a rampa entre alvos iguais
                .ToList();
            Assert.Equal(3, plateaus.Count);
            foreach (var (first, second) in plateaus)
            {
                Assert.Equal(0, first.Percent % 5);
                Assert.InRange(first.Percent, 20, 80);
                Assert.InRange(second.Time - first.Time, 2.0, 4.0);
            }
        }
    }

    [Fact]
    public void Sorteios_diferentes_mudam_os_alvos()
    {
        var ex = ExerciseLoader.Parse(AleatorioJson);
        var targets = Enumerable.Range(1, 10)
            .Select(seed => string.Join(",", ExerciseInstantiator.Instantiate(ex, seed).Concrete.Curve!.Select(p => p.Percent)))
            .Distinct()
            .Count();
        Assert.True(targets > 5);
    }

    [Fact]
    public void Reacao_tem_sinal_entre_a_espera_minima_e_maxima_e_pressao_zero_antes()
    {
        var ex = ExerciseLoader.Parse(ReacaoJson);
        for (int seed = 1; seed <= 20; seed++)
        {
            var inst = ExerciseInstantiator.Instantiate(ex, seed);
            Assert.InRange(inst.SignalSeconds!.Value, 1.0, 3.0);
            double before = inst.Concrete.Curve!.Count > 0 ? ValueAt(inst.Concrete, inst.SignalSeconds!.Value - 0.05) : -1;
            Assert.Equal(0, before, 6);
        }
    }

    private static double ValueAt(ExerciseDefinition ex, double t) => ex.ToReferenceCurve().ValueAt(t);

    private static List<(double T, double Pct)> Reaction(double signal, double reactionAt, double hold = 1.0, double target = 100)
    {
        var list = new List<(double, double)>();
        for (int i = 0; i <= 500; i++)
        {
            double t = i * 0.01;
            double pct = t >= reactionAt && t < reactionAt + hold + 0.5 ? target : 0;
            list.Add((t, pct));
        }

        return list;
    }

    [Fact]
    public void Reacao_rapida_tem_tempo_de_resposta_bom()
    {
        var ex = ExerciseLoader.Parse(ReacaoJson);
        var session = new ExerciseSession(ex);
        var inst = new ExerciseInstantiator.Instance(ex, 2.0);
        var attempt = session.Record(Reaction(2.0, reactionAt: 2.2), inst);
        // Grade de 10 ms: a medida pode sair 0,01 s acima do instante real.
        Assert.InRange(attempt.Score.Metrics.ResponseSeconds!.Value, 0.19, 0.22);
        Assert.Contains(attempt.Score.Tips, t => t.StartsWith("Tempo de reação:"));
    }

    [Fact]
    public void Falso_inicio_zera_o_tempo_de_resposta()
    {
        var ex = ExerciseLoader.Parse(ReacaoJson);
        var session = new ExerciseSession(ex);
        var inst = new ExerciseInstantiator.Instance(ex, 2.0);
        // pressiona em 1,0 s, antes do sinal em 2,0 s
        var attempt = session.Record(Reaction(2.0, reactionAt: 1.0), inst);
        Assert.Equal(0, attempt.Score.Indicators.Single(i => i.Key == "tempoResposta").Score!.Value, 6);
        Assert.Contains(attempt.Score.Tips, t => t.Contains("falso início"));
    }

    [Fact]
    public void Reacao_sem_resposta_nao_quebra()
    {
        var ex = ExerciseLoader.Parse(ReacaoJson);
        var session = new ExerciseSession(ex);
        var inst = new ExerciseInstantiator.Instance(ex, 2.0);
        var attempt = session.Record(Reaction(2.0, reactionAt: 99), inst);
        Assert.Equal(0, attempt.Score.Total!.Value, 6);
    }

    [Fact]
    public void Ajustes_do_usuario_sao_aplicados_e_validados()
    {
        var ex = ExerciseLoader.Parse(AleatorioJson);
        var adjusted = ExerciseOverrides.Apply(ex, new ExerciseOverride(ToleranciaPp: 5, Repeticoes: 2, DescansoSegundos: 10));
        Assert.Equal(5, adjusted.TolerancePp);
        Assert.Equal(2, adjusted.Repetitions);
        Assert.Equal(10, adjusted.RestSeconds);
        Assert.Throws<InvalidDataException>(() => ExerciseOverrides.Apply(ex, new ExerciseOverride(Repeticoes: 0)));
    }

    [Fact]
    public void Ajustes_sao_salvos_separados_do_json_original()
    {
        string dir = Path.Combine(Path.GetTempPath(), "btp-ov-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new ExerciseOverridesStore(Path.Combine(dir, "ajustes.json"));
            store.Save(new Dictionary<string, ExerciseOverride> { ["reacao"] = new(ToleranciaPp: 7) });
            Assert.Equal(7, store.Load()["reacao"].ToleranciaPp);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Os_20_exercicios_da_especificacao_carregam_e_validam()
    {
        string dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "BrakeTrainer.App", "Exercises"));
        if (!Directory.Exists(dir))
        {
            dir = Path.Combine(AppContext.BaseDirectory, "Exercises");
        }

        var all = ExerciseLoader.LoadDirectory(dir);
        var ids = all.Select(e => e.Id).ToHashSet();
        // O exercício 6 é anterior à numeração e mantém o id original (não separa o histórico já gravado).
        for (int n = 1; n <= 20; n++)
        {
            bool found = n == 6
                ? ids.Contains("frenagem-progressiva-5s")
                : ids.Any(id => id.StartsWith($"ex{n:00}-"));
            Assert.True(found, $"Exercício {n} da especificação não encontrado.");
        }

        Assert.Equal(all.Count, ids.Count);
        Assert.Contains(all, e => e.IsRandom);
        Assert.Equal(5, all.Count(e => e.IsReaction));
    }
}
