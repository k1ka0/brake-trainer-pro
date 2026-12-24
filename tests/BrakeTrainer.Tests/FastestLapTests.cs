using BrakeTrainer.Core.Telemetry;
using Xunit;

namespace BrakeTrainer.Tests;

public class FastestLapTests
{
    /// <summary>Volta de 60 Hz com freio entre 30% e 35% da pista. Com dirty=true tem um salto de posição e volta.</summary>
    private static List<IbtSample> Lap(int lapNo, double startT, double seconds, bool dirty = false)
    {
        var list = new List<IbtSample>();
        int n = (int)(seconds * 60);
        for (int i = 0; i < n; i++)
        {
            double pct = i / (double)(n - 1);
            if (dirty && i >= 300 && i < 330)
            {
                pct = Math.Min(1, pct + 0.5);
            }

            double brake = pct > 0.3 && pct < 0.35 ? 0.8 : 0;
            list.Add(new IbtSample(startT + i / 60.0, lapNo, pct, brake, double.NaN, double.NaN, 30, pct * 2600));
        }

        return list;
    }

    [Fact]
    public void Escolhe_a_volta_limpa_mais_rapida()
    {
        var samples = Lap(1, 0, 100)
            .Concat(Lap(2, 100, 70, dirty: true)) // mais rápida, mas suja: fica de fora
            .Concat(Lap(3, 170, 80))
            .ToList();

        var found = BrakeZoneExtractor.FastestLapWithBraking(samples);
        Assert.NotNull(found);
        Assert.Equal(3, found!.Value.Lap);
        Assert.InRange(found.Value.LapTimeSeconds, 79, 81);
    }

    [Fact]
    public void Volta_com_salto_de_posicao_nao_e_limpa()
    {
        Assert.False(BrakeZoneExtractor.IsCompleteLap(Lap(2, 0, 70, dirty: true)));
    }

    [Fact]
    public void Volta_que_nao_cobre_a_pista_inteira_nao_e_limpa()
    {
        var partial = Lap(1, 0, 100).Where(s => s.LapDistPct >= 0.1).ToList();
        Assert.False(BrakeZoneExtractor.IsCompleteLap(partial));
    }

    [Fact]
    public void Sem_volta_limpa_nao_ha_resultado()
    {
        var samples = Lap(2, 0, 70, dirty: true).ToList();
        Assert.Null(BrakeZoneExtractor.FastestLapWithBraking(samples));
    }
}
