using BrakeTrainer.Core.Exercises;
using BrakeTrainer.Core.Training;

namespace BrakeTrainer.App.ViewModels;

/// <summary>Item da lista de treinos: um exercício com pontuação ou uma curva livre sem nota.</summary>
public sealed record TrainingOption(string Name, ReferenceCurve Curve, ExerciseDefinition? Exercise)
{
    /// <summary>Mostra o nome na caixa de seleção (sem isto, a caixa mostra o texto interno do registro).</summary>
    public override string ToString() => Name;
}
