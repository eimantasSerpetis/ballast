using Ballast.Core.Rules;

namespace Ballast.Core.Tests;

public class RuleSetLoaderTests
{
    [Fact]
    public void LoadEmbedded_ReturnsTheMvpRuleSet_WithUniqueIds()
    {
        var rules = RuleSetLoader.LoadEmbedded();
        Assert.Equal(8, rules.Count);
        Assert.Equal(
            new[]
            {
                "browser-caches", "build-artifacts", "crash-dumps", "old-downloads",
                "old-installers", "old-logs", "package-manager-caches", "temp-folders",
            },
            rules.Select(r => r.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray());
        Assert.Equal(8, rules.Select(r => r.Id).Distinct().Count());

        var riskById = rules.ToDictionary(r => r.Id, r => r.Risk);
        Assert.Equal(SuggestionRisk.Safe, riskById["temp-folders"]);
        Assert.Equal(SuggestionRisk.Safe, riskById["browser-caches"]);
        Assert.Equal(SuggestionRisk.Safe, riskById["package-manager-caches"]);
        Assert.Equal(SuggestionRisk.Safe, riskById["build-artifacts"]);
        Assert.Equal(SuggestionRisk.Safe, riskById["crash-dumps"]);
        Assert.Equal(SuggestionRisk.Review, riskById["old-logs"]);
        Assert.Equal(SuggestionRisk.Review, riskById["old-installers"]);
        Assert.Equal(SuggestionRisk.Review, riskById["old-downloads"]);

        Assert.All(rules, r => Assert.False(string.IsNullOrWhiteSpace(r.ExplanationTemplate)));
        Assert.All(rules, r => Assert.False(string.IsNullOrWhiteSpace(r.Category)));
    }

    [Fact]
    public void Parse_ValidMinimalRule_Parses()
    {
        const string json = """
            {
              "schemaVersion": 1,
              "rules": [
                {
                  "id": "test-rule",
                  "category": "Test",
                  "description": "A test rule",
                  "risk": "safe",
                  "explanationTemplate": "Because {count} items ({size}).",
                  "criteria": { "target": "files", "nameGlobs": ["*.tmp"] }
                }
              ]
            }
            """;
        var rules = RuleSetLoader.Parse(json, "test.json");
        var rule = Assert.Single(rules);
        Assert.Equal("test-rule", rule.Id);
        Assert.Equal(SuggestionRisk.Safe, rule.Risk);
        Assert.Equal(RuleTarget.Files, rule.Criteria.Target);
        Assert.Equal(["*.tmp"], rule.Criteria.NameGlobs);
        Assert.Null(rule.Criteria.MinAgeDays);
    }

    [Fact]
    public void Parse_MalformedJson_FailsWithSourceName()
    {
        var ex = Assert.Throws<RuleSetException>(
            () => RuleSetLoader.Parse("{ not json", "rules/broken.json"));
        Assert.Contains("rules/broken.json", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_MissingSchemaVersion_Fails()
    {
        Assert.Throws<RuleSetException>(() => RuleSetLoader.Parse("""{"rules": []}""", "s.json"));
    }

    [Fact]
    public void Parse_UnsupportedSchemaVersion_Fails()
    {
        Assert.Throws<RuleSetException>(
            () => RuleSetLoader.Parse("""{"schemaVersion": 2, "rules": []}""", "s.json"));
    }

    [Fact]
    public void Parse_UnknownRisk_Fails()
    {
        Assert.Throws<RuleSetException>(() => RuleSetLoader.Parse("""
            {
              "schemaVersion": 1,
              "rules": [ { "id": "x", "category": "c", "description": "d", "risk": "maybe",
                           "explanationTemplate": "e", "criteria": { "target": "files", "nameGlobs": ["*.a"] } } ]
            }
            """, "s.json"));
    }

    [Fact]
    public void Parse_MissingRequiredField_Fails()
    {
        Assert.Throws<RuleSetException>(() => RuleSetLoader.Parse("""
            {
              "schemaVersion": 1,
              "rules": [ { "category": "c", "description": "d", "risk": "safe",
                           "explanationTemplate": "e", "criteria": { "target": "files", "nameGlobs": ["*.a"] } } ]
            }
            """, "s.json"));
    }

    [Fact]
    public void Parse_UnknownTarget_Fails()
    {
        Assert.Throws<RuleSetException>(() => RuleSetLoader.Parse("""
            {
              "schemaVersion": 1,
              "rules": [ { "id": "x", "category": "c", "description": "d", "risk": "safe",
                           "explanationTemplate": "e", "criteria": { "target": "everything" } } ]
            }
            """, "s.json"));
    }

    [Fact]
    public void Parse_FolderRuleWithoutGlobs_Fails()
    {
        Assert.Throws<RuleSetException>(() => RuleSetLoader.Parse("""
            {
              "schemaVersion": 1,
              "rules": [ { "id": "x", "category": "c", "description": "d", "risk": "safe",
                           "explanationTemplate": "e", "criteria": { "target": "folders", "minAgeDays": 5 } } ]
            }
            """, "s.json"));
    }

    [Fact]
    public void Parse_RuleWithoutAnyCriterion_Fails()
    {
        Assert.Throws<RuleSetException>(() => RuleSetLoader.Parse("""
            {
              "schemaVersion": 1,
              "rules": [ { "id": "x", "category": "c", "description": "d", "risk": "safe",
                           "explanationTemplate": "e", "criteria": { "target": "files" } } ]
            }
            """, "s.json"));
    }

    [Fact]
    public void Parse_MinSizeAboveMaxSize_Fails()
    {
        Assert.Throws<RuleSetException>(() => RuleSetLoader.Parse("""
            {
              "schemaVersion": 1,
              "rules": [ { "id": "x", "category": "c", "description": "d", "risk": "safe",
                           "explanationTemplate": "e",
                           "criteria": { "target": "files", "nameGlobs": ["*.a"], "minSizeBytes": 200, "maxSizeBytes": 100 } } ]
            }
            """, "s.json"));
    }

    [Fact]
    public void Parse_DuplicateIdAcrossFiles_Fails()
    {
        const string json = """
            {
              "schemaVersion": 1,
              "rules": [ { "id": "same", "category": "c", "description": "d", "risk": "safe",
                           "explanationTemplate": "e", "criteria": { "target": "files", "nameGlobs": ["*.a"] } } ]
            }
            """;
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        RuleSetLoader.ParseFile(json, "one.json", seenIds);
        Assert.Throws<RuleSetException>(() => RuleSetLoader.ParseFile(json, "two.json", seenIds));
    }
}
