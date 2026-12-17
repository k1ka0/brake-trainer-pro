using System.Text.Json;
using System.Text.Json.Serialization;

namespace BrakeTrainer.Core.Profiles;

/// <summary>
/// Persiste perfis por dispositivo em JSON. A escrita é atômica (arquivo temporário + substituição).
/// Se o arquivo estiver corrompido, ele é preservado com a extensão .corrompido e o store começa vazio.
/// </summary>
public sealed class ProfileStore
{
    private const int FormatVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path;

    public ProfileStore(string path)
    {
        _path = path;
    }

    public string Path => _path;

    /// <summary>Aviso gerado no último carregamento (ex.: arquivo corrompido). Nulo quando tudo correu bem.</summary>
    public string? LoadWarning { get; private set; }

    public Dictionary<string, DeviceProfile> Load()
    {
        LoadWarning = null;
        if (!File.Exists(_path))
        {
            return new Dictionary<string, DeviceProfile>();
        }

        try
        {
            var file = JsonSerializer.Deserialize<ProfileFile>(File.ReadAllText(_path), Options);
            return file?.Profiles?.ToDictionary(p => p.DeviceId) ?? new Dictionary<string, DeviceProfile>();
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or NotSupportedException)
        {
            string backup = _path + ".corrompido";
            File.Copy(_path, backup, overwrite: true);
            LoadWarning = $"Arquivo de configurações inválido; cópia salva em {backup}. Usando configurações vazias.";
            return new Dictionary<string, DeviceProfile>();
        }
    }

    public void Save(IEnumerable<DeviceProfile> profiles)
    {
        string? dir = System.IO.Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var file = new ProfileFile(FormatVersion, profiles.ToList());
        string tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(file, Options));
        File.Move(tmp, _path, overwrite: true);
    }

    private sealed record ProfileFile(int Version, List<DeviceProfile>? Profiles);
}
