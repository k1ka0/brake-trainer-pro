using BrakeTrainer.Input.DirectInput;
using Xunit;

namespace BrakeTrainer.Tests;

/// <summary>Testes de integração com o DirectInput real do Windows (não exigem pedal conectado).</summary>
public class DirectInputProviderTests
{
    [Fact]
    public void Inicializa_e_lista_dispositivos_sem_lancar_excecao()
    {
        using var provider = new DirectInputProvider(IntPtr.Zero);
        var devices = provider.ListDevices();
        Assert.NotNull(devices);
        foreach (var d in devices)
        {
            Assert.False(string.IsNullOrWhiteSpace(d.Name));
            Assert.True(Guid.TryParse(d.Id, out _));
        }
    }
}
