using Ballast.App.ViewModels;
using Ballast.Core.Platform;
using Ballast.Core.Scanning;

namespace Ballast.App.Tests;

internal sealed class FakePlatformServices(params DriveModel[] drives) : IPlatformServices
{
    public IReadOnlyList<DriveModel> GetDrives() => drives;
}

internal sealed class ImmediateDispatcher : IUiDispatcher
{
    public void Post(Action action) => action();
}

internal static class ScanResultFactory
{
    public static ScanResult Create(string rootPath, long files, long directories, long errors, bool cancelled = false) => new()
    {
        Root = new SizeNode
        {
            Name = rootPath,
            FullPath = rootPath,
            IsDirectory = true,
        },
        Errors = [],
        Statistics = new ScanStatistics(files, directories, 0, errors),
        Cancelled = cancelled,
    };
}
