using Ballast.Core.Settings;

namespace Ballast.Core.Tests;

public class SettingsStoreTests : IDisposable
{
    private readonly string _directory;

    public SettingsStoreTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "ballast-settings-tests-" + Guid.NewGuid().ToString("N"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private SettingsStore CreateStore() => new(Path.Combine(_directory, "settings.json"));

    [Fact]
    public void Load_MissingFile_ReturnsDefault()
    {
        var settings = CreateStore().Load();
        Assert.Equal(AppSettings.Default, settings);
        Assert.Equal(AppSettings.SystemTheme, settings.Theme);
    }

    [Fact]
    public void SaveThenLoad_RoundTrips()
    {
        var store = CreateStore();
        store.Save(new AppSettings(AppSettings.DarkTheme));

        var loaded = store.Load();
        Assert.Equal(AppSettings.DarkTheme, loaded.Theme);
    }

    [Fact]
    public void Save_CreatesMissingDirectory()
    {
        var store = CreateStore();
        Assert.False(Directory.Exists(_directory));

        store.Save(AppSettings.Default);

        Assert.True(File.Exists(store.FilePath));
    }

    [Fact]
    public void Load_CorruptFile_ReturnsDefault()
    {
        var store = CreateStore();
        Directory.CreateDirectory(_directory);
        File.WriteAllText(store.FilePath, "{ not valid json");

        Assert.Equal(AppSettings.Default, store.Load());
    }

    [Fact]
    public void SaveThenLoad_RoundTrips_RecentTargets()
    {
        var store = CreateStore();
        var settings = AppSettings.Default
            .WithRecentTarget(@"C:\a")
            .WithRecentTarget(@"C:\b");

        store.Save(settings);

        var loaded = store.Load();
        Assert.Equal([@"C:\b", @"C:\a"], loaded.RecentTargets);
    }
}

/// <summary>Recent targets (decision 47): dedupe on add, newest first, max 5.</summary>
public class AppSettingsRecentTargetsTests
{
    [Fact]
    public void Add_PutsNewestFirst()
    {
        var settings = AppSettings.Default
            .WithRecentTarget(@"C:\a")
            .WithRecentTarget(@"C:\b");

        Assert.Equal([@"C:\b", @"C:\a"], settings.RecentTargets);
    }

    [Fact]
    public void Add_ExistingPath_MovesToFront_NoDuplicate()
    {
        var settings = AppSettings.Default
            .WithRecentTarget(@"C:\a")
            .WithRecentTarget(@"C:\b")
            .WithRecentTarget(@"C:\a");

        Assert.Equal([@"C:\a", @"C:\b"], settings.RecentTargets);
    }

    [Fact]
    public void Add_IsCaseInsensitive_OnPaths()
    {
        var settings = AppSettings.Default
            .WithRecentTarget(@"C:\Users")
            .WithRecentTarget(@"c:\USERS");

        Assert.Equal([@"c:\USERS"], settings.RecentTargets);
    }

    [Fact]
    public void Add_NeverExceedsFive_OldestDropsOff()
    {
        var settings = AppSettings.Default;
        for (var i = 1; i <= 7; i++)
        {
            settings = settings.WithRecentTarget(@"C:\d" + i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        Assert.Equal(
            [@"C:\d7", @"C:\d6", @"C:\d5", @"C:\d4", @"C:\d3"],
            settings.RecentTargets);
    }

    [Fact]
    public void Add_BlankPath_IsIgnored()
    {
        var settings = AppSettings.Default.WithRecentTarget("   ");

        Assert.Equal(AppSettings.Default, settings);
    }
}
