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
    [property: JsonPropertyName("descansoSegundos")] double RestSeconds = 0,
    [property: JsonPropertyName("sorteio")] SorteioConfig? Sorteio = null,
    [property: JsonPropertyName("reacao")] ReacaoConfig? Reacao = null,
    [property: JsonPropertyName("pista")] string? Track = null,
    [property: JsonPropertyName("inicioPistaM")] double? TrackStartM = null,
    [property: JsonPropertyName("fimPistaM")] double? TrackEndM = null)
{
    public bool IsCurve => Type == ExerciseTypes.Curva;

    public bool IsRandom => Type == ExerciseTypes.Aleatoria;

    public bool IsReaction => Type == ExerciseTypes.Reacao;

    /// <summary>
    /// Tempo total de gravação. Pressão fixa: janela de resposta + manutenção.
    /// Curva: tempo do último ponto. Aleatória e reação: estimativa do pior caso (o valor exato sai do sorteio).
    /// </summary>
    public double TotalSeconds
    {
        get
        {
            if (IsCurve && Curve is { Count: > 0 }) return Curve[^1].Time;
            if (IsRandom && Sorteio is not null)
                return Sorteio.Quantidade * (Sorteio.ManterMaximoSegundos + 1.0) + 0.5;
            if (IsReaction && Reacao is not null)
                return Reacao.EsperaMaximaSegundos + 0.2 + Reacao.ManterSegundos + Reacao.AlivioSegundos + 0.9;
            return ResponseWindowSeconds + DurationSeconds;
        }
    }

    /// <summary>Curva de referência. Para aleatória e reação, o desenho real sai do sorteio de cada tentativa.</summary>
    public ReferenceCurve ToReferenceCurve()
    {
        if (IsCurve && Curve is not null)
        {
            return new ReferenceCurve(Name, Curve.Select(c => new CurvePoint(c.Time, c.Percent)).ToList());
        }

        if (IsRandom || IsReaction)
        {
            return new ReferenceCurve(Name, [new CurvePoint(0, 0), new CurvePoint(Math.Max(0.5, TotalSeconds), 0)]);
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
        Require(Type is ExerciseTypes.PressaoFixa or ExerciseTypes.Curva or ExerciseTypes.Aleatoria or ExerciseTypes.Reacao,
            $"Tipo de exercício desconhecido: '{Type}'.");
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

        if (IsRandom)
        {
            if (Sorteio is null) throw new InvalidDataException("Exercício aleatório precisa do bloco 'sorteio'.");
            Require(Sorteio.Minimo >= 0 && Sorteio.Maximo <= 100 && Sorteio.Minimo < Sorteio.Maximo,
                "O sorteio precisa de um intervalo dentro de 0 a 100, com mínimo menor que máximo.");
            Require(Math.Ceiling(Sorteio.Minimo / 5) <= Math.Floor(Sorteio.Maximo / 5),
                "O intervalo do sorteio precisa conter ao menos um valor múltiplo de 5.");
            Require(Sorteio.Quantidade >= 1, "O sorteio precisa de pelo menos 1 alvo.");
            Require(Sorteio.ManterMinimoSegundos > 0 && Sorteio.ManterMaximoSegundos >= Sorteio.ManterMinimoSegundos,
                "O tempo de manutenção do sorteio precisa ser positivo e o máximo não pode ser menor que o mínimo.");
            return;
        }

        if (IsReaction)
        {
            if (Reacao is null) throw new InvalidDataException("Exercício de reação precisa do bloco 'reacao'.");
            Require(Reacao.EsperaMinimaSegundos >= 0.1 && Reacao.EsperaMaximaSegundos >= Reacao.EsperaMinimaSegundos,
                "A espera antes do sinal precisa ser de pelo menos 0,1 s, e o máximo não pode ser menor que o mínimo.");
            Require(Reacao.AlvoPercent > 0 && Reacao.AlvoPercent <= 100, "O alvo da reação precisa estar entre 0 (exclusive) e 100.");
            Require(Reacao.ManterSegundos > 0, "O tempo de manutenção da reação precisa ser maior que zero.");
            Require(GoodResponseSeconds >= 0 && MaxResponseSeconds > GoodResponseSeconds, "A resposta máxima precisa ser maior que a resposta boa.");
            return;
        }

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
    public const string Aleatoria = "aleatoria";
    public const string Reacao = "reacao";
}

/// <summary>Sorteio de alvos: quantos alvos, faixa de valores (múltiplos de 5) e tempo de manutenção de cada um.</summary>
public sealed record SorteioConfig(
    [property: JsonPropertyName("minimo")] double Minimo,
    [property: JsonPropertyName("maximo")] double Maximo,
    [property: JsonPropertyName("quantidade")] int Quantidade,
    [property: JsonPropertyName("manterMinimoSegundos")] double ManterMinimoSegundos,
    [property: JsonPropertyName("manterMaximoSegundos")] double ManterMaximoSegundos);

/// <summary>Reação: espera aleatória antes do sinal, pressão alvo a atingir e tempo de manutenção.</summary>
public sealed record ReacaoConfig(
    [property: JsonPropertyName("esperaMinimaSegundos")] double EsperaMinimaSegundos,
    [property: JsonPropertyName("esperaMaximaSegundos")] double EsperaMaximaSegundos,
    [property: JsonPropertyName("alvoPercent")] double AlvoPercent,
    [property: JsonPropertyName("manterSegundos")] double ManterSegundos,
    [property: JsonPropertyName("alivioSegundos")] double AlivioSegundos = 0);
