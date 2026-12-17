namespace BrakeTrainer.Core.Input;

/// <summary>Abstração de uma API de entrada (DirectInput, GameInput, HID, demo...).</summary>
public interface IInputProvider
{
    /// <summary>Nome curto da API, mostrado na interface e nos logs.</summary>
    string ApiName { get; }

    IReadOnlyList<DeviceInfo> ListDevices();

    IInputDevice Open(string deviceId);
}
