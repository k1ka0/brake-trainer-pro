namespace BrakeTrainer.App.ViewModels;

/// <summary>Exercício escolhido para a evolução. O texto da caixa é o nome.</summary>
public sealed record TrendOption(string Id, string Name)
{
    public override string ToString() => Name;
}
