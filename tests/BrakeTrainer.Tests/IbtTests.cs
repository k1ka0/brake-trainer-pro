using System.Text;
using BrakeTrainer.Core.Exercises;
using BrakeTrainer.Core.Telemetry;
using Xunit;

namespace BrakeTrainer.Tests;

/// <summary>Escreve um .ibt mínimo seguindo o layout documentado do SDK do iRacing.</summary>
internal static class IbtWriter
{
    public const int BufLen = 32; // SessionTime(8) + Lap(4) + LapDistPct(4) + Brake(4) + pad até 32

    public static void Write(string path, IEnumerable<(double T, int Lap, double Dist, double Brake)> rows)
    {
        var list = rows.ToList();
        const int numVars = 4;
        int varHeaderOffset = 112 + 32;
        int sessionInfoOffset = varHeaderOffset + numVars * 144;
        byte[] yaml = Encoding.ASCII.GetBytes("---\n");
        int telemetryOffset = sessionInfoOffset + yaml.Length;

        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        // irsdk_header (112 bytes)
        bw.Write(2);                 // ver
        bw.Write(0);                 // status
        bw.Write(60);                // tickRate
        bw.Write(0);                 // sessionInfoUpdate
        bw.Write(yaml.Length);       // sessionInfoLen
        bw.Write(sessionInfoOffset); // sessionInfoOffset
        bw.Write(numVars);           // numVars
        bw.Write(varHeaderOffset);   // varHeaderOffset
        bw.Write(1);                 // numBuf
        bw.Write(BufLen);            // bufLen
        bw.Write(new byte[8]);       // pad
        bw.Write(0); bw.Write(telemetryOffset); bw.Write(0); bw.Write(0); // varBuf[0]
        bw.Write(new byte[48]);      // varBuf[1..3]
        // irsdk_diskSubHeader (32 bytes)
        bw.Write(1700000000L);
        bw.Write(0.0);
        bw.Write(list.Count / 60.0);
        bw.Write(0);                                // sessionLapCount
        bw.Write(list.Count);                       // sessionRecordCount
        // varHeaders
        WriteVar(bw, 5, 0, "SessionTime");
        WriteVar(bw, 2, 8, "Lap");
        WriteVar(bw, 4, 12, "LapDistPct");
        WriteVar(bw, 4, 16, "Brake");
        bw.Write(yaml);
        foreach (var r in list)
        {
            bw.Write(r.T);
            bw.Write(r.Lap);
            bw.Write((float)r.Dist);
            bw.Write((float)r.Brake);
            bw.Write(new byte[BufLen - 20]);
        }

        bw.Flush();
        File.WriteAllBytes(path, ms.ToArray());
    }

    private static void WriteVar(BinaryWriter bw, int type, int offset, string name)
    {
        bw.Write(type);
        bw.Write(offset);
        bw.Write(1);
        bw.Write((byte)0);
        bw.Write(new byte[3]);
        byte[] n = new byte[32];
        Encoding.ASCII.GetBytes(name).CopyTo(n, 0);
        bw.Write(n);
        bw.Write(new byte[64]);
        bw.Write(new byte[32]);
    }
}

public class IbtTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "btp-ibt-" + Guid.NewGuid().ToString("N"));

    public IbtTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    /// <summary>Volta de 60 Hz com UM trecho de freio de 0,8 a 80% por 2 s, entre 30% e 60% da pista.</summary>
    private static IEnumerable<(double T, int Lap, double Dist, double Brake)> Lap(int lap, double t0, double distFrom = 0, double distTo = 1)
    {
        int n = 60 * 20; // 20 s de volta
        for (int i = 0; i < n; i++)
        {
            double t = t0 + i / 60.0;
            double dist = distFrom + (distTo - distFrom) * i / (n - 1);
            double local = i / 60.0;
            double brake = local >= 5 && local < 7 ? 0.8 : 0.0;
            yield return (t, lap, dist, brake);
        }
    }

    [Fact]
    public void Le_as_amostras_do_arquivo()
    {
        string path = Path.Combine(_dir, "teste.ibt");
        IbtWriter.Write(path, Lap(1, 100));
        var samples = IbtReader.ReadSamples(path).ToList();
        Assert.Equal(1200, samples.Count);
        Assert.Equal(1, samples[0].Lap);
        Assert.Equal(100, samples[0].SessionTime, 6);
        Assert.Equal(0.8, samples.Max(s => s.Brake), 5);
        Assert.Equal(1.0, samples[^1].LapDistPct, 5);
    }

    [Fact]
    public void Arquivo_sem_canal_obrigatorio_e_recusado()
    {
        string path = Path.Combine(_dir, "truncado.ibt");
        File.WriteAllBytes(path, new byte[50]);
        Assert.Throws<InvalidDataException>(() => IbtReader.ReadSamples(path).ToList());
    }

    [Fact]
    public void Extrai_uma_frenagem_por_volta_com_pressao_e_duracao_corretas()
    {
        string path = Path.Combine(_dir, "duas.ibt");
        IbtWriter.Write(path, Lap(1, 100).Concat(Lap(2, 120)));
        var samples = IbtReader.ReadSamples(path).ToList();
        var lap1 = samples.Where(s => s.Lap == 1).ToList();

        var zones = BrakeZoneExtractor.Extract(lap1);
        Assert.Single(zones);
        var z = zones[0];
        Assert.Equal(1, z.Lap);
        Assert.InRange(z.Duration, 2.0, 2.9); // 2 s de freio + margens
        Assert.InRange(z.Curve.Max(p => p.Pct), 79, 80.1);
        Assert.Equal(0, z.Curve[0].Pct, 1);
    }

    [Fact]
    public void Volta_incompleta_nao_gera_trecho()
    {
        string path = Path.Combine(_dir, "incompleta.ibt");
        IbtWriter.Write(path, Lap(1, 100, 0, 0.5));
        var lap = IbtReader.ReadSamples(path).ToList();
        Assert.False(BrakeZoneExtractor.IsCompleteLap(lap));
        Assert.Empty(BrakeZoneExtractor.Extract(lap));
    }

    [Fact]
    public void Trecho_vira_exercicio_valido_no_carregador_padrao()
    {
        string path = Path.Combine(_dir, "exporta.ibt");
        IbtWriter.Write(path, Lap(1, 100));
        var zone = BrakeZoneExtractor.Extract(IbtReader.ReadSamples(path).ToList())[0];
        string json = BrakeZoneExtractor.ToExerciseJson(zone, "Oulton \"Park\"", 1, "oulton-park");
        var ex = ExerciseLoader.Parse(json);
        Assert.Equal("curva", ex.Type);
        Assert.Equal("trecho-oulton-park-01", ex.Id);
        Assert.True(ex.Curve!.Count >= 2);
    }

    /// <summary>Teste com um arquivo real. Só roda se BTP_IBT_SAMPLE apontar para um .ibt.</summary>
    [Fact]
    public void Arquivo_real_do_iracing_quando_informado()
    {
        string? real = Environment.GetEnvironmentVariable("BTP_IBT_SAMPLE");
        if (string.IsNullOrWhiteSpace(real) || !File.Exists(real))
        {
            return;
        }

        var samples = IbtReader.ReadSamples(real).ToList();
        Assert.True(samples.Count > 1000);
        var laps = samples.GroupBy(s => s.Lap).Select(g => g.ToList()).ToList();
        int complete = laps.Count(BrakeZoneExtractor.IsCompleteLap);
        Assert.True(complete > 0, "nenhuma volta completa no arquivo");

        // Todo trecho de todas as voltas completas precisa passar no carregador oficial.
        int index = 0;
        foreach (var lap in laps.Where(BrakeZoneExtractor.IsCompleteLap))
        {
            foreach (var zone in BrakeZoneExtractor.Extract(lap))
            {
                index++;
                Assert.Equal(0, zone.Curve[0].T, 6);
                var ex = ExerciseLoader.Parse(BrakeZoneExtractor.ToExerciseJson(zone, "real", index, "real"));
                Assert.Equal("curva", ex.Type);
            }
        }
        Assert.True(index > 0, "nenhum trecho extraído do arquivo real");
    }

    [Fact]
    public void Nome_da_pista_vem_do_arquivo_do_iracing()
    {
        Assert.Equal("oulton fosters", BrakeZoneExtractor.TrackFromFileName("C:/x/bmwm2g87_oulton fosters 2026-09-06 19-58-00.ibt"));
        Assert.Equal("okayama full", BrakeZoneExtractor.TrackFromFileName("mx5 cup_okayama full 2011-05-13 10-29-42.ibt"));
        Assert.Equal("arquivo", BrakeZoneExtractor.TrackFromFileName("arquivo.ibt"));
    }

    [Fact]
    public void Slug_remove_acentos_e_simbolos()
    {
        Assert.Equal("oulton-park-gp", BrakeZoneExtractor.Slug("Oulton Park – GP"));
        Assert.Equal("pista", BrakeZoneExtractor.Slug("!!!"));
    }

    [Fact]
    public void Escolhe_a_primeira_volta_completa_com_frenagem()
    {
        string path = Path.Combine(_dir, "escolha.ibt");
        IbtWriter.Write(path, Lap(1, 100, 0, 0.5).Concat(Lap(2, 120)));
        var result = BrakeZoneExtractor.FastestLapWithBraking(IbtReader.ReadSamples(path));
        Assert.NotNull(result);
        Assert.Equal(2, result!.Value.Lap);
        Assert.Single(result.Value.Zones);
    }

    [Fact]
    public void Freio_com_o_carro_parado_nao_vira_frenagem()
    {
        // 10 s de volta a 60 Hz; entre 1 s e 2 s o freio está em 80%, mas a distância não muda (carro parado).
        var lap = new List<(double T, int Lap, double Dist, double Brake)>();
        int n = 600;
        for (int i = 0; i < n; i++)
        {
            double pct = i / (double)n;
            bool stopped = i >= 60 && i < 120;
            double dist = 2600 * (stopped ? 60 / (double)n : pct);
            lap.Add((i / 60.0, 1, pct, stopped ? 0.8 : 0));
        }
        var samples = lap.Select(s => new IbtSample(s.T, s.Lap, s.Dist, s.Brake, double.NaN, double.NaN, 0,
            2600 * (s.T >= 1 && s.T < 2 ? 60 / 600.0 : s.Dist / 2600.0) * 2600)).ToList();
        Assert.True(BrakeZoneExtractor.IsCompleteLap(samples));
        Assert.Empty(BrakeZoneExtractor.Extract(samples));
    }
}
