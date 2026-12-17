namespace BrakeTrainer.App.ViewModels;

/// <summary>Uma tentativa pontuada, mostrada no histórico e no painel.</summary>
public sealed record AttemptRow(DateTime When, string Exercise, string Pedal, double? Score, string Indicators)
{
    public string WhenText => When.ToString("dd/MM HH:mm");

    public string ScoreText => Score is double s ? $"{s:0}" : "—";
}
