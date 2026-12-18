using System.Globalization;
using System.Text;

namespace BrakeTrainer.Core.Persistence;

/// <summary>CSV do histórico (';' e decimal ',' para o Excel em pt-BR).</summary>
public static class HistoryExport
{
    public static string ToCsv(IEnumerable<AttemptRecord> attempts)
    {
        var ci = CultureInfo.GetCultureInfo("pt-BR");
        var sb = new StringBuilder();
        sb.Append("data;exercicio;pedal;nota;erro_medio_pp;desvio_pp;resposta_s;tempo_dentro_pct").Append('\n');
        foreach (AttemptRecord a in attempts)
        {
            sb.Append(a.When.ToString("yyyy-MM-dd HH:mm:ss", ci)).Append(';')
              .Append(Escape(a.ExerciseName)).Append(';')
              .Append(Escape(a.Pedal)).Append(';')
              .Append(Num(a.Score)).Append(';')
              .Append(Num(a.MeanErrorPp)).Append(';')
              .Append(Num(a.StdDevPp)).Append(';')
              .Append(Num(a.ResponseSeconds)).Append(';')
              .Append(Num(a.InsideTolerancePct)).Append('\n');
        }

        return sb.ToString();
    }

    private static string Num(double? v) => v is double d ? d.ToString("F2", CultureInfo.GetCultureInfo("pt-BR")) : string.Empty;

    private static string Escape(string s) => s.Contains(';') || s.Contains('"') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
}
