using BrakeTrainer.Core.Calibration;
using BrakeTrainer.Core.Exercises;
using BrakeTrainer.Core.Persistence;
using BrakeTrainer.Core.Scoring;
using Xunit;

namespace BrakeTrainer.Tests;

public class PersistenceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "btp-db-" + Guid.NewGuid().ToString("N"));
    private readonly string _path;

    public PersistenceTests()
    {
        _path = Path.Combine(_dir, "brake-trainer.db");
    }

    public void Dispose()
    {
        // Limpeza de arquivos temporários: falha aqui não deve mascarar o resultado do teste.
        try
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private static ScoreResult Score(double total) => new(
        total,
        [new IndicatorScore("precisao", "Precisão", 0.8, 40), new IndicatorScore("consistencia", "Consistência", null, 10)],
        new ScoreMetrics(2.0, 0.5, 0.9, 12.0, 88.0),
        ["Erro médio de 2,0 pp."]);

    private static List<(double T, double Pressure, double Reference)> Samples(double seconds)
    {
        var list = new List<(double, double, double)>();
        for (double t = 0; t <= seconds; t += 0.001) list.Add((t, 50, 60));
        return list;
    }

    private static ExerciseDefinition Pressao() => ExerciseLoader.Parse("""
        {"id":"pressao-fixa-60","nome":"Pressão fixa 60%","categoria":"Precisão","dificuldade":"Iniciante",
         "duracaoSegundos":3,"janelaRespostaSegundos":5,"pressaoAlvo":60,"toleranciaPp":3,
         "erroMedioMaximoPp":10,"desvioMaximoPp":4,"respostaBoaSegundos":1,"respostaMaximaSegundos":5,
         "suavidadeMaximaPpPorSegundo":30,
         "pesos":{"precisao":40,"estabilidade":20,"tempoResposta":15,"suavidade":15,"consistencia":10}}
        """);

    [Fact]
    public void Migracao_e_idempotente()
    {
        using (var db = BrakeDatabase.Open(_path)) Assert.Equal(3, db.SchemaVersion);
        using (var db = BrakeDatabase.Open(_path)) Assert.Equal(3, db.SchemaVersion);
    }

    [Fact]
    public void Grava_sessao_tentativa_e_amostras_a_100_hz()
    {
        using var db = BrakeDatabase.Open(_path);
        var repo = new HistoryRepository(db);
        long user = repo.EnsureUser("Kiko");
        long dev = repo.EnsureDevice("guid-1", "SIMSONN Plus", 0xDDFD, 0x6010);
        long cal = repo.SaveCalibration(dev, PedalKind.LoadCell, new AxisCalibration(0, 65535));
        var ex = Pressao();
        repo.EnsureExercise(ex);
        long session = repo.StartSession(user, dev, cal, ex.Id, ex.Name, new DateTime(2026, 12, 17, 10, 0, 0));

        long attempt = repo.SaveAttempt(session, 1, Score(91.1), Samples(1.0), new DateTime(2026, 12, 17, 10, 1, 0));

        var list = repo.ListAttempts();
        Assert.Single(list);
        Assert.Equal(91.1, list[0].Score!.Value, 6);
        Assert.Equal("SIMSONN Plus", list[0].Pedal);
        Assert.Equal(2, list[0].Indicators.Count);
        Assert.Equal("Erro médio de 2,0 pp.", list[0].Tips[0]);
        // 1 kHz por 1 s, guardado a 100 Hz: ~101 amostras
        Assert.InRange(repo.CountSamples(attempt), 99, 103);
    }

    [Fact]
    public void Tentativa_sem_nota_e_aceita()
    {
        using var db = BrakeDatabase.Open(_path);
        var repo = new HistoryRepository(db);
        long user = repo.EnsureUser("Kiko");
        long session = repo.StartSession(user, null, null, null, "Curva livre", DateTime.Now);
        repo.SaveAttempt(session, 1, null, Samples(0.5), DateTime.Now);
        var list = repo.ListAttempts();
        Assert.Null(list[0].Score);
        Assert.Empty(list[0].Indicators);
    }

    [Fact]
    public void Filtra_por_exercicio_e_por_periodo()
    {
        using var db = BrakeDatabase.Open(_path);
        var repo = new HistoryRepository(db);
        long user = repo.EnsureUser("Kiko");
        var ex = Pressao();
        repo.EnsureExercise(ex);
        long a = repo.StartSession(user, null, null, ex.Id, ex.Name, DateTime.Now);
        long b = repo.StartSession(user, null, null, null, "Curva livre", DateTime.Now);
        repo.SaveAttempt(a, 1, Score(80), Samples(0.1), new DateTime(2026, 12, 1, 9, 0, 0));
        repo.SaveAttempt(a, 2, Score(90), Samples(0.1), new DateTime(2026, 12, 15, 9, 0, 0));
        repo.SaveAttempt(b, 1, null, Samples(0.1), new DateTime(2026, 12, 16, 9, 0, 0));

        Assert.Equal(2, repo.ListAttempts(new HistoryFilter(ExerciseId: ex.Id)).Count);
        // Tentativas de 15 e 16 de dezembro; a de 1º de dezembro fica de fora.
        Assert.Equal(2, repo.ListAttempts(new HistoryFilter(From: new DateTime(2026, 12, 10))).Count);
        Assert.Equal(3, repo.ListAttempts().Count);
    }

    [Fact]
    public void Recordes_mostram_a_melhor_nota_por_exercicio()
    {
        using var db = BrakeDatabase.Open(_path);
        var repo = new HistoryRepository(db);
        long user = repo.EnsureUser("Kiko");
        long s = repo.StartSession(user, null, null, null, "Pressão fixa 60%", DateTime.Now);
        repo.SaveAttempt(s, 1, Score(70), Samples(0.1), DateTime.Now);
        repo.SaveAttempt(s, 2, Score(94), Samples(0.1), DateTime.Now);
        repo.SaveAttempt(s, 3, null, Samples(0.1), DateTime.Now);

        var best = repo.PersonalBests();
        Assert.Single(best);
        Assert.Equal(94, best[0].BestScore, 6);
        Assert.Equal(2, best[0].Attempts);
    }

    [Fact]
    public void Apagar_remove_tentativas_e_amostras()
    {
        using var db = BrakeDatabase.Open(_path);
        var repo = new HistoryRepository(db);
        long user = repo.EnsureUser("Kiko");
        long s = repo.StartSession(user, null, null, null, "Treino", DateTime.Now);
        long keep = repo.SaveAttempt(s, 1, Score(80), Samples(0.2), DateTime.Now);
        long drop = repo.SaveAttempt(s, 2, Score(60), Samples(0.2), DateTime.Now.AddMinutes(1));

        Assert.Equal(1, repo.DeleteAttempts(new HistoryFilter(From: DateTime.Now.AddSeconds(30))));
        Assert.Equal(0, repo.CountSamples(drop));
        Assert.True(repo.CountSamples(keep) > 0);
        Assert.Single(repo.ListAttempts());
    }

    [Fact]
    public void Dados_sobrevivem_a_reabertura_do_banco()
    {
        using (var db = BrakeDatabase.Open(_path))
        {
            var repo = new HistoryRepository(db);
            long s = repo.StartSession(repo.EnsureUser("Kiko"), null, null, null, "Treino", DateTime.Now);
            repo.SaveAttempt(s, 1, Score(88), Samples(0.1), DateTime.Now);
        }

        using var reopened = BrakeDatabase.Open(_path);
        Assert.Equal(88, new HistoryRepository(reopened).ListAttempts()[0].Score!.Value, 6);
    }

    [Fact]
    public void Exporta_csv_com_separador_pt_br()
    {
        using var db = BrakeDatabase.Open(_path);
        var repo = new HistoryRepository(db);
        long s = repo.StartSession(repo.EnsureUser("Kiko"), null, null, null, "Treino; com ponto e vírgula", DateTime.Now);
        repo.SaveAttempt(s, 1, Score(91.1), Samples(0.1), new DateTime(2026, 12, 17, 10, 0, 0));
        string csv = HistoryExport.ToCsv(repo.ListAttempts());
        var lines = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("data;exercicio;pedal;nota;erro_medio_pp;desvio_pp;resposta_s;tempo_dentro_pct", lines[0]);
        Assert.Contains("\"Treino; com ponto e vírgula\";", lines[1]);
        Assert.Contains(";91,10;2,00;0,50;0,90;88,00", lines[1]);
    }

    [Fact]
    public void Fantasma_e_a_melhor_tentativa_do_exercicio()
    {
        using var db = BrakeDatabase.Open(_path);
        var repo = new HistoryRepository(db);
        long user = repo.EnsureUser("Kiko");
        var ex = Pressao();
        repo.EnsureExercise(ex);
        long s = repo.StartSession(user, null, null, ex.Id, ex.Name, DateTime.Now);
        Assert.Null(repo.BestAttempt(ex.Id));

        repo.SaveAttempt(s, 1, Score(70), Samples(0.5), DateTime.Now);
        repo.SaveAttempt(s, 2, Score(91), Samples(0.5), DateTime.Now);
        repo.SaveAttempt(s, 3, Score(85), Samples(0.5), DateTime.Now);
        repo.SaveAttempt(s, 4, null, Samples(0.5), DateTime.Now); // curva livre: não conta

        var ghost = repo.BestAttempt(ex.Id)!;
        Assert.Equal(91, ghost.Score, 6);
        Assert.Equal(50, ghost.Samples.Count); // 0,5 s a 100 Hz
        Assert.Equal(0, ghost.Samples[0].T, 6);
        Assert.Null(repo.BestAttempt("outro-exercicio"));
    }

    [Fact]
    public void Sessao_de_prova_fica_marcada_e_treino_normal_nao()
    {
        using var db = BrakeDatabase.Open(_path);
        var repo = new HistoryRepository(db);
        long user = repo.EnsureUser("Kiko");
        long prova = repo.StartSession(user, null, null, null, "Pressão fixa 50%", DateTime.Now, "prova");
        long treino = repo.StartSession(user, null, null, null, "Pressão fixa 50%", DateTime.Now);
        repo.SaveAttempt(prova, 1, Score(80), Samples(0.1), DateTime.Now);
        repo.SaveAttempt(treino, 1, Score(70), Samples(0.1), DateTime.Now.AddSeconds(1));

        var list = repo.ListAttempts();
        Assert.Equal("prova", list.Single(a => a.Score == 80).Mode);
        Assert.Equal("treino", list.Single(a => a.Score == 70).Mode);
    }

    [Fact]
    public void Consistencia_fica_gravada_na_sessao()
    {
        using var db = BrakeDatabase.Open(_path);
        var repo = new HistoryRepository(db);
        long s = repo.StartSession(repo.EnsureUser("Kiko"), null, null, null, "Dez frenagens", DateTime.Now);
        repo.SetSessionConsistency(s, 87.5);
        Assert.Equal(87.5, repo.SessionConsistency(s)!.Value, 6);
        Assert.Null(repo.SessionConsistency(s + 999));
    }
}
