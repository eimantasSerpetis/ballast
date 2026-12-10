using System.Globalization;

namespace Ballast.Core.Filters;

/// <summary>
/// Parses filter expressions of the form "size&gt;=100MB", "ext=mp4", "age&gt;=30d"
/// and combines several into one AND-ed <see cref="NodeFilter"/>. Culture-invariant;
/// shared by the CLI and the App so both sides accept the same syntax.
/// </summary>
public static class FilterParser
{
    /// <summary>Parses one expression; throws <see cref="FormatException"/> with a user-readable message on bad input.</summary>
    public static NodeFilter Parse(string expression)
    {
        var trimmed = expression.Trim();
        var equalsIndex = trimmed.IndexOf('=');
        var greaterIndex = trimmed.IndexOf('>');

        string key;
        string op;
        string value;
        if (greaterIndex > 0 && (equalsIndex < 0 || equalsIndex > greaterIndex))
        {
            // ">=" form ("size>=100MB" has '=' just before '>'; bare ">" is also accepted).
            key = trimmed[..greaterIndex].Trim();
            op = ">=";
            value = trimmed[(greaterIndex + 1)..].TrimStart('=').Trim();
        }
        else if (equalsIndex > 0)
        {
            key = trimmed[..equalsIndex].Trim();
            op = "=";
            value = trimmed[(equalsIndex + 1)..].Trim();
        }
        else
        {
            throw new FormatException($"Filter '{expression}' must be 'key=value' or 'key>=value'.");
        }

        key = key.ToLowerInvariant();
        if (value.Length == 0)
        {
            throw new FormatException($"Filter '{expression}': missing value.");
        }

        return (key, op) switch
        {
            ("size", ">=") => new NodeFilter(MinSize: ParseBytes(value, expression)),
            ("ext", "=") or ("extension", "=") => new NodeFilter(Extension: value.TrimStart('.').ToLowerInvariant()),
            ("age", ">=") => new NodeFilter(MinAge: ParseAge(value, expression)),
            ("size", _) => throw new FormatException($"Filter '{expression}': size requires '>='."),
            ("ext" or "extension", _) => throw new FormatException($"Filter '{expression}': ext requires '='."),
            ("age", _) => throw new FormatException($"Filter '{expression}': age requires '>=', not '='."),
            _ => throw new FormatException($"Filter '{expression}': unknown key '{key}' (use size, ext or age)."),
        };
    }

    /// <summary>Parses several expressions and ANDs them.</summary>
    public static NodeFilter Parse(IEnumerable<string> expressions)
    {
        NodeFilter filter = NodeFilter.None;
        foreach (var expression in expressions)
        {
            var single = Parse(expression);
            filter = new NodeFilter(
                Extension: single.Extension ?? filter.Extension,
                MinSize: single.MinSize ?? filter.MinSize,
                MinAge: single.MinAge ?? filter.MinAge);
        }

        return filter;
    }

    private static long ParseBytes(string value, string expression)
    {
        var units = new[] { "kb", "mb", "gb", "tb", "k", "m", "g", "t", "b" };
        var lower = value.ToLowerInvariant();
        string numberPart = value;
        double multiplier = 1;
        foreach (var unit in units)
        {
            if (lower.EndsWith(unit, StringComparison.Ordinal))
            {
                numberPart = value[..^unit.Length].TrimEnd();
                multiplier = unit[0] switch
                {
                    't' => 1024d * 1024 * 1024 * 1024,
                    'g' => 1024d * 1024 * 1024,
                    'm' => 1024d * 1024,
                    'k' => 1024d,
                    _ => 1,
                };
                break;
            }
        }

        if (!double.TryParse(numberPart, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            || number < 0)
        {
            throw new FormatException($"Filter '{expression}': '{value}' is not a size (use e.g. 100MB).");
        }

        return (long)Math.Round(number * multiplier);
    }

    private static TimeSpan ParseAge(string value, string expression)
    {
        var unit = value[^1];
        var numberPart = value[..^1].TrimEnd();
        if (!double.TryParse(numberPart, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            || number < 0)
        {
            throw new FormatException($"Filter '{expression}': '{value}' is not an age (use e.g. 30d, 12h, 2w).");
        }

        return unit switch
        {
            'd' => TimeSpan.FromDays(number),
            'h' => TimeSpan.FromHours(number),
            'm' => TimeSpan.FromMinutes(number),
            's' => TimeSpan.FromSeconds(number),
            'w' => TimeSpan.FromDays(number * 7),
            _ => throw new FormatException($"Filter '{expression}': age unit must be d, h, m, s or w."),
        };
    }
}
