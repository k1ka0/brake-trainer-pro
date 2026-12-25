using System.Globalization;
using System.Text.Json;
using BrakeTrainer.Core.Calibration;
using BrakeTrainer.Core.Exercises;
using BrakeTrainer.Core.Scoring;
using Microsoft.Data.Sqlite;

namespace BrakeTrainer.Core.Persistence;

/// <summary>Filtro do histórico. Campos nulos não filtram.</summary>
public sealed record HistoryFilter(string? ExerciseId = null, DateTime? From = null, DateTime? To = null);

/// <summary>Uma tentativa gravada, como lida do banco.</summary>
public sealed record AttemptRecord(
    long Id,
    DateTime When,
    string ExerciseName,
    string? ExerciseId,
    string Pedal,
    double? Score,
    double? MeanErrorPp,
    double? StdDevPp,
    double? ResponseSeconds,
    double? InsideTolerancePct,
    IReadOnlyList<IndicatorScore> Indicators,
    IReadOnlyList<string> Tips,
    string Mode = "treino");

/// <summary>Pressão de uma tentativa passada, usada como fantasma no gráfico.</summary>
public sealed record GhostAttempt(double Score, IReadOnlyList<(double T, double Pressure)> Samples);

/// <summary>Tentativa com amostras de pressão e de referência, para recalcular o diagnóstico.</summary>
public sealed record StoredAttempt(long Id, DateTime When, double? Score, IReadOnlyList<(double T, double Pressure, double Reference)> Samples);

/// <summary>Melhor nota de cada exercício.</summary>
public sealed record PersonalBest(string ExerciseName, double BestScore, int Attempts);

/// <summary>Grava e consulta sessões e tentativas. Todas as escritas de uma tentativa são uma transação.</summary>
public sealed class HistoryRepository
{
    private const string TimeFormat = "yyyy-MM-ddTHH:mm:ss";
    private const double SampleIntervalSeconds = 0.01; // amostras guardadas a 100 Hz

    private static readonly JsonSerializerOptions Json = new();

    private readonly BrakeDatabase _db;

    public HistoryRepository(BrakeDatabase db)
    {
        _db = db;
    }

    public long EnsureUser(string name)
    {
        _db.Execute("INSERT OR IGNORE INTO usuarios (nome, criado_em) VALUES ($n, $c);",
            ("$n", name), ("$c", DateTime.Now.ToString(TimeFormat)));
        return (long)_db.Scalar("SELECT id FROM usuarios WHERE nome = $n;", ("$n", name))!;
    }

    public long EnsureDevice(string key, string name, int? vid, int? pid)
    {
        _db.Execute(@"INSERT INTO dispositivos (chave, nome, vid, pid) VALUES ($k, $n, $v, $p)
                      ON CONFLICT(chave) DO UPDATE SET nome = excluded.nome;",
            ("$k", key), ("$n", name), ("$v", vid), ("$p", pid));
        return (long)_db.Scalar("SELECT id FROM dispositivos WHERE chave = $k;", ("$k", key))!;
    }

    public long SaveCalibration(long deviceId, PedalKind kind, AxisCalibration cal)
    {
        _db.Execute(@"INSERT INTO calibracoes (dispositivo_id, tipo, raw_min, raw_max, zona_baixa, zona_alta, invertido, criado_em)
                      VALUES ($d, $t, $min, $max, $zl, $zh, $inv, $c);",
            ("$d", deviceId), ("$t", kind.ToString()), ("$min", cal.RawMin), ("$max", cal.RawMax),
            ("$zl", cal.DeadzoneLow), ("$zh", cal.DeadzoneHigh), ("$inv", cal.Inverted ? 1 : 0),
            ("$c", DateTime.Now.ToString(TimeFormat)));
        return (long)_db.Scalar("SELECT last_insert_rowid();")!;
    }

    public void EnsureExercise(ExerciseDefinition ex)
    {
        _db.Execute(@"INSERT INTO exercicios (id_texto, nome, categoria, dificuldade) VALUES ($i, $n, $c, $d)
                      ON CONFLICT(id_texto) DO UPDATE SET nome = excluded.nome, categoria = excluded.categoria,
                      dificuldade = excluded.dificuldade;",
            ("$i", ex.Id), ("$n", ex.Name), ("$c", ex.Category), ("$d", ex.Difficulty));
    }

    public long StartSession(long userId, long? deviceId, long? calibrationId, string? exerciseId, string trainingName, DateTime when, string modo = "treino")
    {
        _db.Execute(@"INSERT INTO sessoes (usuario_id, dispositivo_id, calibracao_id, exercicio_id, nome_treino, iniciado_em, modo)
                      VALUES ($u, $d, $cal, $e, $n, $w, $m);",
            ("$u", userId), ("$d", deviceId), ("$cal", calibrationId), ("$e", exerciseId),
            ("$n", trainingName), ("$w", when.ToString(TimeFormat)), ("$m", modo));
        return (long)_db.Scalar("SELECT last_insert_rowid();")!;
    }

    /// <summary>
    /// Grava uma tentativa e suas amostras (100 Hz) em uma única transação.
    /// Score nulo é válido para curvas livres, que não têm nota.
    /// </summary>
    public long SaveAttempt(
        long sessionId,
        int number,
        ScoreResult? score,
        IReadOnlyList<(double T, double Pressure, double Reference)> samples,
        DateTime when)
    {
        using var tx = _db.Connection.BeginTransaction();
        try
        {
            using (var cmd = _db.Connection.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = @"INSERT INTO tentativas (sessao_id, numero, nota, erro_medio, desvio, resposta_s,
                                        tempo_dentro_pct, indicadores, dicas, criado_em)
                                    VALUES ($s, $n, $nota, $erro, $desvio, $resp, $dentro, $ind, $dicas, $c);";
                cmd.Parameters.AddWithValue("$s", sessionId);
                cmd.Parameters.AddWithValue("$n", number);
                cmd.Parameters.AddWithValue("$nota", (object?)score?.Total ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$erro", (object?)score?.Metrics.MeanErrorPp ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$desvio", (object?)score?.Metrics.StdDevPp ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$resp", (object?)score?.Metrics.ResponseSeconds ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$dentro", (object?)score?.Metrics.PercentInsideTolerance ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$ind", JsonSerializer.Serialize(score?.Indicators ?? [], Json));
                cmd.Parameters.AddWithValue("$dicas", JsonSerializer.Serialize(score?.Tips ?? [], Json));
                cmd.Parameters.AddWithValue("$c", when.ToString(TimeFormat));
                cmd.ExecuteNonQuery();
            }

            long attemptId;
            using (var idCmd = _db.Connection.CreateCommand())
            {
                idCmd.Transaction = tx;
                idCmd.CommandText = "SELECT last_insert_rowid();";
                attemptId = (long)idCmd.ExecuteScalar()!;
            }

            using (var cmd = _db.Connection.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "INSERT INTO amostras (tentativa_id, tempo_s, pressao, referencia) VALUES ($a, $t, $p, $r);";
                var pA = cmd.Parameters.Add("$a", SqliteType.Integer);
                var pT = cmd.Parameters.Add("$t", SqliteType.Real);
                var pP = cmd.Parameters.Add("$p", SqliteType.Real);
                var pR = cmd.Parameters.Add("$r", SqliteType.Real);
                double next = double.NegativeInfinity;
                foreach (var s in samples)
                {
                    if (s.T < next) continue;
                    next = s.T + SampleIntervalSeconds;
                    pA.Value = attemptId;
                    pT.Value = s.T;
                    pP.Value = s.Pressure;
                    pR.Value = s.Reference;
                    cmd.ExecuteNonQuery();
                }
            }

            tx.Commit();
            return attemptId;
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    /// <summary>Tentativa com a maior nota do exercício, com as amostras de pressão. Nulo se não houver.</summary>
    public GhostAttempt? BestAttempt(string exerciseId)
    {
        using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = @"
            SELECT t.id, t.nota FROM tentativas t JOIN sessoes s ON s.id = t.sessao_id
            WHERE s.exercicio_id = $ex AND t.nota IS NOT NULL
            ORDER BY t.nota DESC, t.id DESC LIMIT 1;";
        cmd.Parameters.AddWithValue("$ex", exerciseId);
        long id;
        double score;
        using (var r = cmd.ExecuteReader())
        {
            if (!r.Read()) return null;
            id = r.GetInt64(0);
            score = r.GetDouble(1);
        }

        var samples = new List<(double T, double Pressure)>();
        using var sc = _db.Connection.CreateCommand();
        sc.CommandText = "SELECT tempo_s, pressao FROM amostras WHERE tentativa_id = $a ORDER BY tempo_s;";
        sc.Parameters.AddWithValue("$a", id);
        using var sr = sc.ExecuteReader();
        while (sr.Read()) samples.Add((sr.GetDouble(0), sr.GetDouble(1)));
        return new GhostAttempt(score, samples);
    }

    /// <summary>Notas de um exercício em ordem de tempo (evolução por curva).</summary>
    public IReadOnlyList<(DateTime When, double Score)> Trend(string exerciseId)
    {
        using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = @"SELECT t.criado_em, t.nota FROM tentativas t JOIN sessoes s ON s.id = t.sessao_id
            WHERE s.exercicio_id = $ex AND t.nota IS NOT NULL ORDER BY t.criado_em, t.id;";
        cmd.Parameters.AddWithValue("$ex", exerciseId);
        var list = new List<(DateTime, double)>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add((DateTime.ParseExact(r.GetString(0), TimeFormat, System.Globalization.CultureInfo.InvariantCulture), r.GetDouble(1)));
        }

        return list;
    }

    /// <summary>Últimas tentativas de um exercício (mais antigas primeiro), com as amostras.</summary>
    public IReadOnlyList<StoredAttempt> RecentAttempts(string exerciseId, int limit)
    {
        var heads = new List<(long Id, DateTime When, double? Score)>();
        using (var cmd = _db.Connection.CreateCommand())
        {
            cmd.CommandText = @"SELECT t.id, t.criado_em, t.nota FROM tentativas t JOIN sessoes s ON s.id = t.sessao_id
                WHERE s.exercicio_id = $ex ORDER BY t.id DESC LIMIT $n;";
            cmd.Parameters.AddWithValue("$ex", exerciseId);
            cmd.Parameters.AddWithValue("$n", limit);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                heads.Add((r.GetInt64(0),
                    DateTime.ParseExact(r.GetString(1), TimeFormat, System.Globalization.CultureInfo.InvariantCulture),
                    r.IsDBNull(2) ? null : r.GetDouble(2)));
            }
        }

        var result = new List<StoredAttempt>(heads.Count);
        foreach (var head in heads)
        {
            var samples = new List<(double T, double Pressure, double Reference)>();
            using var sc = _db.Connection.CreateCommand();
            sc.CommandText = "SELECT tempo_s, pressao, referencia FROM amostras WHERE tentativa_id = $a ORDER BY tempo_s;";
            sc.Parameters.AddWithValue("$a", head.Id);
            using var sr = sc.ExecuteReader();
            while (sr.Read()) samples.Add((sr.GetDouble(0), sr.GetDouble(1), sr.GetDouble(2)));
            result.Add(new StoredAttempt(head.Id, head.When, head.Score, samples));
        }

        result.Reverse();
        return result;
    }

    /// <summary>Quantidade de amostras guardadas de uma tentativa.</summary>
    public long CountSamples(long attemptId) =>
        (long)_db.Scalar("SELECT COUNT(*) FROM amostras WHERE tentativa_id = $a;", ("$a", attemptId))!;

    public double? SessionConsistency(long sessionId) =>
        _db.Scalar("SELECT consistencia FROM sessoes WHERE id = $s;", ("$s", sessionId)) is double d ? d : null;

    public void SetSessionConsistency(long sessionId, double grade) =>
        _db.Execute("UPDATE sessoes SET consistencia = $g WHERE id = $s;", ("$g", grade), ("$s", sessionId));

    public IReadOnlyList<AttemptRecord> ListAttempts(HistoryFilter? filter = null)
    {
        var (where, pars) = BuildWhere(filter);
        using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = $@"
            SELECT t.id, t.criado_em, s.nome_treino, s.exercicio_id, COALESCE(d.nome, '—'),
                   t.nota, t.erro_medio, t.desvio, t.resposta_s, t.tempo_dentro_pct, t.indicadores, t.dicas, s.modo
            FROM tentativas t
            JOIN sessoes s ON s.id = t.sessao_id
            LEFT JOIN dispositivos d ON d.id = s.dispositivo_id
            {where}
            ORDER BY t.criado_em DESC, t.id DESC;";
        foreach (var p in pars) cmd.Parameters.AddWithValue(p.Name, p.Value);

        var list = new List<AttemptRecord>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new AttemptRecord(
                Id: r.GetInt64(0),
                When: DateTime.ParseExact(r.GetString(1), TimeFormat, CultureInfo.InvariantCulture),
                ExerciseName: r.GetString(2),
                ExerciseId: r.IsDBNull(3) ? null : r.GetString(3),
                Pedal: r.GetString(4),
                Score: r.IsDBNull(5) ? null : r.GetDouble(5),
                MeanErrorPp: r.IsDBNull(6) ? null : r.GetDouble(6),
                StdDevPp: r.IsDBNull(7) ? null : r.GetDouble(7),
                ResponseSeconds: r.IsDBNull(8) ? null : r.GetDouble(8),
                InsideTolerancePct: r.IsDBNull(9) ? null : r.GetDouble(9),
                Indicators: JsonSerializer.Deserialize<List<IndicatorScore>>(r.GetString(10), Json) ?? [],
                Tips: JsonSerializer.Deserialize<List<string>>(r.GetString(11), Json) ?? [],
                Mode: r.GetString(12)));
        }

        return list;
    }

    /// <summary>Melhor nota de cada exercício pontuado, do maior para o menor.</summary>
    public IReadOnlyList<PersonalBest> PersonalBests()
    {
        using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = @"
            SELECT s.nome_treino, MAX(t.nota), COUNT(t.nota)
            FROM tentativas t JOIN sessoes s ON s.id = t.sessao_id
            WHERE t.nota IS NOT NULL
            GROUP BY s.nome_treino
            ORDER BY MAX(t.nota) DESC;";
        var list = new List<PersonalBest>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new PersonalBest(r.GetString(0), r.GetDouble(1), r.GetInt32(2)));
        }

        return list;
    }

    /// <summary>Apaga as tentativas que batem com o filtro (amostras saem junto por cascata).</summary>
    public int DeleteAttempts(HistoryFilter? filter = null)
    {
        var (where, pars) = BuildWhere(filter);
        using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = $@"
            DELETE FROM tentativas WHERE id IN (
                SELECT t.id FROM tentativas t JOIN sessoes s ON s.id = t.sessao_id {where});";
        foreach (var p in pars) cmd.Parameters.AddWithValue(p.Name, p.Value);
        return cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<(string Id, string Name)> ExerciseOptions()
    {
        using var cmd = _db.Connection.CreateCommand();
        cmd.CommandText = "SELECT DISTINCT exercicio_id, nome_treino FROM sessoes WHERE exercicio_id IS NOT NULL ORDER BY nome_treino;";
        var list = new List<(string, string)>();
        using var r = cmd.ExecuteReader();
        while (r.Read()) list.Add((r.GetString(0), r.GetString(1)));
        return list;
    }

    private static (string Where, List<(string Name, object? Value)> Params) BuildWhere(HistoryFilter? f)
    {
        var clauses = new List<string>();
        var pars = new List<(string, object?)>();
        if (f?.ExerciseId is { } id)
        {
            clauses.Add("s.exercicio_id = $ex");
            pars.Add(("$ex", id));
        }

        if (f?.From is DateTime from)
        {
            clauses.Add("t.criado_em >= $from");
            pars.Add(("$from", from.ToString(TimeFormat)));
        }

        if (f?.To is DateTime to)
        {
            clauses.Add("t.criado_em <= $to");
            pars.Add(("$to", to.ToString(TimeFormat)));
        }

        string where = clauses.Count == 0 ? string.Empty : "WHERE " + string.Join(" AND ", clauses);
        return (where, pars);
    }
}
