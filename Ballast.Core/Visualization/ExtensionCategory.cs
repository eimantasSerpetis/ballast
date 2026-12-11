namespace Ballast.Core.Visualization;

/// <summary>Coarse file-type buckets used for treemap tile colors and the legend.</summary>
public enum ExtensionCategory
{
    Documents,
    Media,
    Code,
    Archives,
    Executables,
    Other,
}

public static class ExtensionCategoryClassifier
{
    /// <summary>All categories in legend order.</summary>
    public static readonly IReadOnlyList<ExtensionCategory> All =
    [
        ExtensionCategory.Documents,
        ExtensionCategory.Media,
        ExtensionCategory.Code,
        ExtensionCategory.Archives,
        ExtensionCategory.Executables,
        ExtensionCategory.Other,
    ];

    private static readonly Dictionary<string, ExtensionCategory> Map = BuildMap();

    /// <summary>Classifies a file by extension (case-insensitive); unknown or missing → Other.</summary>
    public static ExtensionCategory Classify(string fileName)
    {
        var name = fileName.AsSpan();
        var dot = name.LastIndexOf('.');
        if (dot < 0 || dot == name.Length - 1)
        {
            return ExtensionCategory.Other;
        }

        var ext = name[(dot + 1)..];
        return Map.TryGetValue(ext.ToString(), out var category)
            ? category
            : ExtensionCategory.Other;
    }

    public static string DisplayName(ExtensionCategory category) => category switch
    {
        ExtensionCategory.Documents => "Docs",
        ExtensionCategory.Media => "Media",
        ExtensionCategory.Code => "Code",
        ExtensionCategory.Archives => "Archives",
        ExtensionCategory.Executables => "Executables",
        _ => "Other",
    };

    private static Dictionary<string, ExtensionCategory> BuildMap()
    {
        static void Add(Dictionary<string, ExtensionCategory> map, ExtensionCategory category, params string[] extensions)
        {
            foreach (var ext in extensions)
            {
                map[ext] = category;
            }
        }

        var map = new Dictionary<string, ExtensionCategory>(StringComparer.OrdinalIgnoreCase);
        Add(map, ExtensionCategory.Documents,
            "pdf", "doc", "docx", "txt", "rtf", "odt", "xls", "xlsx", "ppt", "pptx",
            "csv", "tsv", "epub", "mobi", "xps", "one", "pages");
        Add(map, ExtensionCategory.Media,
            "jpg", "jpeg", "png", "gif", "bmp", "tif", "tiff", "webp", "svg", "heic", "raw", "ico",
            "mp3", "wav", "flac", "aac", "ogg", "m4a", "wma", "opus",
            "mp4", "mkv", "avi", "mov", "wmv", "flv", "webm", "m4v", "mpg", "mpeg", "ts");
        Add(map, ExtensionCategory.Code,
            "cs", "js", "ts", "tsx", "jsx", "py", "java", "c", "h", "cpp", "hpp", "cc", "cshtml", "razor",
            "go", "rs", "rb", "php", "swift", "kt", "scala", "sql", "html", "htm", "css", "scss",
            "json", "xml", "yaml", "yml", "toml", "ini", "config", "sh", "ps1", "psm1", "bat", "cmd",
            "fs", "fsx", "vb", "lua", "pl", "r", "gradle", "props", "targets", "sln", "csproj");
        Add(map, ExtensionCategory.Archives,
            "zip", "rar", "7z", "tar", "gz", "bz2", "xz", "zst", "lz4", "iso", "cab", "jar", "war",
            "tgz", "tbz2", "dmg", "pkg");
        Add(map, ExtensionCategory.Executables,
            "exe", "dll", "msi", "msp", "msix", "appx", "sys", "com", "scr", "ocx", "cpl", "efi", "so", "dylib", "bin");
        return map;
    }
}
