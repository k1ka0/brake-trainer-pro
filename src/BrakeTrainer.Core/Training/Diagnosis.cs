namespace BrakeTrainer.Core.Training;

/// <summary>
/// Diagnóstico da tentativa: transforma o desvio em dica de causa, não só em nota.
/// Cada regra usa um número simples e o texto mostra esse número.
/// As regras são aplicadas só em exercícios de desenho fixo ou sorteado (não em reação).
/// </summary>
/// <summary>Tipo de erro diagnosticado. Usado para o texto da tela e para o histórico (padrões por curva).</summary>
public enum DiagnosisKind
{
    ComecoTardio,
    FrenouCedo,
    AcimaDaCurva,
    AbaixoDaCurva,
    SoltouRapido,
    SoltouDevagar,
    Oscilacao,
    PicoExagerado,
    PicoFraco,
    ForaDaFaixa,
    Consistente,
}

/// <summary>Um diagnóstico com o tipo de erro e o texto mostrado ao usuário.</summary>
public sealed record DiagnosisFinding(DiagnosisKind Kind, string Text);

public static class Diagnosis
{
    /// <summary>Frenagem começada este tanto antes da curva conta como antecipada (frenou cedo demais).</summary>
    public const double EarlyLimitSeconds = 1.0;

    /// <summary>Pressão acima disto conta como o início da frenagem.</summary>
    public const double OnsetPct = 5.0;

    /// <summary>Pico fora do pico da curva por mais que isto (em múltiplos da tolerância) conta como pico fora do padrão.</summary>
    public const double PeakToleranceFactor = 2.0;

    /// <summary>Tempo até entrar na faixa acima disto conta como começo atrasado.</summary>
    public const double StartDelayLimitSeconds = 1.5;

    /// <summary>Desvio padrão acima disto (pp) conta como oscilação.</summary>
    public const double OscillationLimitPp = 4.0;

    /// <summary>Queda da curva, em pp, num intervalo de LookbackSeconds, para considerar um trecho de descida.</summary>
    public const double DescentSlopePp = 3.0;
    public const double LookbackSeconds = 0.3;

    /// <summary>Quantas dicas no máximo aparecem por tentativa.</summary>
    public const int MaxTips = 3;

    private const int MinSamples = 20;

    /// <param name="samples">Pressão real (tempo, percentual), em ordem de tempo.</param>
    /// <param name="reference">Curva de referência: percentual esperado em cada instante.</param>
    /// <param name="tolerance">Faixa de tolerância em pontos percentuais.</param>
    public static IReadOnlyList<string> Analyze(IReadOnlyList<(double T, double Pct)> samples, Func<double, double> reference, double tolerance) =>
        AnalyzeFindings(samples, reference, tolerance).Select(f => f.Text).ToList();

    /// <summary>Mesmo diagnóstico de Analyze, com o tipo de cada erro.</summary>
    public static IReadOnlyList<DiagnosisFinding> AnalyzeFindings(IReadOnlyList<(double T, double Pct)> samples, Func<double, double> reference, double tolerance)
    {
        var tips = new List<DiagnosisFinding>();
        var window = samples.Where(s => reference(s.T) > 0.5).ToList();
        if (window.Count < MinSamples)
        {
            return tips;
        }

        double? firstInside = window
            .Where(s => Math.Abs(s.Pct - reference(s.T)) <= tolerance)
            .Select(s => (double?)s.T)
            .FirstOrDefault();
        double start = window[0].T;
        if (firstInside is double fi && fi - start > StartDelayLimitSeconds)
        {
            tips.Add(new(DiagnosisKind.ComecoTardio, $"Você demorou {fi - start:0.0} s para entrar na faixa. Comece a frenagem junto com o início da curva."));
        }

        double? userOnset = samples.Where(s => s.Pct > OnsetPct).Select(s => (double?)s.T).FirstOrDefault();
        if (userOnset is double uo && start - uo > EarlyLimitSeconds)
        {
            tips.Add(new(DiagnosisKind.FrenouCedo, $"Você começou a frear {start - uo:0.0} s antes da curva. Espere o início da curva para frear."));
        }

        var errors = window.Select(s => s.Pct - reference(s.T)).ToList();
        double mean = errors.Average();
        if (mean > tolerance)
        {
            tips.Add(new(DiagnosisKind.AcimaDaCurva, $"Na maior parte do tempo você ficou acima da curva (média +{mean:0.0} pp). Aplique a pressão com mais calma."));
        }
        else if (mean < -tolerance)
        {
            tips.Add(new(DiagnosisKind.AbaixoDaCurva, $"Na maior parte do tempo você ficou abaixo da curva (média {mean:0.0} pp). Aplique mais pressão e mantenha-a no alvo."));
        }

        var descent = samples
            .Where(s => s.T >= LookbackSeconds && reference(s.T) - reference(s.T - LookbackSeconds) < -DescentSlopePp)
            .Select(s => s.Pct - reference(s.T))
            .ToList();
        if (descent.Count >= MinSamples)
        {
            double md = descent.Average();
            if (md < -tolerance)
            {
                tips.Add(new(DiagnosisKind.SoltouRapido, $"Nas descidas você soltou o freio mais rápido que a curva (média {md:0.0} pp). Solte no ritmo da curva."));
            }
            else if (md > tolerance)
            {
                tips.Add(new(DiagnosisKind.SoltouDevagar, $"Nas descidas você soltou o freio mais devagar que a curva (média +{md:0.0} pp). Acompanhe a descida da curva."));
            }
        }

        double variance = errors.Sum(e => (e - mean) * (e - mean)) / errors.Count;
        double std = Math.Sqrt(variance);
        if (std > OscillationLimitPp)
        {
            tips.Add(new(DiagnosisKind.Oscilacao, $"A pressão oscilou (desvio de {std:0.0} pp). Mantenha o pé estável e evite pequenas correções."));
        }

        // Pico: compara o máximo da pressão com o máximo da curva.
        double userPeak = window.Max(s => s.Pct);
        double refPeak = window.Max(s => reference(s.T));
        if (userPeak - refPeak > PeakToleranceFactor * tolerance)
        {
            tips.Add(new(DiagnosisKind.PicoExagerado, $"Seu pico chegou a {userPeak:0}% e a curva pede {refPeak:0}%. Você apertou mais do que o necessário."));
        }
        else if (refPeak - userPeak > PeakToleranceFactor * tolerance)
        {
            tips.Add(new(DiagnosisKind.PicoFraco, $"Seu pico chegou a {userPeak:0}% e a curva pede {refPeak:0}%. Falta pressão no ponto mais forte da frenagem."));
        }

        double insidePct = window.Count(s => Math.Abs(s.Pct - reference(s.T)) <= tolerance) * 100.0 / window.Count;
        if (tips.Count == 0)
        {
            if (insidePct >= 80)
            {
                tips.Add(new(DiagnosisKind.Consistente, "Execução consistente. Tente um exercício mais difícil."));
            }
            else if (insidePct < 50)
            {
                tips.Add(new(DiagnosisKind.ForaDaFaixa, $"Você ficou dentro da faixa só {insidePct:0}% do tempo."));
            }
        }

        return tips.Take(MaxTips).ToList();
    }
}
