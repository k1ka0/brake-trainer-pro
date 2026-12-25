using BrakeTrainer.Core.Persistence;

namespace BrakeTrainer.Core.Training;

/// <summary>Histórico de uma curva (exercício) com as tentativas recentes.</summary>
public sealed record CurveHistory(string ExerciseName, double Tolerance, bool Reaction, IReadOnlyList<StoredAttempt> Attempts);

/// <summary>Um padrão repetido numa curva: o erro que aparece em muitas tentativas e o que fazer.</summary>
public sealed record CurveAdvice(string ExerciseName, DiagnosisKind Kind, int Count, int Total, string Text);

/// <summary>
/// Recomendações por curva. Um erro só vira recomendação quando aparece em pelo menos metade das
/// tentativas recentes (mínimo de 3), para não reagir a uma tentativa ruim isolada.
/// Não muda a dificuldade: só sugere o que treinar.
/// </summary>
public static class CurveAdviceBuilder
{
    public const int MinAttempts = 3;
    public const double MinShare = 0.5;

    public static IReadOnlyList<CurveAdvice> Build(IEnumerable<CurveHistory> histories, int max = 3)
    {
        var found = new List<CurveAdvice>();
        foreach (CurveHistory h in histories)
        {
            if (h.Reaction || h.Attempts.Count < MinAttempts)
            {
                continue;
            }

            var counts = new Dictionary<DiagnosisKind, int>();
            foreach (StoredAttempt a in h.Attempts)
            {
                foreach (DiagnosisKind kind in StoredDiagnosis.Analyze(a.Samples, h.Tolerance).Select(f => f.Kind).Distinct())
                {
                    counts[kind] = counts.GetValueOrDefault(kind) + 1;
                }
            }

            foreach (var (kind, count) in counts)
            {
                if (kind is DiagnosisKind.Consistente or DiagnosisKind.ForaDaFaixa)
                {
                    continue;
                }

                if (count < 2 || count < MinShare * h.Attempts.Count)
                {
                    continue;
                }

                found.Add(new CurveAdvice(h.ExerciseName, kind, count, h.Attempts.Count,
                    $"{h.ExerciseName}: {Issue(kind)} em {count} de {h.Attempts.Count} tentativas. {Advice(kind)}"));
            }
        }

        return found
            .OrderByDescending(a => (double)a.Count / a.Total)
            .ThenByDescending(a => a.Count)
            .Take(max)
            .ToList();
    }

    private static string Issue(DiagnosisKind kind) => kind switch
    {
        DiagnosisKind.ComecoTardio => "você começa a frear tarde",
        DiagnosisKind.FrenouCedo => "você começa a frear cedo demais",
        DiagnosisKind.AcimaDaCurva => "você aperta acima da curva",
        DiagnosisKind.AbaixoDaCurva => "você fica abaixo da curva",
        DiagnosisKind.SoltouRapido => "você solta o freio rápido demais",
        DiagnosisKind.SoltouDevagar => "você solta o freio devagar demais",
        DiagnosisKind.Oscilacao => "sua pressão oscila",
        DiagnosisKind.PicoExagerado => "você passa do pico da curva",
        DiagnosisKind.PicoFraco => "você não chega ao pico da curva",
        _ => "padrão de erro",
    };

    private static string Advice(DiagnosisKind kind) => kind switch
    {
        DiagnosisKind.ComecoTardio => "Treine a entrada com o modo interativo ligado, olhando a marca \"frear\".",
        DiagnosisKind.FrenouCedo => "Espere a marca \"frear\" antes de apertar o pedal.",
        DiagnosisKind.AcimaDaCurva => "Faça exercícios de pressão fixa para calibrar a força.",
        DiagnosisKind.AbaixoDaCurva => "Aplique mais pressão cedo e mantenha-a no alvo; pratique pressão fixa mais alta.",
        DiagnosisKind.SoltouRapido => "Treine a frenagem regressiva, soltando o freio no ritmo da curva.",
        DiagnosisKind.SoltouDevagar => "Acompanhe a descida da curva ao soltar o freio.",
        DiagnosisKind.Oscilacao => "Pratique manter a pressão estável por alguns segundos, sem pequenas correções.",
        DiagnosisKind.PicoExagerado => "Pratique a frenagem progressiva e pare de apertar antes do pico.",
        DiagnosisKind.PicoFraco => "Pratique a frenagem progressiva e alcance o pico que a curva pede.",
        _ => string.Empty,
    };
}
