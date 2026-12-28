using Jellyfin.Plugin.OuterFiles.Domain.Cleanup;

namespace Jellyfin.Plugin.OuterFiles.Domain.Tests;

public sealed class StaleFolderRuleTests
{
    [Fact]
    public void EmptyFolderIsStale()
    {
        Assert.True(StaleFolderRule.IsStale([]));
    }

    [Fact]
    public void MetadataOnlyFolderIsStale()
    {
        Assert.True(StaleFolderRule.IsStale([
            "/lib/Ghost/tvshow.nfo",
            "/lib/Ghost/poster.jpg",
            "/lib/Ghost/Season 01/season.nfo",
            "/lib/Ghost/.outer-files.json",
        ]));
    }

    [Theory]
    [InlineData("episode.mkv")]
    [InlineData("episode.mp4")]
    [InlineData("track.mka")]
    [InlineData("subtitle.srt")]
    [InlineData("subtitle.ass")]
    [InlineData("readme.txt")]
    [InlineData("archive.zip")]
    public void AnyMediaOrUnknownFileMakesTheFolderNotStale(string file)
    {
        Assert.False(StaleFolderRule.IsStale(["/lib/Show/tvshow.nfo", "/lib/Show/" + file]));
    }
}
