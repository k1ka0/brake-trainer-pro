using System.Globalization;

namespace BrakeTrainer.Core.Telemetry;

/// <summary>Uma frenagem extraída de uma volta: curva de pressão em segundos desde o início do trecho.</summary>
public sealed record BrakeZone(int Lap, double StartLapPct, double Duration, IReadOnlyList<(double T, double Pct)> Curve, double StartLapM = double.NaN, double EndLapM = double.NaN);

/// <summary>
/// Acha as frenagens numa volta completa. Uma frenagem começa quando o freio passa de OnPct
/// e termina quando volta abaixo. Pausas curtas entre dois trechos de freio são unidas.
/// Cada trecho recebe um pouco de margem antes e depois, e a curva é reduzida para TargetHz.
/// </summary>
public static class BrakeZoneExtractor
{
    public const double OnPct = 5.0;
    public const double MinZoneLengthM = 10.0;
    public const double MergeGapSeconds = 0.15;
    public const double MinDurationSeconds = 0.5;
    public const double MaxDurationSeconds = 10.0;
    public const double LeadSeconds = 0.3;
    public const double TailSeconds = 0.3;
    public const double TargetHz = 20.0;

    /// <summary>Salto de posição (fração da pista) que marca a volta como suja: ~40 m numa pista de 4 km.</summary>
    public const double MaxJumpPct = 0.01;

    /// <summary>Recuo de posição (fração da pista) tolerado entre duas amostras.</summary>
    public const double MaxBackwardPct = 0.005;

    /// <summary>
    /// Volta limpa: a posição na pista começa perto de 0 (até 5%), termina perto de 1 (a partir de 95%) e sobe de forma contínua.
    /// Voltas que misturam várias passagens (saída do box, sessões paradas) têm saltos e são descartadas.
    /// </summary>
    public static bool IsCompleteLap(IReadOnlyList<IbtSample> lap)
    {
        if (lap.Count <= 10 || lap.Min(s => s.LapDistPct) > 0.05 || lap.Max(s => s.LapDistPct) < 0.95)
        {
            return false;
        }

        for (int i = 1; i < lap.Count; i++)
        {
            double d = lap[i].LapDistPct - lap[i - 1].LapDistPct;
            if (d < -MaxBackwardPct || d > MaxJumpPct)
            {
                return false;
            }
        }

        return true;
    }

    public static IReadOnlyList<BrakeZone> Extract(IReadOnlyList<IbtSample> lap)
    {
        var zones = new List<BrakeZone>();
        if (!IsCompleteLap(lap))
        {
            return zones;
        }

        // 1) intervalos com freio acima do limite
        var runs = new List<(int From, int To)>();
        int start = -1;
        for (int i = 0; i < lap.Count; i++)
        {
            bool on = lap[i].Brake * 100 > OnPct;
            if (on && start < 0) start = i;
            if (!on && start >= 0)
            {
                runs.Add((start, i - 1));
                start = -1;
            }
        }

        if (start >= 0) runs.Add((start, lap.Count - 1));

        // 2) une pausas curtas
        var merged = new List<(int From, int To)>();
        foreach (var r in runs)
        {
            if (merged.Count > 0 && lap[r.From].SessionTime - lap[merged[^1].To].SessionTime < MergeGapSeconds)
            {
                merged[^1] = (merged[^1].From, r.To);
            }
            else
            {
                merged.Add(r);
            }
        }

        // 3) filtra por duração e monta a curva
        foreach (var r in merged)
        {
            double braking = lap[r.To].SessionTime - lap[r.From].SessionTime;
            if (braking < MinDurationSeconds) continue;

            // Freio aplicado com o carro parado (box, largada) não é frenagem: a distância não muda.
            if (!double.IsNaN(lap[r.From].LapDistM) && !double.IsNaN(lap[r.To].LapDistM)
                && lap[r.To].LapDistM - lap[r.From].LapDistM < MinZoneLengthM)
            {
                continue;
            }

            double t0 = lap[r.From].SessionTime - LeadSeconds;
            double t1 = lap[r.To].SessionTime + TailSeconds;
            if (t1 - t0 > MaxDurationSeconds + LeadSeconds + TailSeconds) continue;

            var window = lap.Where(s => s.SessionTime >= t0 && s.SessionTime <= t1).ToList();
            if (window.Count < 2) continue;

            // O tempo zero da curva é a primeira amostra da janela (o carregador exige começar em 0).
            var curve = Downsample(window, window[0].SessionTime);
            if (curve.Count < 2) continue;

            zones.Add(new BrakeZone(
                Lap: window[0].Lap,
                StartLapPct: lap[r.From].LapDistPct,
                Duration: curve[^1].T,
                Curve: curve,
                StartLapM: lap[r.From].LapDistM,
                EndLapM: lap[r.To].LapDistM));
        }

        return zones;
    }

    private static List<(double T, double Pct)> Downsample(List<IbtSample> window, double t0)
    {
        var points = new List<(double T, double Pct)>();
        double step = 1.0 / TargetHz;
        double next = 0;
        foreach (var s in window)
        {
            double t = s.SessionTime - t0;
            if (points.Count == 0 || t >= next)
            {
                points.Add((Math.Round(t, 2), Math.Round(Math.Clamp(s.Brake * 100, 0, 100), 1)));
                next = t + step;
            }
        }

        // Garante que o último ponto da janela entre na curva.
        var last = window[^1];
        double lastT = Math.Round(last.SessionTime - t0, 2);
        if (points[^1].T < lastT)
        {
            points.Add((lastT, Math.Round(Math.Clamp(last.Brake * 100, 0, 100), 1)));
        }

        return points;
    }

    /// <summary>
    /// Volta limpa mais rápida que tem frenagem. Nulo se nenhuma volta limpa tiver frenagem.
    /// O tempo é a diferença entre a primeira e a última amostra da volta.
    /// </summary>
    public static (int Lap, IReadOnlyList<BrakeZone> Zones, double LapTimeSeconds)? FastestLapWithBraking(IEnumerable<IbtSample> samples)
    {
        (int Lap, IReadOnlyList<BrakeZone> Zones, double LapTimeSeconds)? best = null;
        foreach (var g in samples.GroupBy(s => s.Lap))
        {
            var lap = g.ToList();
            if (!IsCompleteLap(lap))
            {
                continue;
            }

            double time = lap.Max(s => s.SessionTime) - lap.Min(s => s.SessionTime);
            if (best is not null && time >= best.Value.LapTimeSeconds)
            {
                continue;
            }

            var zones = Extract(lap);
            if (zones.Count == 0)
            {
                continue;
            }

            best = (g.Key, zones, time);
        }

        return best;
    }

    /// <summary>
    /// Nome da pista a partir do arquivo do iRacing, que segue "carro_pista data hora.ibt"
    /// (ex.: "bmwm2g87_oulton fosters 2026-09-06 19-58-00.ibt" → "oulton fosters").
    /// </summary>
    public static string TrackFromFileName(string path)
    {
        string stem = Path.GetFileNameWithoutExtension(path);
        var m = System.Text.RegularExpressions.Regex.Match(stem, @"^(.*?)\s+\d{4}-\d{2}-\d{2}");
        string name = m.Success ? m.Groups[1].Value : stem;
        int underscore = name.IndexOf('_');
        if (underscore >= 0 && underscore < name.Length - 1)
        {
            name = name[(underscore + 1)..];
        }

        return name.Trim();
    }

    /// <summary>Nome seguro para pasta e id: minúsculas, sem acentos e separado por hífen.</summary>
    public static string Slug(string text)
    {
        string norm = text.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder();
        foreach (char c in norm)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : '-');
        }

        string slug = System.Text.RegularExpressions.Regex.Replace(sb.ToString(), "-+", "-").Trim('-');
        return slug.Length == 0 ? "pista" : slug;
    }

    /// <summary>
    /// Monta o JSON de um exercício de curva a partir de uma frenagem. O resultado passa pelo mesmo
    /// carregador dos demais exercícios (ExerciseLoader.Parse), então entra na biblioteca sem tratamento especial.
    /// </summary>
    private static string ToExerciseJsonBase(BrakeZone zone, string track, int index, string slug)
    {
        string pts = string.Join(",", zone.Curve.Select(p =>
            $"{{\"tempo\":{p.T.ToString(CultureInfo.InvariantCulture)},\"pressao\":{p.Pct.ToString(CultureInfo.InvariantCulture)}}}"));
        string pct = (zone.StartLapPct * 100).ToString("0", CultureInfo.InvariantCulture);
        return "{" +
            $"\"id\":\"trecho-{slug}-{index:00}\"," +
            $"\"nome\":\"{Escape(track)}: frenagem {index} (volta {zone.Lap}, {pct}% da pista)\"," +
            $"\"descricao\":\"Frenagem extraída de telemetria importada. Treina o controle do pedal, não a trajetória de um carro.\"," +
            "\"categoria\":\"Trechos de pista\",\"dificuldade\":\"Intermediário\"," +
            "\"duracaoSegundos\":0,\"janelaRespostaSegundos\":0,\"pressaoAlvo\":0,\"toleranciaPp\":5," +
            "\"erroMedioMaximoPp\":10,\"desvioMaximoPp\":4,\"respostaBoaSegundos\":1,\"respostaMaximaSegundos\":5," +
            "\"suavidadeMaximaPpPorSegundo\":30," +
            "\"pesos\":{\"precisao\":40,\"estabilidade\":20,\"tempoResposta\":15,\"suavidade\":15,\"consistencia\":10}," +
            "\"tipo\":\"curva\"," +
            $"\"curva\":[{pts}]," +
            "\"repeticoes\":3,\"descansoSegundos\":5}";
    }

    /// <summary>
    /// JSON do exercício. Quando a zona tem posição na volta, inclui pista, início e fim (metros) para o mapa.
    /// </summary>
    public static string ToExerciseJson(BrakeZone zone, string track, int index, string slug)
    {
        string json = ToExerciseJsonBase(zone, track, index, slug).TrimEnd();
        if (double.IsNaN(zone.StartLapM) || double.IsNaN(zone.EndLapM))
        {
            return json;
        }

        string extra = $",\"pista\":\"{slug}\",\"inicioPistaM\":{zone.StartLapM.ToString(CultureInfo.InvariantCulture)},\"fimPistaM\":{zone.EndLapM.ToString(CultureInfo.InvariantCulture)}";
        return json.Substring(0, json.Length - 1) + extra + "}";
    }

    private static string Escape(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");
}
