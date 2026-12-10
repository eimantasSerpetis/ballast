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
}
