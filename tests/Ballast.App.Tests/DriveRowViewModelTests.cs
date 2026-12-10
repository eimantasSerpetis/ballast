using Ballast.App.ViewModels;
using Ballast.Core.Platform;

namespace Ballast.App.Tests;

public class DriveRowViewModelTests
{
    [Fact]
    public void UsageText_FormatsUsedAndTotalInHumanUnits()
    {
        var row = new DriveRowViewModel("C:\\", "System", 512L * 1024 * 1024 * 1024, 1024L * 1024 * 1024 * 1024);
        Assert.Equal("512.0 GB / 1.0 TB", row.UsageText);
    }

    [Fact]
    public void UsedFraction_IsRatioOfUsedToTotal()
    {
        var row = new DriveRowViewModel("C:\\", "", 250, 1000);
        Assert.Equal(0.25, row.UsedFraction, precision: 6);
    }

    [Fact]
    public void UsedFraction_IsZeroWhenTotalIsUnknown()
    {
        var row = new DriveRowViewModel("C:\\", "", 100, 0);
        Assert.Equal(0, row.UsedFraction);
    }

    [Theory]
    [InlineData("C:\\", "System", "C:\\ System")]
    [InlineData("D:\\", "", "D:\\")]
    public void Title_ShowsLetterAndLabel(string rootPath, string label, string expected)
    {
        var row = new DriveRowViewModel(rootPath, label, 1, 10);
        Assert.Equal(expected, row.Title);
    }

    [Fact]
    public void From_MapsDriveModel()
    {
        var row = DriveRowViewModel.From(new DriveModel("E:\\", "Backup", 1000, 250));
        Assert.Equal("E:\\", row.RootPath);
        Assert.Equal("Backup", row.VolumeLabel);
        Assert.Equal(750, row.UsedBytes);
        Assert.Equal(1000, row.TotalBytes);
    }
}
