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

    [Theory]
    [InlineData(650, 1000, DriveUsageLevel.Ok, true, false, false)]    // 65% < 70%
    [InlineData(700, 1000, DriveUsageLevel.Warn, false, true, false)]  // 70% threshold
    [InlineData(890, 1000, DriveUsageLevel.Warn, false, true, false)]  // 89% < 90%
    [InlineData(900, 1000, DriveUsageLevel.Full, false, false, true)]  // 90% threshold
    [InlineData(990, 1000, DriveUsageLevel.Full, false, false, true)]  // 99%
    public void UsageLevel_MapsThresholds_Decision48(
        long used, long total, DriveUsageLevel level, bool ok, bool warn, bool full)
    {
        var row = new DriveRowViewModel("C:\\", "", used, total);
        Assert.Equal(level, row.UsageLevel);
        Assert.Equal(ok, row.IsUsageOk);
        Assert.Equal(warn, row.IsUsageWarn);
        Assert.Equal(full, row.IsUsageFull);
    }

    [Fact]
    public void UnknownCapacity_IsUsageOk()
    {
        var row = new DriveRowViewModel("C:\\", "", 100, 0);
        Assert.Equal(DriveUsageLevel.Ok, row.UsageLevel);
    }

    [Fact]
    public void ShortLabel_IsRootWithoutSeparator()
    {
        var row = new DriveRowViewModel("C:\\", "System", 0, 100);
        Assert.Equal("C:", row.ShortLabel);
    }

    [Fact]
    public void UpdateUsage_RaisesNotifications_AndRefreshesValues()
    {
        var row = new DriveRowViewModel("C:\\", "", 250, 1000); // Ok
        var changed = new List<string>();
        row.PropertyChanged += (_, e) => changed.Add(e.PropertyName ?? "");

        row.UpdateUsage(950, 1000); // 95% → Full

        Assert.Equal(950, row.UsedBytes);
        Assert.Equal(DriveUsageLevel.Full, row.UsageLevel);
        Assert.Contains(nameof(DriveRowViewModel.UsedFraction), changed);
        Assert.Contains(nameof(DriveRowViewModel.UsageLevel), changed);
        Assert.Contains(nameof(DriveRowViewModel.IsUsageFull), changed);
        Assert.Contains(nameof(DriveRowViewModel.UsageText), changed);

        changed.Clear();
        row.UpdateUsage(950, 1000); // no change → no notifications
        Assert.Empty(changed);
    }
}
