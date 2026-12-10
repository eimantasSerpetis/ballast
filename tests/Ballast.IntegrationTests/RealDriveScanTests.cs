using Ballast.Core.Scanning;
using Ballast.Platform;

namespace Ballast.IntegrationTests;

/// <summary>
/// Opt-in real-drive read-only scan tests. Run only when BALLAST_TEST_REALPATH points
/// at an existing directory; strictly read-only (scan only, never modify).
/// </summary>
public class RealDriveScanTests
{
    [RealPathFact]
    public void Scan_RealPath_ReadOnly_CompletesWithoutErrors()
    {
        var path = Environment.GetEnvironmentVariable("BALLAST_TEST_REALPATH")!;

        var result = Scanner.Scan(
            RealFileSystem.Instance, path, new ScannerOptions { WorkerCount = 4 });

        Assert.True(result.Completed);
        Assert.True(result.Root.TotalSize >= 0);
    }
}
