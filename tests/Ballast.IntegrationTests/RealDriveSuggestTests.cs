using Ballast.Core.Platform;
using Ballast.Core.Rules;
using Ballast.Core.Scanning;
using Ballast.Platform;

namespace Ballast.IntegrationTests;

/// <summary>
/// Opt-in real-drive read-only suggest test. Run only when BALLAST_TEST_REALPATH points
/// at an existing directory; strictly read-only (scan + in-memory rule evaluation only).
/// </summary>
public class RealDriveSuggestTests
{
    [RealPathFact]
    public void Suggest_RealPath_NeverSuggestsProtectedPaths()
    {
        var path = Environment.GetEnvironmentVariable("BALLAST_TEST_REALPATH")!;
        var result = Scanner.Scan(RealFileSystem.Instance, path, new ScannerOptions { WorkerCount = 4 });
        Assert.True(result.Completed);

        var rules = RuleSetLoader.LoadEmbedded();
        var protectedPaths = PlatformServices.Instance.GetProtectedPaths();
        var suggestions = RuleEngine.Evaluate(result.Root, rules, DateTimeOffset.UtcNow, protectedPaths);

        Assert.All(
            suggestions.SelectMany(s => s.Items).Select(i => i.FullPath),
            p => Assert.False(
                ProtectedPathCheck.IsProtected(p, protectedPaths),
                $"Protected path reached a suggestion: {p}"));
    }
}
