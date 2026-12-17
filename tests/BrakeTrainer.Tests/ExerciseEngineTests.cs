using BrakeTrainer.Core.Calibration;
using BrakeTrainer.Core.Exercises;
using BrakeTrainer.Core.Input;
using BrakeTrainer.Core.Recording;
using BrakeTrainer.Core.Scoring;
using BrakeTrainer.Core.Training;
using Xunit;

namespace BrakeTrainer.Tests;

public class CurveExerciseTests
{
    private const string RampaJson = """
    {"id":"rampa","nome":"Rampa","descricao":"","categoria":"","dificuldade":"",
     "toleranciaPp":5,"erroMedioMaximoPp":10,"desvioMaximoPp":4,"respostaBoaSegundos":1,
     "respostaMaximaSegundos":5,"suavidadeMaximaPpPorSegundo":30,
     "pesos":{"precisao":40,"estabilidade":20,"tempoResposta":15,"suavidade":15,"consistencia":10},
     "tipo":"curva","curva":[{"tempo":0,"pressao":0},{"tempo":5,"pressao":100}],
     "repeticoes":3,"descansoSegundos":5}
    """;

    private static readonly ExerciseDefinition Ex = ExerciseLoader.Parse(RampaJson);

    private static List<(double T, double Pct)> Make(Func<double, double> f)
    {
        var list = new List<(double, double)>();
        for (int i = 0; i <= 500; i++) list.Add((i * 0.01, f(i * 0.01)));
        return list;
    }

    [Fact]
    public void Curva_seguida_com_precisao_tem_nota_alta()
    {
        var r = ExerciseScorer.Score(Make(t => 20 * t), Ex);
        Assert.InRange(r.Total!.Value, 98, 100);
        Assert.Null(r.Indicators.Single(i => i.Key == "tempoResposta").Score);
        Assert.Equal(100, r.Metrics.PercentInsideTolerance!.Value, 1);
    }

    [Fact]
    public void Vies_de_2_pp_reduz_a_precisao_para_0_8()
    {
        var r = ExerciseScorer.Score(Make(t => 20 * t + 2), Ex);
        Assert.Equal(0.8, r.Indicators.Single(i => i.Key == "precisao").Score!.Value, 2);
    }

    [Fact]
    public void Pressao_que_ignora_a_curva_zera_o_tempo_dentro_da_tolerancia()
    {
        // Só o começo da rampa (20·t ≤ 5, t ≤ 0,25 s) fica a 5 pp do zero: ~5% do tempo.
        var r = ExerciseScorer.Score(Make(_ => 0), Ex);
        Assert.InRange(r.Metrics.PercentInsideTolerance!.Value, 4, 7);
    }

    [Fact]
    public void Curva_invalida_e_rejeitada()
    {
        string json = RampaJson.Replace("\"tempo\":0,\"pressao\":0", "\"tempo\":1,\"pressao\":0");
        Assert.Throws<InvalidDataException>(() => ExerciseLoader.Parse(json));
    }

    [Fact]
    public void Tipo_desconhecido_e_rejeitado()
    {
        string json = RampaJson.Replace("\"tipo\":\"curva\"", "\"tipo\":\"inventado\"");
        Assert.Throws<InvalidDataException>(() => ExerciseLoader.Parse(json));
    }

    [Fact]
    public void Exercicio_da_pasta_do_app_carrega_com_repeticoes()
    {
        string dir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "BrakeTrainer.App", "Exercises");
        var list = ExerciseLoader.LoadDirectory(Path.GetFullPath(dir));
        Assert.Contains(list, e => e.Id == "frenagem-progressiva-5s" && e.IsCurve && e.Repetitions == 3);
        Assert.Contains(list, e => e.Id == "pressao-fixa-60" && !e.IsCurve && e.RestSeconds == 5);
    }
}

public class BrakeRecordingPauseTests
{
    private const long Freq = 1_000_000;

    [Fact]
    public void Pausa_descarta_amostras_e_mantem_a_linha_do_tempo()
    {
        var rec = new BrakeRecording(0, 0, Freq, durationSeconds: 10);
        rec.TryCapture(new PedalSample(1_000_000, [100]));      // t = 1,0
        rec.Pause(1_500_000);
        Assert.False(rec.TryCapture(new PedalSample(1_700_000, [200]))); // pausada
        rec.Resume(3_000_000);                                  // pausou por 1,5 s
        rec.TryCapture(new PedalSample(3_500_000, [300]));      // ativo de novo: t = 2,0 (1,5 s pausados não contam)

        var data = rec.ReadFrom(0);
        Assert.Equal(2, data.Count);
        Assert.Equal(1.0, data[0].T, 6);
        Assert.Equal(2.0, data[1].T, 6);
        Assert.Equal(300, data[1].Raw);
    }
}

public class ExerciseSessionTests
{
    private static List<(double T, double Pct)> Make(Func<double, double> f)
    {
        var list = new List<(double, double)>();
        for (int i = 0; i <= 500; i++) list.Add((i * 0.01, f(i * 0.01)));
        return list;
    }

    [Fact]
    public void Sessao_registra_tentativas_e_aplica_consistencia_a_partir_da_segunda()
    {
        var ex = ExerciseLoader.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "BrakeTrainer.App", "Exercises", "frenagem-progressiva-5s.json")));
        var session = new ExerciseSession(ex);
        Assert.Equal(3, session.Repetitions);

        var first = session.Record(Make(t => 20 * t));            // erro ~0
        Assert.Null(first.Score.Indicators.Single(i => i.Key == "consistencia").Score);

        var second = session.Record(Make(t => 20 * t + 4));       // erro 4 pp
        Assert.NotNull(second.Score.Indicators.Single(i => i.Key == "consistencia").Score);
        Assert.Equal(2, session.Attempts.Count);
        Assert.True(session.HasRemainingAttempts);

        session.Record(Make(t => 20 * t));
        Assert.False(session.HasRemainingAttempts);
        Assert.Contains("Média", session.Summary());
    }
}
