namespace BrakeTrainer.Core.Input;

/// <summary>Eixo analógico exposto por um dispositivo.</summary>
/// <param name="Id">Identificador estável dentro do dispositivo.</param>
/// <param name="Name">Nome legível para a interface.</param>
public sealed record AxisInfo(string Id, string Name);
