namespace Jellyfin.Plugin.OuterFiles.Domain.Cleanup;

/// <summary>
/// Decides whether a top-level folder is only a Jellyfin/plugin metadata leftover: it holds no video,
/// audio or subtitle file and every file inside is a known metadata artifact. An unknown file or an empty
/// folder keeps it eligible only when nothing media-like is inside; any media file makes it a real release.
/// </summary>
public static class StaleFolderRule
{
    /// <summary>
    /// Gets extensions that only metadata files use (Jellyfin nfo/artwork and the plugin's
    /// <c>.outer-files.json</c> choice). Anything else is treated as user content.
    /// </summary>
    public static IReadOnlySet<string> MetadataExtensions { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".nfo", ".jpg", ".jpeg", ".png", ".webp", ".tbn", ".gif", ".svg", ".bmp", ".json",
    };

    /// <summary>
    /// Tells whether a folder with these files is stale: empty, or every file is a known metadata file.
    /// </summary>
    /// <param name="files">Files inside the folder (absolute or relative paths).</param>
    /// <returns>True when the folder can be quarantined without losing media or user files.</returns>
    public static bool IsStale(IReadOnlyCollection<string> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        return files.Count == 0 || files.All(f => MetadataExtensions.Contains(Path.GetExtension(f)));
    }
}
