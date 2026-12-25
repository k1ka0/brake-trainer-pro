using BrakeTrainer.Core.Training;
using Xunit;

namespace BrakeTrainer.Tests;

public class DiagnosisTests
{
    // Curva: 0 até 0,5 s, depois 60% sustentado até 8 s, depois solta até 0 em 2 s.
    private static double Ref(double t) =>
        t < 0.5 ? 0 : t <= 8 ? 60 : Math.Max(0, 60 - (t - 8) * 30);

    private static List<(double T, double Pct)> Make(Func<double, double> pct, double seconds = 10)
    {
        var list = new List<(double, double)>();
        for (int i = 0; i <= (int)(seconds * 1000); i++)
        {
            double t = i / 1000.0;
            list.Add((t, pct(t)));
        }

        return list;
    }

    [Fact]
    public void Execucao_perfeita_recebe_elogio_e_nenhuma_correcao()
    {
        var tips = Diagnosis.Analyze(Make(Ref), Ref, 3);
        Assert.Single(tips);
        Assert.Contains("consistente", tips[0]);
    }

    [Fact]
    public void Comecar_tarde_e_apontado()
    {
        var tips = Diagnosis.Analyze(Make(t => t < 2.5 ? 0 : Ref(t)), Ref, 3);
        Assert.Contains(tips, x => x.Contains("demorou") && x.Contains("2,0 s"));
    }

    [Fact]
    public void Acima_da_curva_e_apontado()
    {
        var tips = Diagnosis.Analyze(Make(t => Math.Min(100, Ref(t) + 8)), Ref, 3);
        Assert.Contains(tips, x => x.Contains("acima da curva"));
    }

    [Fact]
    public void Abaixo_da_curva_e_apontado()
    {
        var tips = Diagnosis.Analyze(Make(t => Math.Max(0, Ref(t) - 8)), Ref, 3);
        Assert.Contains(tips, x => x.Contains("abaixo da curva"));
    }

    [Fact]
    public void Oscilacao_e_apontada()
    {
        var tips = Diagnosis.Analyze(Make(t => Ref(t) + (((int)(t * 5)) % 2 == 0 ? 7 : -7)), Ref, 3);
        Assert.Contains(tips, x => x.Contains("oscilou"));
    }

    [Fact]
    public void Soltar_mais_rapido_que_a_curva_e_apontado()
    {
        var tips = Diagnosis.Analyze(Make(t => t < 8 ? Ref(t) : Math.Max(0, Ref(t) - 12)), Ref, 3);
        Assert.Contains(tips, x => x.Contains("mais rápido que a curva"));
    }

    [Fact]
    public void Sem_amostras_suficientes_nao_ha_dica()
    {
        Assert.Empty(Diagnosis.Analyze(new List<(double, double)>(), Ref, 3));
    }

    [Fact]
    public void No_maximo_tres_dicas()
    {
        var tips = Diagnosis.Analyze(Make(t => t < 2.5 ? 0 : (((int)(t * 5)) % 2 == 0 ? 90 : 20)), Ref, 3);
        Assert.True(tips.Count <= Diagnosis.MaxTips);
    }

    [Fact]
    public void Frear_antes_da_curva_e_classificado()
    {
        // Curva começa em 2,5 s; o usuário aperta já em 0,5 s, 2 s antes.
        double RefLate(double t) => t < 2.5 ? 0 : t <= 8 ? 60 : Math.Max(0, 60 - (t - 8) * 30);
        var f = Diagnosis.AnalyzeFindings(Make(t => t < 0.5 ? 0 : t < 2.5 ? 30 : RefLate(t)), RefLate, 3);
        Assert.Contains(f, x => x.Kind == DiagnosisKind.FrenouCedo);
    }

    [Fact]
    public void Pico_acima_da_curva_e_classificado()
    {
        var f = Diagnosis.AnalyzeFindings(Make(t => t > 3 && t < 5 ? 85 : Ref(t)), Ref, 3);
        Assert.Contains(f, x => x.Kind == DiagnosisKind.PicoExagerado);
    }

    [Fact]
    public void Pico_fraco_e_classificado()
    {
        // Curva com um pico isolado de 90% em 4 s; o usuário fica no platô de 60% e não chega ao pico.
        double Spiky(double t) => t > 4 && t < 4.5 ? 90 : Ref(t);
        var f = Diagnosis.AnalyzeFindings(Make(t => Math.Min(Spiky(t), 60)), Spiky, 3);
        Assert.Contains(f, x => x.Kind == DiagnosisKind.PicoFraco);
    }

    [Fact]
    public void Execucao_perfeita_continua_sem_erro_classificado()
    {
        var f = Diagnosis.AnalyzeFindings(Make(Ref), Ref, 3);
        Assert.Single(f);
        Assert.Equal(DiagnosisKind.Consistente, f[0].Kind);
    }
}
