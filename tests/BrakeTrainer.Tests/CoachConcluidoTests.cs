using BrakeTrainer.Core.Audio;
using Xunit;

namespace BrakeTrainer.Tests;

public class CoachConcluidoTests
{
    [Fact]
    public void Aviso_de_fim_de_tentativa_diz_concluido()
    {
        Assert.Equal("Concluído.", CuePhrases.Text(CoachCue.Concluido));
    }
}
