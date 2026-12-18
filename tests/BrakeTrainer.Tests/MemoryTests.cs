using BrakeTrainer.Core.Training;
using Xunit;

namespace BrakeTrainer.Tests;

public class MemoryModeTests
{
    [Fact]
    public void Duas_primeiras_tentativas_mostram_a_referencia()
    {
        Assert.False(MemoryMode.ShouldHideReference(1));
        Assert.False(MemoryMode.ShouldHideReference(2));
    }

    [Fact]
    public void A_partir_da_terceira_a_referencia_fica_oculta()
    {
        Assert.True(MemoryMode.ShouldHideReference(3));
        Assert.True(MemoryMode.ShouldHideReference(10));
    }

    [Fact]
    public void Inicio_pode_ser_ajustado()
    {
        Assert.False(MemoryMode.ShouldHideReference(4, startRepetition: 5));
        Assert.True(MemoryMode.ShouldHideReference(5, startRepetition: 5));
    }
}
