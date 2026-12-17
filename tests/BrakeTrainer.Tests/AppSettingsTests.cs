using BrakeTrainer.Core.Profiles;
using Xunit;

namespace BrakeTrainer.Tests;

public class AppSettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "btp-settings-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Salva_e_recarrega_o_nome_do_usuario()
    {
        var store = new AppSettingsStore(Path.Combine(_dir, "settings.json"));
        store.Save(new AppSettings("Kiko"));
        Assert.Equal("Kiko", new AppSettingsStore(store.Path).Load().UserName);
    }

    [Fact]
    public void Arquivo_invalido_usa_padrao()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "não é json");
        Assert.Equal("Piloto", new AppSettingsStore(path).Load().UserName);
    }
}
