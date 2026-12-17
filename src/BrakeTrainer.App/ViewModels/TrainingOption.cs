using BrakeTrainer.Core.Exercises;
using BrakeTrainer.Core.Training;

namespace BrakeTrainer.App.ViewModels;

/// <summary>Item da lista de treinos: um exercício com pontuação ou uma curva livre sem nota.</summary>
public sealed record TrainingOption(string Name, ReferenceCurve Curve, ExerciseDefinition? Exercise);
