namespace BrakeTrainer.Core.Telemetry;

/// <summary>
/// Um instante da telemetria. Lat, Lon, velocidade (m/s) e distância na volta (m) são NaN
/// quando o arquivo não tem esses canais.
/// </summary>
public sealed record IbtSample(
    double SessionTime,
    int Lap,
    double LapDistPct,
    double Brake,
    double Lat = double.NaN,
    double Lon = double.NaN,
    double SpeedMs = double.NaN,
    double LapDistM = double.NaN);

/// <summary>
/// Leitor de arquivos .ibt do iRacing (gravados em Documents\iRacing\telemetry com Alt+L).
/// Segue o layout documentado pelo SDK: cabeçalho de 112 bytes, subcabeçalho de disco de 32 bytes,
/// um descritor de 144 bytes por variável e linhas de dados de tamanho fixo.
/// Lê só os canais necessários e não carrega o arquivo inteiro na memória.
/// </summary>
public static class IbtReader
{
    private const int HeaderSize = 112;
    private const int DiskSubHeaderSize = 32;
    private const int VarHeaderSize = 144;

    private const int TypeChar = 0, TypeBool = 1, TypeInt = 2, TypeBitField = 3, TypeFloat = 4, TypeDouble = 5;

    /// <summary>Lê as amostras em ordem. Lança InvalidDataException se o arquivo não tiver o layout esperado.</summary>
    public static IEnumerable<IbtSample> ReadSamples(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan);
        using var br = new BinaryReader(fs);

        byte[] header = ReadExact(br, HeaderSize, "cabeçalho");
        int numVars = Int32(header, 24);
        int varHeaderOffset = Int32(header, 28);
        int bufLen = Int32(header, 36);
        int telemetryOffset = Int32(header, 52); // varBuf[0].bufOffset
        if (numVars <= 0 || bufLen <= 0 || telemetryOffset <= 0 || varHeaderOffset <= 0)
        {
            throw new InvalidDataException("Cabeçalho .ibt inválido: contagens ou offsets zerados.");
        }

        fs.Position = HeaderSize;
        byte[] disk = ReadExact(br, DiskSubHeaderSize, "subcabeçalho de disco");
        int recordCount = Int32(disk, 28);

        fs.Position = varHeaderOffset;
        var vars = new Dictionary<string, (int Type, int Offset)>(StringComparer.Ordinal);
        for (int i = 0; i < numVars; i++)
        {
            byte[] vh = ReadExact(br, VarHeaderSize, "descritor de variável");
            vars[CString(vh, 16, 32)] = (Int32(vh, 0), Int32(vh, 4));
        }

        var sessionTime = Need(vars, "SessionTime", TypeDouble);
        var lap = Need(vars, "Lap", TypeInt);
        var lapDist = Need(vars, "LapDistPct", TypeFloat);
        var brake = Need(vars, "Brake", TypeFloat);
        var lat = Optional(vars, "Lat");
        var lon = Optional(vars, "Lon");
        var speed = Optional(vars, "Speed");
        var lapDistM = Optional(vars, "LapDist");

        fs.Position = telemetryOffset;
        long available = (fs.Length - telemetryOffset) / bufLen;
        long count = recordCount > 0 ? Math.Min(recordCount, available) : available;

        byte[] row = new byte[bufLen];
        for (long i = 0; i < count; i++)
        {
            ReadExact(br, row, bufLen);
            yield return new IbtSample(
                Double(row, sessionTime.Offset),
                Int32(row, lap.Offset),
                Single(row, lapDist.Offset),
                Single(row, brake.Offset),
                Number(row, lat),
                Number(row, lon),
                Number(row, speed),
                Number(row, lapDistM));
        }
    }

    private static (int Type, int Offset) Need(Dictionary<string, (int Type, int Offset)> vars, string name, int expectedType)
    {
        if (!vars.TryGetValue(name, out var v))
        {
            throw new InvalidDataException($"Canal '{name}' não existe neste arquivo .ibt.");
        }

        if (v.Type != expectedType)
        {
            throw new InvalidDataException($"Canal '{name}' tem tipo {v.Type}; esperado {expectedType}.");
        }

        return v;
    }

    private static (int Type, int Offset)? Optional(Dictionary<string, (int Type, int Offset)> vars, string name) =>
        vars.TryGetValue(name, out var v) ? v : null;

    private static double Number(byte[] row, (int Type, int Offset)? v)
    {
        if (v is not { } x)
        {
            return double.NaN;
        }

        return x.Type switch
        {
            TypeDouble => Double(row, x.Offset),
            TypeFloat => Single(row, x.Offset),
            TypeInt => Int32(row, x.Offset),
            _ => double.NaN,
        };
    }

    private static byte[] ReadExact(BinaryReader br, int count, string what)
    {
        byte[] buf = br.ReadBytes(count);
        if (buf.Length != count)
        {
            throw new InvalidDataException($"Arquivo .ibt truncado ao ler o {what}.");
        }

        return buf;
    }

    private static void ReadExact(BinaryReader br, byte[] buf, int count)
    {
        if (br.Read(buf, 0, count) != count)
        {
            throw new InvalidDataException("Arquivo .ibt truncado nas linhas de dados.");
        }
    }

    private static int Int32(byte[] b, int off) => BitConverter.ToInt32(b, off);
    private static float Single(byte[] b, int off) => BitConverter.ToSingle(b, off);
    private static double Double(byte[] b, int off) => BitConverter.ToDouble(b, off);

    private static string CString(byte[] b, int off, int len)
    {
        int end = Array.IndexOf(b, (byte)0, off, len);
        if (end < 0) end = off + len;
        return System.Text.Encoding.ASCII.GetString(b, off, end - off);
    }
}
