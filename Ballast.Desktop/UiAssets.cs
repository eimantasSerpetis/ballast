using Microsoft.Extensions.FileProviders;

namespace Ballast.Desktop;

/// <summary>
/// UI asset resolution (slice 27): the React bundle (web/dist) is embedded into the exe
/// at build time and served from memory — never from disk paths next to the binary.
/// When the bundle was absent at build time (Node-free `dotnet build`), Resolve() returns
/// null and the host falls back to the API-without-UI behavior of Ballast.WebApi.
/// </summary>
public static class UiAssets
{
    public const string MissingMessage =
        "web UI bundle not embedded — run 'npm run build' in web/ and rebuild Ballast.Desktop";

    public static IFileProvider? Resolve()
    {
        var assembly = typeof(UiAssets).Assembly;
        return assembly.GetManifestResourceNames().Length == 0
            ? null
            : new EmbeddedFileProvider(assembly, "Ballast.Desktop.wwwroot");
    }
}
