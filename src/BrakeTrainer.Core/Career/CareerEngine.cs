namespace BrakeTrainer.Core.Career;

public enum Level
{
    Iniciante,
    Intermediario,
    Avancado,
    Pro,
}

/// <summary>Uma tentativa pontuada, vinda do histórico.</summary>
public sealed record CareerAttempt(string ExerciseId, string ExerciseName, double Score, DateTime When);

/// <summary>Exercício do catálogo (para desafios e recomendações).</summary>
public sealed record CatalogItem(string ExerciseId, string ExerciseName);

public sealed record Achievement(string Key, string Title, string Description, bool Unlocked);

public sealed record DailyChallenge(string ExerciseId, string ExerciseName, double Target, bool Completed);

public sealed record Recommendation(string ExerciseId, string ExerciseName, string Reason);

public sealed record CareerStatus(
    Level Level,
    string LevelLabel,
    string NextLevelText,
    IReadOnlyList<Achievement> Achievements,
    DailyChallenge? Challenge,
    Recommendation? Recommendation);

/// <summary>
/// Modo carreira: nível do piloto, conquistas, desafio do dia e sessão recomendada.
/// Regras em docs/carreira.md. Não bloqueia nenhum treino: tudo continua livre.
/// </summary>
public static class CareerEngine
{
    public static string LevelLabel(Level level) => level switch
    {
        Level.Iniciante => "Iniciante",
        Level.Intermediario => "Intermediário",
        Level.Avancado => "Avançado",
        _ => "Pro",
    };

    /// <summary>Nota mínima do desafio diário para cada nível.</summary>
    public static double ChallengeTarget(Level level) => level switch
    {
        Level.Iniciante => 60,
        Level.Intermediario => 75,
        Level.Avancado => 85,
        _ => 90,
    };

    public static Level EvaluateLevel(IReadOnlyList<CareerAttempt> attempts)
    {
        var ordered = attempts.OrderBy(a => a.When).ToList();
        Level level = Level.Iniciante;
        if (Qualifies(ordered, 10, 70)) level = Level.Intermediario;
        if (level == Level.Intermediario && Qualifies(ordered, 20, 80)) level = Level.Avancado;
        if (level == Level.Avancado && Qualifies(ordered, 30, 88)) level = Level.Pro;
        return level;
    }

    /// <summary>Último trecho de N tentativas com média mínima.</summary>
    private static bool Qualifies(List<CareerAttempt> ordered, int n, double minAverage) =>
        ordered.Count >= n && ordered.Skip(ordered.Count - n).Average(a => a.Score) >= minAverage;

    public static CareerStatus Evaluate(IReadOnlyList<CareerAttempt> attempts, IReadOnlyList<CatalogItem> catalog, DateTime today)
    {
        var ordered = attempts.OrderBy(a => a.When).ToList();
        Level level = EvaluateLevel(ordered);

        return new CareerStatus(
            level,
            LevelLabel(level),
            NextLevelText(level, ordered),
            Achievements(ordered, level),
            Challenge(ordered, catalog, level, today),
            Recommend(ordered, catalog));
    }

    private static string NextLevelText(Level level, List<CareerAttempt> ordered)
    {
        (int n, double min, Level next) = level switch
        {
            Level.Iniciante => (10, 70, Level.Intermediario),
            Level.Intermediario => (20, 80, Level.Avancado),
            Level.Avancado => (30, 88, Level.Pro),
            _ => (0, 0, Level.Pro),
        };
        if (level == Level.Pro)
        {
            return "Nível máximo alcançado.";
        }

        int have = Math.Min(ordered.Count, n);
        double avg = have == 0 ? 0 : ordered.Skip(ordered.Count - have).Average(a => a.Score);
        return $"Próximo nível ({LevelLabel(next)}): {n} tentativas com média ≥ {min:0}. " +
               $"Agora: {ordered.Count}/{n} tentativas, média {(have == 0 ? "—" : avg.ToString("0.0"))}.";
    }

    private static List<Achievement> Achievements(List<CareerAttempt> ordered, Level level)
    {
        int n = ordered.Count;
        bool consecutive = false;
        int run = 0;
        foreach (CareerAttempt a in ordered)
        {
            run = a.Score >= 80 ? run + 1 : 0;
            if (run >= 3) consecutive = true;
        }

        int streakDays = LongestDayStreak(ordered);

        return
        [
            new("primeira", "Primeira tentativa", "Concluiu a primeira tentativa.", n >= 1),
            new("excelente", "Excelente", "Nota 90 ou mais em uma tentativa.", ordered.Any(a => a.Score >= 90)),
            new("consistente", "Consistente", "Três tentativas seguidas com nota 80 ou mais.", consecutive),
            new("dez", "Dez tentativas", "Concluiu 10 tentativas.", n >= 10),
            new("cinquenta", "Cinquenta tentativas", "Concluiu 50 tentativas.", n >= 50),
            new("tres-dias", "Três dias seguidos", "Treinou em três dias seguidos.", streakDays >= 3),
            new("intermediario", "Intermediário", "Chegou ao nível Intermediário.", level >= Level.Intermediario),
        ];
    }

    private static int LongestDayStreak(List<CareerAttempt> ordered)
    {
        var days = ordered.Select(a => a.When.Date).Distinct().OrderBy(d => d).ToList();
        int best = 0, run = 0;
        for (int i = 0; i < days.Count; i++)
        {
            run = i > 0 && (days[i] - days[i - 1]).TotalDays == 1 ? run + 1 : 1;
            best = Math.Max(best, run);
        }

        return best;
    }

    /// <summary>Desafio do dia: exercício escolhido pela data, com nota alvo do nível. Concluído se hoje já bateu o alvo.</summary>
    private static DailyChallenge? Challenge(List<CareerAttempt> ordered, IReadOnlyList<CatalogItem> catalog, Level level, DateTime today)
    {
        if (catalog.Count == 0)
        {
            return null;
        }

        CatalogItem item = catalog[(today.DayOfYear + today.Year * 7) % catalog.Count];
        double target = ChallengeTarget(level);
        bool done = ordered.Any(a => a.When.Date == today.Date && a.ExerciseId == item.ExerciseId && a.Score >= target);
        return new DailyChallenge(item.ExerciseId, item.ExerciseName, target, done);
    }

    /// <summary>Sessão recomendada: exercício nunca treinado; senão o de média mais baixa.</summary>
    private static Recommendation? Recommend(List<CareerAttempt> ordered, IReadOnlyList<CatalogItem> catalog)
    {
        if (catalog.Count == 0)
        {
            return null;
        }

        var untried = catalog.FirstOrDefault(c => ordered.All(a => a.ExerciseId != c.ExerciseId));
        if (untried is not null)
        {
            return new Recommendation(untried.ExerciseId, untried.ExerciseName, "Ainda não treinado.");
        }

        var weakest = catalog
            .Select(c => (Item: c, Avg: ordered.Where(a => a.ExerciseId == c.ExerciseId).Average(a => a.Score)))
            .OrderBy(x => x.Avg)
            .First();
        return new Recommendation(weakest.Item.ExerciseId, weakest.Item.ExerciseName,
            $"Média mais baixa: {weakest.Avg:0.0}. Vale insistir nele.");
    }
}
