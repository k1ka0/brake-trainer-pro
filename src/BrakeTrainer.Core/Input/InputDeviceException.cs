namespace BrakeTrainer.Core.Input;

/// <summary>Falha ao abrir ou ler um dispositivo de entrada.</summary>
public sealed class InputDeviceException : Exception
{
    public InputDeviceException(string message) : base(message) { }

    public InputDeviceException(string message, Exception inner) : base(message, inner) { }
}
