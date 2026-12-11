using System.Text.Json;

namespace Ballast.Core.Rules;

/// <summary>Thrown when embedded rule JSON does not match the supported schema. Fail-loud by design.</summary>
public sealed class RuleSetException : Exception
{
    public RuleSetException(string message) : base(message)
    {
    }
}

/// <summary>
/// Loads cleanup rules from JSON (decision 11: embedded resources, one file per
/// category, schema-versioned). Any schema mismatch throws <see cref="RuleSetException"/>
/// with the offending resource name — startup must fail loudly, not silently skip rules.
/// </summary>
public static class RuleSetLoader
{
    public const int SupportedSchemaVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Loads all embedded rule files, in deterministic resource-name order.</summary>
    public static IReadOnlyList<CleanupRule> LoadEmbedded()
    {
        var assembly = typeof(RuleSetLoader).Assembly;
        var names = assembly
            .GetManifestResourceNames()
            .Where(n => n.EndsWith(".json", StringComparison.Ordinal))
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

        var rules = new List<CleanupRule>();
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in names)
        {
            var stream = assembly.GetManifestResourceStream(name);
            if (stream is null)
            {
                throw new RuleSetException($"Rule resource '{name}' could not be opened.");
            }

            using (stream)
            using (var reader = new StreamReader(stream))
            {
                rules.AddRange(ParseFile(reader.ReadToEnd(), name, seenIds));
            }
        }

        return rules;
    }

    /// <summary>Parses one rule file. Exposed for tests and future custom-rule loading.</summary>
    public static IReadOnlyList<CleanupRule> Parse(string json, string sourceName) =>
        ParseFile(json, sourceName, new HashSet<string>(StringComparer.Ordinal));

    internal static IReadOnlyList<CleanupRule> ParseFile(
        string json, string sourceName, HashSet<string> seenIds)
    {
        RuleFileDto? file;
        try
        {
            file = JsonSerializer.Deserialize<RuleFileDto>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new RuleSetException($"{sourceName}: invalid rule JSON — {ex.Message}");
        }

        if (file is null)
        {
            throw new RuleSetException($"{sourceName}: rule file is empty.");
        }

        if (file.SchemaVersion != SupportedSchemaVersion)
        {
            throw new RuleSetException(
                $"{sourceName}: unsupported schemaVersion {file.SchemaVersion} (expected {SupportedSchemaVersion}).");
        }

        var rules = new List<CleanupRule>();
        foreach (var dto in file.Rules ?? [])
        {
            var rule = Validate(dto, sourceName);
            if (!seenIds.Add(rule.Id))
            {
                throw new RuleSetException($"{sourceName}: duplicate rule id '{rule.Id}'.");
            }

            rules.Add(rule);
        }

        return rules;
    }

    private static CleanupRule Validate(RuleDto dto, string sourceName)
    {
        var rule = $"{sourceName}: rule id '{dto.Id ?? "(missing)"}'";
        var id = RequireText(dto.Id, $"{rule}: 'id' is required.");
        var category = RequireText(dto.Category, $"{rule}: 'category' is required.");
        var description = RequireText(dto.Description, $"{rule}: 'description' is required.");
        var explanation = RequireText(dto.ExplanationTemplate, $"{rule}: 'explanationTemplate' is required.");

        var risk = dto.Risk?.Trim().ToLowerInvariant() switch
        {
            "safe" => SuggestionRisk.Safe,
            "review" => SuggestionRisk.Review,
            "risky" => SuggestionRisk.Risky,
            _ => throw new RuleSetException($"{rule}: unknown risk '{dto.Risk}' (expected safe|review|risky)."),
        };

        if (dto.Criteria is null)
        {
            throw new RuleSetException($"{rule}: 'criteria' is required.");
        }

        var criteria = dto.Criteria;
        var target = criteria.Target?.Trim().ToLowerInvariant() switch
        {
            "files" => RuleTarget.Files,
            "folders" => RuleTarget.Folders,
            _ => throw new RuleSetException($"{rule}: unknown criteria.target '{criteria.Target}' (expected files|folders)."),
        };

        var pathGlobs = RequireGlobs(criteria.PathGlobs, "pathGlobs", rule);
        var nameGlobs = RequireGlobs(criteria.NameGlobs, "nameGlobs", rule);
        var extensions = RequireGlobs(criteria.Extensions, "extensions", rule);
        var excludeExtensions = RequireGlobs(criteria.ExcludeExtensions, "excludeExtensions", rule);

        if (criteria.MinSizeBytes is { } min && min < 0)
        {
            throw new RuleSetException($"{rule}: minSizeBytes must be >= 0.");
        }

        if (criteria.MaxSizeBytes is { } max && max < 0)
        {
            throw new RuleSetException($"{rule}: maxSizeBytes must be >= 0.");
        }

        if (criteria.MinSizeBytes is { } minBytes && criteria.MaxSizeBytes is { } maxBytes && minBytes > maxBytes)
        {
            throw new RuleSetException($"{rule}: minSizeBytes must not exceed maxSizeBytes.");
        }

        if (criteria.MinAgeDays is { } age && age < 0)
        {
            throw new RuleSetException($"{rule}: minAgeDays must be >= 0.");
        }

        if (target == RuleTarget.Folders && pathGlobs.Count == 0 && nameGlobs.Count == 0)
        {
            throw new RuleSetException(
                $"{rule}: folder rules must match by pathGlobs or nameGlobs (otherwise every folder would match).");
        }

        if (pathGlobs.Count == 0 && nameGlobs.Count == 0 && extensions.Count == 0
            && excludeExtensions.Count == 0 && criteria.MinSizeBytes is null && criteria.MaxSizeBytes is null
            && criteria.MinAgeDays is null)
        {
            throw new RuleSetException($"{rule}: criteria must specify at least one criterion.");
        }

        return new CleanupRule(
            id,
            category,
            description,
            risk,
            explanation,
            new RuleCriteria(
                target,
                pathGlobs,
                nameGlobs,
                extensions,
                excludeExtensions,
                criteria.MinSizeBytes,
                criteria.MaxSizeBytes,
                criteria.MinAgeDays));
    }

    private static IReadOnlyList<string> RequireGlobs(IReadOnlyList<string>? values, string field, string rule)
    {
        if (values is null)
        {
            return [];
        }

        foreach (var value in values)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new RuleSetException($"{rule}: '{field}' contains an empty entry.");
            }
        }

        return values;
    }

    private static string RequireText(string? value, string error)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new RuleSetException(error);
        }

        return value.Trim();
    }

    private sealed record RuleFileDto(int SchemaVersion, IReadOnlyList<RuleDto>? Rules);

    private sealed record RuleDto(
        string? Id,
        string? Category,
        string? Description,
        string? Risk,
        string? ExplanationTemplate,
        CriteriaDto? Criteria);

    private sealed record CriteriaDto(
        string? Target,
        IReadOnlyList<string>? PathGlobs,
        IReadOnlyList<string>? NameGlobs,
        IReadOnlyList<string>? Extensions,
        IReadOnlyList<string>? ExcludeExtensions,
        long? MinSizeBytes,
        long? MaxSizeBytes,
        double? MinAgeDays);
}
