using System.Globalization;
using System.Text;
using BrakeTrainer.Core.Calibration;
using BrakeTrainer.Core.Training;

namespace BrakeTrainer.Core.Recording;

/// <summary>Exporta uma tentativa em CSV (separador ';', decimal ',' para o Excel em pt-BR).</summary>
public static class RecordingExport
{
    public static string ToCsv(IEnumerable<(double T, int Raw)> samples, AxisCalibration calibration, ReferenceCurve curve)
    {
        var ci = CultureInfo.GetCultureInfo("pt-BR");
        var sb = new StringBuilder();
        sb.Append("tempo_s;pressao_pct;referencia_pct;desvio_pp").Append('\n');
        foreach (var (t, raw) in samples)
        {
            double pressure = calibration.Percent(raw);
            double reference = curve.ValueAt(t);
            sb.Append(t.ToString("F3", ci)).Append(';')
              .Append(pressure.ToString("F2", ci)).Append(';')
              .Append(reference.ToString("F2", ci)).Append(';')
              .Append((pressure - reference).ToString("F2", ci)).Append('\n');
        }

        return sb.ToString();
    }
}
