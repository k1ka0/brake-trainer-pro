using System.Text.Json;

namespace BrakeTrainer.Core.Exercises;

public static class ExerciseLoader
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    public static ExerciseDefinition Parse(string json)
    {
        ExerciseDefinition? ex;
        try
        {
            ex = JsonSerializer.Deserialize<ExerciseDefinition>(json, Options);
        }
        catch (JsonException ex2)
        {
            throw new InvalidDataException($"JSON inválido: {ex2.Message}", ex2);
        }

        if (ex is null)
        {
            throw new InvalidDataException("Arquivo de exercício vazio.");
        }

        ex.Validate();
        return ex;
    }

    /// <summary>Lê todos os *.json da pasta, em ordem de nome. Um arquivo inválido gera erro com o nome do arquivo.</summary>
    public static IReadOnlyList<ExerciseDefinition> LoadDirectory(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return [];
        }

        var list = new List<ExerciseDefinition>();
        foreach (string file in Directory.GetFiles(directory, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                list.Add(Parse(File.ReadAllText(file)));
            }
            catch (InvalidDataException ex)
            {
                throw new InvalidDataException($"{Path.GetFileName(file)}: {ex.Message}", ex);
            }
        }

        return list;
    }
}
