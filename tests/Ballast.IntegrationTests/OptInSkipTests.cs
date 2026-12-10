namespace Ballast.IntegrationTests;

/// <summary>
/// Fact attribute for opt-in real-drive integration tests.
/// Tests using this attribute are skipped silently unless the
/// BALLAST_TEST_REALPATH environment variable points at an existing
/// directory. Real-drive tests are strictly read-only (docs/architecture.md).
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class RealPathFactAttribute : FactAttribute
{
    public RealPathFactAttribute()
    {
        var path = Environment.GetEnvironmentVariable("BALLAST_TEST_REALPATH");
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            Skip = "BALLAST_TEST_REALPATH is not set (or does not point at an existing directory); " +
                   "real-drive integration tests are opt-in and skipped.";
        }
    }
}

/// <summary>
/// Placeholder proving the opt-in skip logic. Replaced by real read-only
/// integration tests starting with the scanner slice (02).
/// </summary>
public class OptInSkipTests
{
    [RealPathFact]
    public void RealPath_EnvironmentVariablePointsAtExistingDirectory()
    {
        var path = Environment.GetEnvironmentVariable("BALLAST_TEST_REALPATH");
        Assert.False(string.IsNullOrWhiteSpace(path));
        Assert.True(Directory.Exists(path));
    }
}
