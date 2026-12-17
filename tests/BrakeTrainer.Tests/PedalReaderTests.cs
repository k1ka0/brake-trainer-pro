using BrakeTrainer.Core.Input;
using Xunit;

namespace BrakeTrainer.Tests;

/// <summary>Provedor falso: entrega valores fixos e pode simular perda do dispositivo.</summary>
internal sealed class FakeProvider : IInputProvider
{
    public int OpenCalls;
    public int FailuresBeforeSuccess;
    public int Value = 1234;

    public string ApiName => "Fake";

    public IReadOnlyList<DeviceInfo> ListDevices() => [new DeviceInfo("fake", "Pedal falso")];

    public IInputDevice Open(string deviceId)
    {
        OpenCalls++;
        if (FailuresBeforeSuccess > 0)
        {
            FailuresBeforeSuccess--;
            throw new InputDeviceException("simulado");
        }

        return new FakeDevice(this);
    }

    private sealed class FakeDevice(FakeProvider owner) : IInputDevice
    {
        public IReadOnlyList<AxisInfo> Axes { get; } = [new AxisInfo("a0", "Eixo 0"), new AxisInfo("a1", "Eixo 1")];

        public int[] ReadAxes() => [owner.Value, owner.Value + 1];

        public void Dispose() { }
    }
}

public class PedalReaderTests
{
    [Fact]
    public async Task Publica_amostras_com_timestamps_crescentes_e_valores_brutos()
    {
        var provider = new FakeProvider();
        using var reader = new PedalReader(provider, "fake");
        reader.Start();

        PedalSample? first = await WaitForSample(reader);
        await Task.Delay(30);
        PedalSample? second = await WaitForSample(reader);

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(1234, first!.RawAxes[0]);
        Assert.Equal(1235, first.RawAxes[1]);
        Assert.True(second!.TimestampTicks > first.TimestampTicks);
        Assert.Equal(2, reader.Axes.Count);
        reader.Stop();
    }

    [Fact]
    public async Task Reconecta_quando_o_dispositivo_falha_na_abertura()
    {
        var provider = new FakeProvider { FailuresBeforeSuccess = 2 };
        using var reader = new PedalReader(provider, "fake");
        reader.Start();

        PedalSample? sample = await WaitForSample(reader, timeoutMs: 8000);

        Assert.NotNull(sample);
        Assert.True(provider.OpenCalls >= 3);
        reader.Stop();
    }

    [Fact]
    public void Stop_sem_dispositivo_nao_trava()
    {
        var provider = new FakeProvider { FailuresBeforeSuccess = int.MaxValue };
        using var reader = new PedalReader(provider, "fake");
        reader.Start();
        Thread.Sleep(100);
        reader.Stop();
        Assert.Equal(ReaderStatus.Stopped, reader.Status);
    }

    private static async Task<PedalSample?> WaitForSample(PedalReader reader, int timeoutMs = 2000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (reader.Latest is { } s) return s;
            await Task.Delay(5);
        }

        return reader.Latest;
    }
}

public class DemoInputProviderTests
{
    [Fact]
    public void Demo_expoe_um_eixo_e_valores_no_intervalo()
    {
        var demo = new DemoInputProvider();
        Assert.Single(demo.ListDevices());
        using var dev = demo.Open(DemoInputProvider.DemoDeviceId);
        Assert.Single(dev.Axes);
        for (int i = 0; i < 20; i++)
        {
            int v = dev.ReadAxes()[0];
            Assert.InRange(v, 0, 65535);
            Thread.Sleep(5);
        }
    }

    [Fact]
    public void Demo_rejeita_identificador_desconhecido()
    {
        Assert.Throws<InputDeviceException>(() => new DemoInputProvider().Open("outro"));
    }
}
