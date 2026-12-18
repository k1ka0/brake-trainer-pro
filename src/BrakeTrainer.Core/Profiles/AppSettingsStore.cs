using System.Text.Json;

namespace BrakeTrainer.Core.Profiles;

/// <summary>Preferências gerais do aplicativo (idioma fixo em pt-BR nesta versão).</summary>
public sealed record AppSettings(
    string UserName = "Piloto",
    bool AudioEnabled = true,
    int AudioVolume = 80,
    string? AudioVoice = null,
    bool AudioDiscreet = false,
    bool AudioTone = true);

/// <summary>Salva e carrega as preferências em JSON. Arquivo inválido vira configuração padrão, sem apagar nada.</summary>
public sealed class AppSettingsStore
{
    private readonly string _path;

    public AppSettingsStore(string path)
    {
        _path = path;
    }

    public string Path => _path;

    public AppSettings Load()
    {
        if (!File.Exists(_path))
        {
            return new AppSettings();
        }

        try
        {
            var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path));
            if (loaded is null || string.IsNullOrWhiteSpace(loaded.UserName))
            {
                return new AppSettings();
            }

            return loaded;
        }
        catch (JsonException)
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        string? dir = System.IO.Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, _path, overwrite: true);
    }
}
