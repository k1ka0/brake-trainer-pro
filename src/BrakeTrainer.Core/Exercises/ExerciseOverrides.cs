using System.Text.Json;

namespace BrakeTrainer.Core.Exercises;

/// <summary>Valores escolhidos pelo usuário. Campo nulo = usa o valor do JSON original.</summary>
public sealed record ExerciseOverride(
    double? DuracaoSegundos = null,
    double? ToleranciaPp = null,
    int? Repeticoes = null,
    double? DescansoSegundos = null,
    string? Dificuldade = null,
    double? PressaoAlvo = null);

public static class ExerciseOverrides
{
    /// <summary>Aplica os valores do usuário ao exercício. O resultado passa pela mesma validação do JSON.</summary>
    public static ExerciseDefinition Apply(ExerciseDefinition ex, ExerciseOverride? o)
    {
        if (o is null)
        {
            return ex;
        }

        ExerciseDefinition result = ex with
        {
            DurationSeconds = o.DuracaoSegundos ?? ex.DurationSeconds,
            TolerancePp = o.ToleranciaPp ?? ex.TolerancePp,
            Repetitions = o.Repeticoes ?? ex.Repetitions,
            RestSeconds = o.DescansoSegundos ?? ex.RestSeconds,
            Difficulty = o.Dificuldade ?? ex.Difficulty,
            TargetPercent = o.PressaoAlvo ?? ex.TargetPercent,
        };
        result.Validate();
        return result;
    }
}

/// <summary>Guarda os valores do usuário em JSON, separados dos arquivos de exercício.</summary>
public sealed class ExerciseOverridesStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private readonly string _path;

    public ExerciseOverridesStore(string path)
    {
        _path = path;
    }

    public Dictionary<string, ExerciseOverride> Load()
    {
        if (!File.Exists(_path))
        {
            return new Dictionary<string, ExerciseOverride>();
        }

        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, ExerciseOverride>>(File.ReadAllText(_path), Options)
                   ?? new Dictionary<string, ExerciseOverride>();
        }
        catch (JsonException)
        {
            // Arquivo inválido: preserva uma cópia e começa sem ajustes.
            File.Copy(_path, _path + ".corrompido", overwrite: true);
            return new Dictionary<string, ExerciseOverride>();
        }
    }

    public void Save(IReadOnlyDictionary<string, ExerciseOverride> overrides)
    {
        string? dir = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(overrides, Options));
        File.Move(tmp, _path, overwrite: true);
    }
}
