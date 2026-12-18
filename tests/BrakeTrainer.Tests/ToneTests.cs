using BrakeTrainer.Core.Audio;
using Xunit;

namespace BrakeTrainer.Tests;

public class PitchMapperTests
{
    [Fact]
    public void Dentro_da_tolerancia_usa_a_referencia()
    {
        Assert.Equal(440, PitchMapper.FrequencyHz(62, 60, 3), 6);
        Assert.Equal(440, PitchMapper.FrequencyHz(60, 60, 3), 6);
    }

    [Fact]
    public void Acima_do_alvo_sobe_e_abaixo_desce()
    {
        Assert.True(PitchMapper.FrequencyHz(70, 60, 3) > 440);
        Assert.True(PitchMapper.FrequencyHz(50, 60, 3) < 440);
    }

    [Fact]
    public void Mais_desvio_gera_tom_mais_extremo()
    {
        Assert.True(PitchMapper.FrequencyHz(70, 60, 3) > PitchMapper.FrequencyHz(65, 60, 3));
        Assert.True(PitchMapper.FrequencyHz(50, 60, 3) < PitchMapper.FrequencyHz(55, 60, 3));
    }

    [Fact]
    public void Simetrico_em_semitons()
    {
        double up = PitchMapper.FrequencyHz(70, 60, 3);
        double down = PitchMapper.FrequencyHz(50, 60, 3);
        Assert.Equal(440.0 * 440.0, up * down, 3);
    }

    [Fact]
    public void Limite_e_uma_oitava()
    {
        Assert.Equal(880, PitchMapper.FrequencyHz(200, 60, 3), 3);
        Assert.Equal(220, PitchMapper.FrequencyHz(-100, 60, 3), 3);
    }
}
