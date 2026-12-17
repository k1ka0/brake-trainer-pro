using BrakeTrainer.Core.Calibration;

namespace BrakeTrainer.Core.Profiles;

/// <summary>Configuração salva de um dispositivo: eixo do freio e calibração.</summary>
public sealed record DeviceProfile(
    string DeviceId,
    string DeviceName,
    string BrakeAxisId,
    PedalKind Kind,
    AxisCalibration Calibration);
