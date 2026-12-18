using BrakeTrainer.Core.Audio;
using BrakeTrainer.Core.Profiles;
using BrakeTrainer.Core.Training;
using Xunit;

namespace BrakeTrainer.Tests;

internal sealed class FakeSpeaker : ICueSpeaker
{
    public List<string> Said { get; } = new();

    public void Speak(string text, bool interrupt) => Said.Add(text);
}

public class CoachEngineTests
{
    private const double Tol = 3;

    /// <summary>Alimenta amostras a 100 Hz com uma pressão fixa e referência 60, por "seconds" a partir de t0.</summary>
    private static double Feed(CoachEngine c, double t0, double seconds, double pct, double reference = 60, int trend = 0)
    {
        double t = t0;
        for (int i = 0; i < seconds * 100; i++)
        {
            t += 0.01;
            c.Update(t, pct, reference, Tol, trend);
        }

        return t;
    }

    [Fact]
    public void Fala_aumente_quando_fica_abaixo_do_alvo()
    {
        var sp = new FakeSpeaker();
        var c = new CoachEngine(new CoachOptions(), sp);
        c.Reset();
        Feed(c, 0, 1.0, pct: 40);
        Assert.Equal(new[] { "Aumente a pressão." }, sp.Said);
    }

    [Fact]
    public void Nao_repete_o_mesmo_aviso_dentro_do_cooldown()
    {
        var sp = new FakeSpeaker();
        var c = new CoachEngine(new CoachOptions(CooldownSeconds: 3), sp);
        c.Reset();
        double t = Feed(c, 0, 1.0, pct: 40);     // fala "Aumente" em ~0,4 s
        t = Feed(c, t, 0.5, pct: 60);             // volta ao alvo: "Mantenha" (zona mudou)
        t = Feed(c, t, 0.5, pct: 40);             // abaixo de novo, mas ainda dentro de 3 s do "Aumente"
        Assert.Equal(new[] { "Aumente a pressão.", "Mantenha." }, sp.Said);
    }

    [Fact]
    public void Oscilacao_rapida_nao_gera_aviso()
    {
        var sp = new FakeSpeaker();
        var c = new CoachEngine(new CoachOptions(), sp);
        c.Reset();
        double t = 0;
        for (int i = 0; i < 40; i++)               // alterna a cada 100 ms
        {
            t = Feed(c, t, 0.1, pct: i % 2 == 0 ? 40 : 60);
        }

        Assert.Empty(sp.Said);
    }

    [Fact]
    public void Modo_discreto_so_avisa_depois_de_dois_segundos_fora_do_alvo()
    {
        var sp = new FakeSpeaker();
        var c = new CoachEngine(new CoachOptions(Discreet: true), sp);
        c.Reset();
        Feed(c, 0, 1.5, pct: 40);
        Assert.Empty(sp.Said);
        Feed(c, 1.5, 1.0, pct: 40);
        Assert.Single(sp.Said);
    }

    [Fact]
    public void Desligado_nao_fala_nada()
    {
        var sp = new FakeSpeaker();
        var c = new CoachEngine(new CoachOptions(Enabled: false), sp);
        c.Reset();
        Feed(c, 0, 2.0, pct: 40);
        c.SpeakNow(CoachCue.Comece);
        Assert.Empty(sp.Said);
    }

    [Fact]
    public void Usa_reduza_gradualmente_quando_a_referencia_desce()
    {
        var sp = new FakeSpeaker();
        var c = new CoachEngine(new CoachOptions(), sp);
        c.Reset();
        Feed(c, 0, 1.0, pct: 80, reference: 60, trend: -1);
        Assert.Equal(new[] { "Reduza gradualmente." }, sp.Said);
    }

    [Fact]
    public void Contagem_regressiva_ignora_cooldown()
    {
        var sp = new FakeSpeaker();
        var c = new CoachEngine(new CoachOptions(), sp);
        c.Reset();
        c.SpeakNow(CoachCue.Contagem3);
        c.SpeakNow(CoachCue.Contagem2);
        c.SpeakNow(CoachCue.Contagem1);
        Assert.Equal(new[] { "Três.", "Dois.", "Um." }, sp.Said);
    }

    [Fact]
    public void Todo_aviso_tem_texto_em_portugues()
    {
        foreach (CoachCue cue in Enum.GetValues<CoachCue>())
        {
            Assert.False(string.IsNullOrWhiteSpace(CuePhrases.Text(cue)), cue.ToString());
        }
    }
}

public class AppSettingsAudioTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "btp-audio-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Salva_preferencias_de_audio()
    {
        var store = new AppSettingsStore(Path.Combine(_dir, "s.json"));
        store.Save(new AppSettings("Kiko", AudioEnabled: false, AudioVolume: 35, AudioVoice: "Microsoft Daniel", AudioDiscreet: true));
        var loaded = new AppSettingsStore(store.Path).Load();
        Assert.False(loaded.AudioEnabled);
        Assert.Equal(35, loaded.AudioVolume);
        Assert.Equal("Microsoft Daniel", loaded.AudioVoice);
        Assert.True(loaded.AudioDiscreet);
    }

    [Fact]
    public void Arquivo_antigo_so_com_nome_recebe_audio_padrao()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "s.json");
        File.WriteAllText(path, "{\"UserName\":\"Kiko\"}");
        var loaded = new AppSettingsStore(path).Load();
        Assert.Equal("Kiko", loaded.UserName);
        Assert.True(loaded.AudioEnabled);
        Assert.Equal(80, loaded.AudioVolume);
    }
}
