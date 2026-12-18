namespace BrakeTrainer.App.ViewModels;

/// <summary>Opção de filtro do histórico. Id nulo significa "todos".</summary>
public sealed record FilterOption(string? Id, string Label)
{
    public override string ToString() => Label;
}

/// <summary>Linha da lista de recordes pessoais.</summary>
public sealed record RecordRow(string Exercise, string Best);
