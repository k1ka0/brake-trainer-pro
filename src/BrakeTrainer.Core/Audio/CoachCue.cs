namespace BrakeTrainer.Core.Audio;

/// <summary>Avisos falados durante o treino.</summary>
public enum CoachCue
{
    Preparar,
    Contagem3,
    Contagem2,
    Contagem1,
    Comece,
    AumenteAPressao,
    ReduzaAPressao,
    AumenteGradualmente,
    ReduzaGradualmente,
    Mantenha,
    Excelente,
    NovoRecorde,
    Finalizado,
    Sinal,
    Concluido,
}

public static class CuePhrases
{
    /// <summary>Texto em português do Brasil para cada aviso.</summary>
    public static string Text(CoachCue cue) => cue switch
    {
        CoachCue.Preparar => "Prepare-se.",
        CoachCue.Contagem3 => "Três.",
        CoachCue.Contagem2 => "Dois.",
        CoachCue.Contagem1 => "Um.",
        CoachCue.Comece => "Comece!",
        CoachCue.AumenteAPressao => "Aumente a pressão.",
        CoachCue.ReduzaAPressao => "Reduza a pressão.",
        CoachCue.AumenteGradualmente => "Aumente gradualmente.",
        CoachCue.ReduzaGradualmente => "Reduza gradualmente.",
        CoachCue.Mantenha => "Mantenha.",
        CoachCue.Excelente => "Excelente!",
        CoachCue.NovoRecorde => "Novo recorde!",
        CoachCue.Finalizado => "Treino concluído.",
        CoachCue.Sinal => "Freie!",
        CoachCue.Concluido => "Concluído.",
        _ => string.Empty,
    };
}
