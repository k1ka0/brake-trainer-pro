namespace BrakeTrainer.Core.Calibration;

/// <summary>Tecnologia do sensor do pedal. Define o significado do valor lido.</summary>
public enum PedalKind
{
    /// <summary>Potenciômetro ou sensor de posição: o valor representa o deslocamento do pedal.</summary>
    Potentiometer,

    /// <summary>Célula de carga: o valor representa a força aplicada ao pedal.</summary>
    LoadCell,
}
