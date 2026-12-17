namespace BrakeTrainer.Core.Input;

/// <summary>Dispositivo de entrada encontrado no sistema (volante, pedal, joystick).</summary>
/// <param name="Id">Identificador estável fornecido pelo provedor (ex.: GUID do DirectInput).</param>
/// <param name="Name">Nome do produto informado pelo Windows.</param>
/// <param name="VendorId">VID USB, quando o provedor consegue obter.</param>
/// <param name="ProductId">PID USB, quando o provedor consegue obter.</param>
public sealed record DeviceInfo(string Id, string Name, int? VendorId = null, int? ProductId = null)
{
    /// <summary>Fabricante inferido a partir do VID (tabela parcial). Nulo quando desconhecido.</summary>
    public string? Manufacturer => VendorId switch
    {
        0x046D => "Logitech",
        0x0EB7 => "Fanatec",
        0x346E => "Moza",
        0x044F => "Thrustmaster",
        0x11FF => "PXN",
        _ => null,
    };

    public string IdentifierText =>
        VendorId is int vid && ProductId is int pid
            ? $"VID {vid:X4} / PID {pid:X4}"
            : "VID/PID não informados";
}
