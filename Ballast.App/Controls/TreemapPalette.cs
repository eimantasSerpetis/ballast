using Avalonia.Media;
using Avalonia.Media.Immutable;
using Ballast.Core.Visualization;

namespace Ballast.App.Controls;

/// <summary>Single source of truth for treemap colors (tiles, legend, focus outline).</summary>
public static class TreemapPalette
{
    public static readonly IBrush FolderFill = Immutable(0x6B6F77);
    public static readonly IBrush FolderBorder = Immutable(0x2B2F36);
    public static readonly IBrush OtherFill = Immutable(0x878F99);
    public static readonly IBrush Focus = Immutable(0xFFD166);

    public static IBrush For(ExtensionCategory category) => category switch
    {
        ExtensionCategory.Documents => Immutable(0x4E79A7),
        ExtensionCategory.Media => Immutable(0xE15759),
        ExtensionCategory.Code => Immutable(0x59A14F),
        ExtensionCategory.Archives => Immutable(0xB07AA1),
        ExtensionCategory.Executables => Immutable(0xF28E2B),
        _ => Immutable(0x9AA5B1),
    };

    private static ImmutableSolidColorBrush Immutable(uint rgb) => new(0xFF000000u | rgb);
}
