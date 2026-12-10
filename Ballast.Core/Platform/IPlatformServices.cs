namespace Ballast.Core.Platform;

/// <summary>
/// One scannable volume: a local fixed or removable drive with ready medium.
/// Network drives are out of MVP (decision 5).
/// </summary>
/// <param name="RootPath">Root path with trailing separator, e.g. "C:\".</param>
/// <param name="VolumeLabel">Volume label, empty when none is set.</param>
/// <param name="TotalBytes">Formatted capacity of the volume.</param>
/// <param name="FreeBytes">Free bytes on the volume.</param>
public sealed record DriveModel(
    string RootPath,
    string VolumeLabel,
    long TotalBytes,
    long FreeBytes)
{
    /// <summary>Bytes in use by data (clamped at zero; quota/reserved quirks can make free > total).</summary>
    public long UsedBytes => Math.Max(0, TotalBytes - FreeBytes);
}

/// <summary>
/// OS-facing services that are not filesystem enumeration (that is <see cref="Ballast.Core.FileSystem.IFileSystem"/>).
/// Implemented in Ballast.Platform; fakes live in test projects.
/// </summary>
public interface IPlatformServices
{
    /// <summary>Lists the drives the user can pick as a scan target. Never throws.</summary>
    IReadOnlyList<DriveModel> GetDrives();
}
