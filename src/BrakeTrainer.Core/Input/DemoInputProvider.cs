using System.Diagnostics;

namespace BrakeTrainer.Core.Input;

/// <summary>
/// Dispositivo SIMULADO para o modo demo pedido na especificação.
/// Não representa hardware real: os valores são gerados por uma onda de pressão.
/// </summary>
public sealed class DemoInputProvider : IInputProvider
{
    public const string DemoDeviceId = "demo:pedal-simulado";
    public const string DemoDeviceName = "DEMO - pedal simulado (não é hardware)";

    public string ApiName => "Demo";

    public IReadOnlyList<DeviceInfo> ListDevices() =>
        [new DeviceInfo(DemoDeviceId, DemoDeviceName)];

    public IInputDevice Open(string deviceId)
    {
        if (deviceId != DemoDeviceId)
        {
            throw new InputDeviceException($"Dispositivo de demonstração desconhecido: {deviceId}.");
        }

        return new DemoDevice();
    }

    private sealed class DemoDevice : IInputDevice
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        public IReadOnlyList<AxisInfo> Axes { get; } = [new AxisInfo("demo:freio", "Freio (simulado)")];

        public int[] ReadAxes()
        {
            // Onda triangular de 0 a 100% em 6 s: sobe, mantém e solta.
            double t = (_clock.Elapsed.TotalSeconds % 6.0) / 6.0;
            double tri = t < 0.5 ? t * 2 : (1 - t) * 2;
            double pressed = Math.Clamp((tri - 0.15) / 0.85, 0, 1);
            return [(int)Math.Round(pressed * 65535)];
        }

        public void Dispose() { }
    }
}
