using System.Collections.Generic;
using System.Linq;
using Jellyfin.Plugin.OuterFiles.Domain.Organize;
using Xunit;

namespace Jellyfin.Plugin.OuterFiles.Domain.Tests;

public sealed class InventoryScopeTests
{
    private const string Stem = "Guardians.of.the.Galaxy.WEB-DL.1080p";

    [Fact]
    public void TakesTheVideoWithItsSidecarsAndVersionsAndNothingElse()
    {
        string[] files =
        [
            $"/m/{Stem}.mkv",
            $"/m/{Stem}.nfo",
            $"/m/{Stem}-poster.jpg",
            $"/m/{Stem}-backdrop.jpg",
            $"/m/{Stem}.1080p.mp4",
            "/m/Guardians.of.the.Galaxy.Vol.2.WEB-DL.1080p.mkv",
            "/m/Guardians.of.the.Galaxy.Vol.2.WEB-DL.1080p-poster.jpg",
            "/m/Other (2020)/Other (2020) Bluray-1080p.mkv",
            "/m/poster.jpg",
            "/m/readme.txt",
        ];

        var scope = Inventory.Scope(Stem, files);

        Assert.Equal(5, scope.Count);
        Assert.Contains($"/m/{Stem}.mkv", scope);
        Assert.Contains($"/m/{Stem}.nfo", scope);
        Assert.Contains($"/m/{Stem}-poster.jpg", scope);
        Assert.Contains($"/m/{Stem}-backdrop.jpg", scope);
        Assert.Contains($"/m/{Stem}.1080p.mp4", scope);
        Assert.DoesNotContain("/m/Guardians.of.the.Galaxy.Vol.2.WEB-DL.1080p.mkv", scope);
        Assert.DoesNotContain("/m/poster.jpg", scope);
        Assert.DoesNotContain("/m/readme.txt", scope);
    }
}
