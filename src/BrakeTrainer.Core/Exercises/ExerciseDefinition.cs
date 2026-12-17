using System.Text.Json.Serialization;
using BrakeTrainer.Core.Scoring;
using BrakeTrainer.Core.Training;

namespace BrakeTrainer.Core.Exercises;

/// <summary>Ponto de uma curva no arquivo JSON: tempo em segundos e pressão em percentual.</summary>
public sealed record CurveStep(
    [property: JsonPropertyName("tempo")] double Time,
    [property: JsonPropertyName("pressao")] double Percent);

/// <summary>
/// Exercício carregado de um arquivo JSON. Novos exercícios entram sem alterar o motor.
/// Tipos: "pressaoFixa" (atingir e manter um alvo) e "curva" (seguir uma curva de pontos).
/// As chaves do JSON estão em português.
/// </summary>
public sealed record ExerciseDefinition(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("nome")] string Name,
    [property: JsonPropertyName("descricao")] string Description,
    [property: JsonPropertyName("categoria")] string Category,
    [property: JsonPropertyName("dificuldade")] string Difficulty,
    [property: JsonPropertyName("duracaoSegundos")] double DurationSeconds,
    [property: JsonPropertyName("janelaRespostaSegundos")] double ResponseWindowSeconds,
    [property: JsonPropertyName("pressaoAlvo")] double TargetPercent,
    [property: JsonPropertyName("toleranciaPp")] double TolerancePp,
    [property: JsonPropertyName("erroMedioMaximoPp")] double MaxMeanErrorPp,
    [property: JsonPropertyName("desvioMaximoPp")] double MaxStdDevPp,
    [property: JsonPropertyName("respostaBoaSegundos")] double GoodResponseSeconds,
    [property: JsonPropertyName("respostaMaximaSegundos")] double MaxResponseSeconds,
    [property: JsonPropertyName("suavidadeMaximaPpPorSegundo")] double MaxSmoothnessPpPerSecond,
    [property: JsonPropertyName("pesos")] ScoringWeights Weights,
    [property: JsonPropertyName("tipo")] string Type = ExerciseTypes.PressaoFixa,
    [property: JsonPropertyName("curva")] IReadOnlyList<CurveStep>? Curve = null,
    [property: JsonPropertyName("repeticoes")] int Repetitions = 1,
    [property: JsonPropertyName("descansoSegundos")] double RestSeconds = 0)
{
    public bool IsCurve => Type == ExerciseTypes.Curva;

    /// <summary>Tempo total de gravação. Pressão fixa: janela de resposta + manutenção. Curva: tempo do último ponto.</summary>
    public double TotalSeconds => IsCurve && Curve is { Count: > 0 }
        ? Curve[^1].Time
        : ResponseWindowSeconds + DurationSeconds;

    /// <summary>Curva de referência. Pressão fixa: alvo constante durante todo o exercício.</summary>
    public ReferenceCurve ToReferenceCurve()
    {
        if (IsCurve && Curve is not null)
        {
            return new ReferenceCurve(Name, Curve.Select(c => new CurvePoint(c.Time, c.Percent)).ToList());
        }

        return new ReferenceCurve(Name, [new CurvePoint(0, TargetPercent), new CurvePoint(TotalSeconds, TargetPercent)]);
    }

    /// <summary>Valida o exercício. Lança InvalidDataException com mensagem em português.</summary>
    public void Validate()
    {
        static void Require(bool ok, string msg)
        {
            if (!ok) throw new InvalidDataException(msg);
        }

        Require(!string.IsNullOrWhiteSpace(Id), "O exercício precisa de um id.");
        Require(!string.IsNullOrWhiteSpace(Name), "O exercício precisa de um nome.");
        Require(Type is ExerciseTypes.PressaoFixa or ExerciseTypes.Curva, $"Tipo de exercício desconhecido: '{Type}'.");
        Require(TolerancePp >= 0, "A tolerância não pode ser negativa.");
        Require(MaxMeanErrorPp > 0 && MaxStdDevPp > 0 && MaxSmoothnessPpPerSecond > 0, "Os limites de erro, desvio e suavidade precisam ser maiores que zero.");
        Require(Repetitions >= 1, "O exercício precisa de pelo menos 1 repetição.");
        Require(RestSeconds >= 0, "O descanso não pode ser negativo.");

        if (Weights is null)
        {
            throw new InvalidDataException("O exercício precisa de pesos.");
        }

        Require(Weights.Precisao >= 0 && Weights.Estabilidade >= 0 && Weights.TempoResposta >= 0
                && Weights.Suavidade >= 0 && Weights.Consistencia >= 0, "Os pesos não podem ser negativos.");
        Require(Weights.Precisao + Weights.Estabilidade + Weights.TempoResposta + Weights.Suavidade + Weights.Consistencia > 0,
            "Pelo menos um peso precisa ser maior que zero.");

        if (IsCurve)
        {
            if (Curve is null || Curve.Count < 2)
            {
                throw new InvalidDataException("Exercício de curva precisa de pelo menos 2 pontos em 'curva'.");
            }

            Require(Curve[0].Time == 0, "A curva deve começar em tempo 0.");
            for (int i = 0; i < Curve.Count; i++)
            {
                Require(Curve[i].Percent is >= 0 and <= 100, "A pressão da curva deve estar entre 0 e 100.");
                Require(i == 0 || Curve[i].Time > Curve[i - 1].Time, "Os tempos da curva devem ser crescentes.");
            }

            return;
        }

        Require(DurationSeconds > 0, "A duração precisa ser maior que zero.");
        Require(ResponseWindowSeconds > 0, "A janela de resposta precisa ser maior que zero.");
        Require(TargetPercent is >= 0 and <= 100, "A pressão alvo precisa estar entre 0 e 100.");
        Require(GoodResponseSeconds >= 0 && MaxResponseSeconds > GoodResponseSeconds, "A resposta máxima precisa ser maior que a resposta boa.");
    }
}

public static class ExerciseTypes
{
    public const string PressaoFixa = "pressaoFixa";
    public const string Curva = "curva";
}
