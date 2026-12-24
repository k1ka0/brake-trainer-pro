using BrakeTrainer.Core.Training;

namespace BrakeTrainer.Core.Exercises;

/// <summary>
/// Transforma um exercício sorteado (aleatório ou reação) numa curva concreta para uma tentativa.
/// Com a mesma semente, o resultado é sempre o mesmo. O exercício concreto segue o mesmo caminho
/// de gravação e pontuação dos exercícios de curva.
/// </summary>
public static class ExerciseInstantiator
{
    private const double RampSeconds = 0.5;

    /// <param name="Concrete">Exercício de curva pronto para gravar e pontuar.</param>
    /// <param name="SignalSeconds">Instante do sinal (só na reação). Nulo nos demais tipos.</param>
    /// <param name="Interactive">Curva de referência pela posição do carro (modo interativo). Nulo nos demais.</param>
    public sealed record Instance(ExerciseDefinition Concrete, double? SignalSeconds, ReferenceCurve? Interactive = null);

    public static Instance Instantiate(ExerciseDefinition ex, int seed)
    {
        if (ex.IsRandom && ex.Sorteio is not null)
        {
            return new Instance(RandomCurve(ex, seed), null);
        }

        if (ex.IsReaction && ex.Reacao is not null)
        {
            return ReactionCurve(ex, seed);
        }

        return new Instance(ex, null);
    }

    private static ExerciseDefinition RandomCurve(ExerciseDefinition ex, int seed)
    {
        SorteioConfig cfg = ex.Sorteio!;
        var rng = new Random(seed);
        int lo = (int)Math.Ceiling(cfg.Minimo / 5);
        int hi = (int)Math.Floor(cfg.Maximo / 5);

        var steps = new List<CurveStep> { new(0, 0) };
        double t = 0;
        for (int i = 0; i < cfg.Quantidade; i++)
        {
            double target = rng.Next(lo, hi + 1) * 5;
            t += RampSeconds;
            steps.Add(new CurveStep(t, target));
            double hold = Math.Round(cfg.ManterMinimoSegundos + rng.NextDouble() * (cfg.ManterMaximoSegundos - cfg.ManterMinimoSegundos), 1);
            t += Math.Max(0.1, hold);
            steps.Add(new CurveStep(t, target));
        }

        t += RampSeconds;
        steps.Add(new CurveStep(t, 0));

        return ex with { Type = ExerciseTypes.Curva, Curve = steps };
    }

    private static Instance ReactionCurve(ExerciseDefinition ex, int seed)
    {
        ReacaoConfig cfg = ex.Reacao!;
        var rng = new Random(seed);
        double wait = Math.Round(cfg.EsperaMinimaSegundos + rng.NextDouble() * (cfg.EsperaMaximaSegundos - cfg.EsperaMinimaSegundos), 1);
        wait = Math.Max(0.1, wait);

        const double attack = 0.2; // tempo para subir ao alvo depois do sinal
        var steps = new List<CurveStep>
        {
            new(0, 0),
            new(wait, 0),
            new(wait + attack, cfg.AlvoPercent),
            new(wait + attack + cfg.ManterSegundos, cfg.AlvoPercent),
        };
        double end = wait + attack + cfg.ManterSegundos;
        if (cfg.AlivioSegundos > 0)
        {
            // Alívio progressivo: desce do alvo até zero ao longo de AlivioSegundos.
            end += cfg.AlivioSegundos;
            steps.Add(new CurveStep(end, 0));
        }
        else
        {
            end += 0.4;
            steps.Add(new CurveStep(end, 0));
        }

        return new Instance(ex with { Type = ExerciseTypes.Curva, Curve = steps }, wait);
    }
}
