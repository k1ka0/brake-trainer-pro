using BrakeTrainer.Core.Calibration;
using BrakeTrainer.Core.Profiles;
using Xunit;

namespace BrakeTrainer.Tests;

public class ProfileStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "btp-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Salva_e_recarrega_perfil_com_calibracao_e_tipo()
    {
        var path = Path.Combine(_dir, "profiles.json");
        var store = new ProfileStore(path);
        var profile = new DeviceProfile(
            "guid-1", "G923 Pedals", "0", PedalKind.LoadCell,
            new AxisCalibration(3000, 40000, 0.02, 0.01, true));

        store.Save([profile]);
        var loaded = new ProfileStore(path).Load();

        Assert.Single(loaded);
        Assert.Equal(profile, loaded["guid-1"]);
    }

    [Fact]
    public void Arquivo_inexistente_gera_store_vazio()
    {
        var store = new ProfileStore(Path.Combine(_dir, "nao-existe.json"));
        Assert.Empty(store.Load());
        Assert.Null(store.LoadWarning);
    }

    [Fact]
    public void Arquivo_corrompido_e_preservado_e_gera_aviso()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "profiles.json");
        File.WriteAllText(path, "{ isto não é json");

        var store = new ProfileStore(path);
        var loaded = store.Load();

        Assert.Empty(loaded);
        Assert.NotNull(store.LoadWarning);
        Assert.True(File.Exists(path + ".corrompido"));
    }
}
