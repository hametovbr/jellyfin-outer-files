using System.Collections.Generic;
using Jellyfin.Plugin.OuterFiles.Domain.Organize;
using Jellyfin.Plugin.OuterFiles.Host;
using Jellyfin.Plugin.OuterFiles.IO;

namespace Jellyfin.Plugin.OuterFiles.Services;

/// <summary>
/// The files a release owns: everything below a release folder, or only its own files when the video lies loose
/// in a library folder (a library folder holds many movies, so its snapshot is not the release).
/// </summary>
internal static class ReleaseFiles
{
    /// <summary>
    /// Reads the files of a release.
    /// </summary>
    /// <param name="release">Release.</param>
    /// <param name="reader">File system reader.</param>
    /// <returns>Files of the release, sorted.</returns>
    public static IReadOnlyList<string> Of(ReleaseRef release, FileSystemReader reader)
    {
        var all = reader.Snapshot(release.Root);
        return release.LooseStem is null ? all : Inventory.Scope(release.LooseStem, all);
    }
}
