using BrakeTrainer.Core.Training;
using Xunit;

namespace BrakeTrainer.Tests;

public class StoredDiagnosisTests
{
    private static List<(double T, double Pressure, double Reference)> Flat(Func<double, double> pressure, double seconds = 6)
    {
        var list = new List<(double, double, double)>();
        for (int i = 0; i <= (int)(seconds * 100); i++)
        {
            double t = i / 100.0;
            list.Add((t, pressure(t), 60));
        }

        return list;
    }

    [Fact]
    public void Tentativa_no_alvo_fica_consistente()
    {
        var f = StoredDiagnosis.Analyze(Flat(_ => 60), 3);
        Assert.Single(f);
        Assert.Equal(DiagnosisKind.Consistente, f[0].Kind);
    }

    [Fact]
    public void Comecar_tarde_e_reconhecido_pelas_amostras_gravadas()
    {
        var f = StoredDiagnosis.Analyze(Flat(t => t < 2.5 ? 0 : 60), 3);
        Assert.Contains(f, x => x.Kind == DiagnosisKind.ComecoTardio);
    }

    [Fact]
    public void Poucas_amostras_nao_geram_diagnostico()
    {
        Assert.Empty(StoredDiagnosis.Analyze(new List<(double, double, double)> { (0, 0, 0) }, 3));
    }
}
