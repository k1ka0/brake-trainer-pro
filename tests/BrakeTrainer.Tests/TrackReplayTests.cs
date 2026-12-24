using BrakeTrainer.Core.Exercises;
using BrakeTrainer.Core.Telemetry;
using Xunit;

namespace BrakeTrainer.Tests;

public class TrackReplayTests
{
    private const double MetersPerDegreeLat = 6371000.0 * Math.PI / 180.0;

    /// <summary>Volta circular de raio R, 60 Hz, 20 m/s, com freio entre 10% e 20% da volta.</summary>
    private static List<IbtSample> CircleLap(double radius = 100, double seconds = 60, double lat0 = 53.1, double lon0 = -2.6)
    {
        var list = new List<IbtSample>();
        int n = (int)(60 * seconds);
        for (int i = 0; i < n; i++)
        {
            double t = i / 60.0;
            double theta = 2 * Math.PI * i / n;
            double lat = lat0 + radius * Math.Sin(theta) / MetersPerDegreeLat;
            double lon = lon0 + radius * Math.Cos(theta) / (MetersPerDegreeLat * Math.Cos(lat0 * Math.PI / 180));
            double brake = theta > 2 * Math.PI * 0.1 && theta < 2 * Math.PI * 0.2 ? 0.8 : 0;
            list.Add(new IbtSample(t, 1, (double)i / n, brake, lat, lon, 20, radius * theta));
        }

        return list;
    }

    [Fact]
    public void Traçado_fica_a_20_Hz_com_o_comprimento_da_volta()
    {
        var replay = TrackReplay.FromLap(CircleLap())!;
        Assert.InRange(replay.Samples.Count, 1195, 1205);
        Assert.InRange(replay.LapLengthM, 620, 630); // 2 * pi * 100 m
        Assert.InRange(replay.DurationSeconds, 59, 60);
    }

    [Fact]
    public void Posicao_projetada_fica_no_raio_correto()
    {
        // A origem da projeção é o primeiro ponto da volta, que está em (R, 0) do centro: o centro fica em (-R, 0).
        var replay = TrackReplay.FromLap(CircleLap())!;
        foreach (ReplaySample s in replay.Samples.Skip(10).Take(50))
        {
            Assert.InRange(Math.Sqrt((s.X + 100) * (s.X + 100) + s.Y * s.Y), 99, 101);
        }
    }

    [Fact]
    public void Sem_latitude_ou_longitude_nao_ha_traçado()
    {
        var list = CircleLap().Select(s => s with { Lat = double.NaN }).ToList();
        Assert.Null(TrackReplay.FromLap(list));
    }

    [Fact]
    public void Interpola_a_posicao_em_uma_distancia()
    {
        var replay = TrackReplay.FromLap(CircleLap())!;
        // Um quarto de volta: centro em (-100, 0) na projeção, ponto em (-100, 100).
        ReplaySample s = replay.AtDistance(replay.LapLengthM / 4);
        Assert.InRange(s.X, -102, -98);
        Assert.InRange(s.Y, 98, 102);
    }

    [Fact]
    public void Tempo_e_distancia_sao_consistentes()
    {
        var replay = TrackReplay.FromLap(CircleLap())!;
        double t = replay.TimeAtDistance(300);
        Assert.InRange(replay.AtTime(t).D, 299, 301);
    }

    [Fact]
    public void Direcao_do_carro_acompanha_o_movimento()
    {
        var replay = TrackReplay.FromLap(CircleLap())!;
        // No início o carro anda para o norte (eixo y positivo): direção perto de 0 rad.
        double h = replay.HeadingAt(replay.TimeAtDistance(1));
        Assert.InRange(Math.Abs(h), 0, 0.2);
    }

    [Fact]
    public void Traçado_sobrevive_a_ida_e_volta_pelo_json()
    {
        var replay = TrackReplay.FromLap(CircleLap())!;
        var back = TrackReplay.FromJson(replay.ToJson());
        Assert.NotNull(back);
        Assert.Equal(replay.Samples.Count, back!.Samples.Count);
        Assert.Equal(replay.LapLengthM, back.LapLengthM, 3);
    }

    [Fact]
    public void Json_invalido_nao_gera_traçado()
    {
        Assert.Null(TrackReplay.FromJson("{ isso não é json"));
        Assert.Null(TrackReplay.FromJson("{\"voltaM\":10,\"amostras\":[]}"));
    }

    [Fact]
    public void Zona_exportada_leva_pista_e_posicao_para_o_mapa()
    {
        var curve = new List<(double T, double Pct)> { (0, 0), (0.5, 80), (2, 80), (2.5, 0) };
        var zone = new BrakeZone(3, 0.25, 2.5, curve, 1200.5, 1290.0);
        ExerciseDefinition ex = ExerciseLoader.Parse(BrakeZoneExtractor.ToExerciseJson(zone, "Pista X", 2, "pista-x"));
        Assert.Equal("pista-x", ex.Track);
        Assert.Equal(1200.5, ex.TrackStartM!.Value, 3);
        Assert.Equal(1290.0, ex.TrackEndM!.Value, 3);
    }

    [Fact]
    public void Zona_sem_posicao_exporta_sem_campos_de_mapa()
    {
        var curve = new List<(double T, double Pct)> { (0, 0), (2, 80) };
        var zone = new BrakeZone(3, 0.25, 2, curve);
        ExerciseDefinition ex = ExerciseLoader.Parse(BrakeZoneExtractor.ToExerciseJson(zone, "Pista X", 1, "pista-x"));
        Assert.Null(ex.Track);
        Assert.Null(ex.TrackStartM);
    }

    /// <summary>Com o arquivo real do iRacing (BTP_IBT_SAMPLE): o traçado da volta tem um comprimento de pista plausível.</summary>
    [Fact]
    public void Arquivo_real_gera_traçado_com_comprimento_de_pista()
    {
        string? real = Environment.GetEnvironmentVariable("BTP_IBT_SAMPLE");
        if (string.IsNullOrWhiteSpace(real) || !File.Exists(real))
        {
            return;
        }

        var found = BrakeZoneExtractor.FastestLapWithBraking(IbtReader.ReadSamples(real).ToList());
        Assert.NotNull(found);
        var lap = IbtReader.ReadSamples(real).Where(s => s.Lap == found!.Value.Lap).ToList();
        var replay = TrackReplay.FromLap(lap);
        Assert.NotNull(replay);
        Assert.InRange(replay!.LapLengthM, 2000, 8000);
    }
}
