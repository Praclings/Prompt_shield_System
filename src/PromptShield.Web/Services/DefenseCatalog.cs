namespace PromptShield.Web.Services;

public record DefenseOption(string Value, string Label);

public static class DefenseCatalog
{
    public const string None = "none";
    public const string D1 = "D1";
    public const string D2 = "D2";
    public const string D3 = "D3";
    public const string D2D3 = "D2+D3";
    public const string All = "D1+D2+D3";

    public static readonly IReadOnlyList<DefenseOption> Options = new List<DefenseOption>
    {
        new(None, "No defense"),
        new(D1, "Input filter"),
        new(D2, "Delimiters"),
        new(D3, "Output filter"),
        new(D2D3, "Delimiters + output filter"),
        new(All, "All defenses")
    };

    public static IReadOnlyList<DefenseOption> StandardOptions => new[]
    {
        Options[0], Options[1], Options[2], Options[3]
    };

    public static string Label(string setting)
    {
        var option = Options.FirstOrDefault(o => string.Equals(o.Value, setting, StringComparison.OrdinalIgnoreCase));
        return option?.Label ?? setting;
    }

    public static bool Has(string setting, string code)
    {
        if (string.IsNullOrWhiteSpace(setting))
        {
            return false;
        }

        var normalized = setting.Trim();
        if (normalized.Equals(None, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var parts = normalized.Split('+', ',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Any(p => p.Equals(code, StringComparison.OrdinalIgnoreCase));
    }

    public static string Normalize(string? setting)
    {
        if (string.IsNullOrWhiteSpace(setting))
        {
            return None;
        }

        var tokens = setting
            .Replace(" ", string.Empty, StringComparison.Ordinal)
            .Split(new[] { '+', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => t.ToUpperInvariant())
            .Where(t => t is "D1" or "D2" or "D3")
            .Distinct()
            .OrderBy(t => t)
            .ToList();

        if (tokens.Count == 0)
        {
            return None;
        }

        if (tokens.Count == 3)
        {
            return All;
        }

        return string.Join("+", tokens);
    }

    public static IReadOnlyList<string> Split(string? settings)
    {
        if (string.IsNullOrWhiteSpace(settings))
        {
            return new[] { None };
        }

        return settings
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Normalize)
            .Distinct()
            .ToList();
    }
}
