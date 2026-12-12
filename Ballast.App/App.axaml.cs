using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Ballast.App.ViewModels;
using Ballast.Core.Scanning;
using Ballast.Core.Settings;
using Ballast.Platform;

namespace Ballast.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var store = new SettingsStore(BallastPaths.SettingsPath);
            var settings = LoadSettings(store);
            ApplyThemeOverride(settings.Theme);
            Window? mainWindow = null;
            var shell = new ShellViewModel(
                PlatformServices.Instance,
                (path, progress, cancellationToken) => Scanner.Scan(
                    RealFileSystem.Instance,
                    path,
                    ScannerOptions.Default,
                    progress,
                    cancellationToken),
                AvaloniaUiDispatcher.Instance,
                browseFolder: async () =>
                {
                    if (mainWindow is null)
                    {
                        return null;
                    }

                    // Folder picker API on Windows: StorageProvider (per slice 04 note).
                    var folders = await mainWindow.StorageProvider.OpenFolderPickerAsync(
                        new FolderPickerOpenOptions { Title = "Choose a folder to scan", AllowMultiple = false });
                    return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
                },
                openLog: path =>
                {
                    // Reveal the action log in the OS file manager; a failure is non-fatal.
                    try
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                            "explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
                    }
                    catch
                    {
                        // No explorer (e.g. headless) — ignore.
                    }
                },
                protectedPaths: PlatformServices.Instance,
                actionLogPath: BallastPaths.ActionLogPath,
                quickTargets: PlatformServices.Instance.GetQuickTargets(),
                recentTargets: settings.RecentTargets,
                saveRecents: recents =>
                {
                    // Recent-target persistence (decision 47) must never block or crash a scan.
                    try
                    {
                        var current = store.Load();
                        foreach (var path in recents.AsEnumerable().Reverse())
                        {
                            current = current.WithRecentTarget(path);
                        }

                        store.Save(current);
                    }
                    catch
                    {
                        // ignore — settings persistence is best effort
                    }
                });

            mainWindow = new MainWindow(shell);
            desktop.MainWindow = mainWindow;
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static AppSettings LoadSettings(SettingsStore store)
    {
        var settings = store.Load();
        try
        {
            store.Save(settings); // skeleton: make sure the settings file exists on first run
        }
        catch
        {
            // Settings persistence must never block startup.
        }

        return settings;
    }

    private void ApplyThemeOverride(string theme)
    {
        RequestedThemeVariant = theme switch
        {
            AppSettings.LightTheme => ThemeVariant.Light,
            AppSettings.DarkTheme => ThemeVariant.Dark,
            _ => ThemeVariant.Default, // follows the system (decision 17)
        };
    }
}
