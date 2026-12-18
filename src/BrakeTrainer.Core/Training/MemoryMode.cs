namespace BrakeTrainer.Core.Training;

/// <summary>
/// Modo memória muscular: a curva de referência some a partir de uma repetição escolhida,
/// para o piloto reproduzir o movimento sem auxílio visual.
/// </summary>
public static class MemoryMode
{
    /// <summary>A partir da 3ª tentativa a referência fica oculta (duas primeiras guiam).</summary>
    public const int DefaultStartRepetition = 3;

    /// <param name="attemptNumber">Número da tentativa que vai começar (1 = primeira).</param>
    /// <param name="startRepetition">Primeira tentativa em que a referência fica oculta.</param>
    public static bool ShouldHideReference(int attemptNumber, int startRepetition = DefaultStartRepetition) =>
        attemptNumber >= startRepetition;
}
