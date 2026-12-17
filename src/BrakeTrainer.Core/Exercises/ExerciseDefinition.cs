using System.Text.Json.Serialization;
using BrakeTrainer.Core.Scoring;
using BrakeTrainer.Core.Training;

namespace BrakeTrainer.Core.Exercises;

/// <summary>
/// Exercício carregado de um arquivo JSON. Novos exercícios entram sem alterar o motor.
/// As chaves do JSON estão em português; os limites e pesos ficam no próprio arquivo.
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
    [property: JsonPropertyName("pesos")] ScoringWeights Weights)
{
    /// <summary>Tempo total de gravação: janela de resposta mais a manutenção.</summary>
    public double TotalSeconds => ResponseWindowSeconds + DurationSeconds;

    /// <summary>Curva de referência: alvo constante durante todo o exercício.</summary>
    public ReferenceCurve ToReferenceCurve() => new(
        Name,
        [new CurvePoint(0, TargetPercent), new CurvePoint(TotalSeconds, TargetPercent)]);

    /// <summary>Valida limites. Lança InvalidDataException com mensagem em português.</summary>
    public void Validate()
    {
        static void Require(bool ok, string msg)
        {
            if (!ok) throw new InvalidDataException(msg);
        }

        Require(!string.IsNullOrWhiteSpace(Id), "O exercício precisa de um id.");
        Require(!string.IsNullOrWhiteSpace(Name), "O exercício precisa de um nome.");
        Require(DurationSeconds > 0, "A duração precisa ser maior que zero.");
        Require(ResponseWindowSeconds > 0, "A janela de resposta precisa ser maior que zero.");
        Require(TargetPercent is >= 0 and <= 100, "A pressão alvo precisa estar entre 0 e 100.");
        Require(TolerancePp >= 0, "A tolerância não pode ser negativa.");
        Require(MaxMeanErrorPp > 0 && MaxStdDevPp > 0 && MaxSmoothnessPpPerSecond > 0, "Os limites de erro, desvio e suavidade precisam ser maiores que zero.");
        Require(GoodResponseSeconds >= 0 && MaxResponseSeconds > GoodResponseSeconds, "A resposta máxima precisa ser maior que a resposta boa.");
        if (Weights is null)
        {
            throw new InvalidDataException("O exercício precisa de pesos.");
        }

        Require(Weights.Precisao >= 0 && Weights.Estabilidade >= 0 && Weights.TempoResposta >= 0
                && Weights.Suavidade >= 0 && Weights.Consistencia >= 0, "Os pesos não podem ser negativos.");
        Require(Weights.Precisao + Weights.Estabilidade + Weights.TempoResposta + Weights.Suavidade + Weights.Consistencia > 0,
            "Pelo menos um peso precisa ser maior que zero.");
    }
}
