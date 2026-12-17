namespace BrakeTrainer.Core.Input;

/// <summary>Dispositivo aberto e pronto para leitura.</summary>
public interface IInputDevice : IDisposable
{
    IReadOnlyList<AxisInfo> Axes { get; }

    /// <summary>
    /// Lê o valor bruto de todos os eixos, na mesma ordem de <see cref="Axes"/>.
    /// Lança <see cref="InputDeviceException"/> quando o dispositivo foi perdido.
    /// </summary>
    int[] ReadAxes();
}
