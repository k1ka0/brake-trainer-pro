using BrakeTrainer.Core.Input;
using SharpGen.Runtime;
using Vortice.DirectInput;

namespace BrakeTrainer.Input.DirectInput;

/// <summary>
/// Provedor baseado em DirectInput (Vortice.DirectInput). Lista dispositivos do tipo
/// GameControl (volantes, pedais, joysticks) e lê os eixos do formato DIJOYSTATE.
/// O acesso é não exclusivo e em segundo plano, para não bloquear o jogo.
/// </summary>
public sealed class DirectInputProvider : IInputProvider, IDisposable
{
    // Deslocamentos dos eixos dentro de DIJOYSTATE, na ordem em que os campos aparecem.
    private static readonly (int Offset, string Name)[] AxisMap =
    [
        (0, "Eixo X"),
        (4, "Eixo Y"),
        (8, "Eixo Z"),
        (12, "Rotação X"),
        (16, "Rotação Y"),
        (20, "Rotação Z"),
        (24, "Slider 1"),
        (28, "Slider 2"),
    ];

    private readonly IntPtr _windowHandle;
    private readonly IDirectInput8 _dinput;

    public DirectInputProvider(IntPtr windowHandle)
    {
        _windowHandle = windowHandle;
        try
        {
            _dinput = DInput.DirectInput8Create();
        }
        catch (Exception ex)
        {
            throw new InputDeviceException("Não foi possível iniciar o DirectInput.", ex);
        }
    }

    public string ApiName => "DirectInput";

    public IReadOnlyList<DeviceInfo> ListDevices()
    {
        var result = new List<DeviceInfo>();
        foreach (DeviceInstance instance in _dinput.GetDevices(DeviceClass.GameControl, DeviceEnumerationFlags.AttachedOnly))
        {
            var (vid, pid) = ReadVidPid(instance.ProductGuid);
            // Interfaces sem nenhum eixo (ex.: teclas de controle de um gamepad) não servem para pedal.
            if (!HasAxes(instance.InstanceGuid))
            {
                continue;
            }

            result.Add(new DeviceInfo(instance.InstanceGuid.ToString(), instance.ProductName, vid, pid));
        }

        return result;
    }

    public IInputDevice Open(string deviceId)
    {
        if (!Guid.TryParse(deviceId, out Guid guid))
        {
            throw new InputDeviceException($"Identificador de dispositivo inválido: {deviceId}.");
        }

        IDirectInputDevice8 device;
        try
        {
            device = _dinput.CreateDevice(guid);
        }
        catch (Exception ex)
        {
            throw new InputDeviceException("O dispositivo não está mais disponível.", ex);
        }

        try
        {
            device.SetDataFormat<RawJoystickState>().CheckError();
            device.SetCooperativeLevel(_windowHandle, CooperativeLevel.NonExclusive | CooperativeLevel.Background).CheckError();

            var axes = new List<AxisInfo>();
            var offsets = new List<int>();
            foreach (DeviceObjectInstance obj in device.GetObjects(DeviceObjectTypeFlags.Axis))
            {
                foreach (var (offset, name) in AxisMap)
                {
                    if (obj.Offset == offset)
                    {
                        axes.Add(new AxisInfo(offset.ToString(), string.IsNullOrWhiteSpace(obj.Name) ? name : obj.Name));
                        offsets.Add(offset);
                        break;
                    }
                }
            }

            device.Acquire().CheckError();
            return new DirectInputDevice(device, axes, offsets);
        }
        catch (InputDeviceException)
        {
            device.Dispose();
            throw;
        }
        catch (Exception ex)
        {
            device.Dispose();
            throw new InputDeviceException("Falha ao configurar o dispositivo no DirectInput.", ex);
        }
    }

    private bool HasAxes(Guid instanceGuid)
    {
        try
        {
            using IDirectInputDevice8 device = _dinput.CreateDevice(instanceGuid);
            return device.GetObjects(DeviceObjectTypeFlags.Axis).Any(o => AxisMap.Any(m => m.Offset == o.Offset));
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Para dispositivos HID, o Data1 do ProductGuid traz PID (16 bits altos) e VID (16 bits baixos).</summary>
    private static (int? Vid, int? Pid) ReadVidPid(Guid productGuid)
    {
        byte[] bytes = productGuid.ToByteArray();
        uint data1 = BitConverter.ToUInt32(bytes, 0);
        int pid = (int)(data1 >> 16);
        int vid = (int)(data1 & 0xFFFF);
        return vid == 0 ? (null, null) : (vid, pid);
    }

    public void Dispose() => _dinput.Dispose();

    private sealed class DirectInputDevice : IInputDevice
    {
        private readonly IDirectInputDevice8 _device;
        private readonly List<int> _offsets;

        public DirectInputDevice(IDirectInputDevice8 device, List<AxisInfo> axes, List<int> offsets)
        {
            _device = device;
            Axes = axes;
            _offsets = offsets;
        }

        public IReadOnlyList<AxisInfo> Axes { get; }

        public int[] ReadAxes()
        {
            Result poll = _device.Poll();
            if (poll.Failure)
            {
                // Dispositivo perdido ou sem acesso: tenta readquirir uma vez antes de desistir.
                Result acquire = _device.Acquire();
                if (acquire.Failure)
                {
                    throw new InputDeviceException($"Leitura perdida (código {acquire.Code:X8}).");
                }
            }

            JoystickState js;
            try
            {
                js = _device.GetCurrentJoystickState();
            }
            catch (Exception ex)
            {
                throw new InputDeviceException("Falha ao ler o estado do dispositivo.", ex);
            }

            var values = new int[_offsets.Count];
            for (int i = 0; i < _offsets.Count; i++)
            {
                values[i] = _offsets[i] switch
                {
                    0 => js.X,
                    4 => js.Y,
                    8 => js.Z,
                    12 => js.RotationX,
                    16 => js.RotationY,
                    20 => js.RotationZ,
                    24 => js.Sliders[0],
                    28 => js.Sliders[1],
                    _ => 0,
                };
            }

            return values;
        }

        public void Dispose()
        {
            _device.Unacquire();
            _device.Dispose();
        }
    }
}
