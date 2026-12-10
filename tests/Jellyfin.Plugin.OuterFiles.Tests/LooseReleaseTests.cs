using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Emby.Naming.Common;
using Jellyfin.Plugin.OuterFiles.Configuration;
using Jellyfin.Plugin.OuterFiles.Domain.Organize;
using Jellyfin.Plugin.OuterFiles.Host;
using Jellyfin.Plugin.OuterFiles.IO;
using Jellyfin.Plugin.OuterFiles.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Jellyfin.Plugin.OuterFiles.Tests;

/// <summary>A movie whose file lies directly in the library folder, next to the folders of other movies.</summary>
public sealed class LooseReleaseTests
{
    private const string Stem = "Guardians.of.the.Galaxy.WEB-DL.1080p";

    [Fact]
    public async Task ALooseMovieIsListedOrganizedAndItsNeighboursAreLeftAlone()
    {
        using var tree = new TempTree();
        var library = tree.P("movies");
        var video = tree.File($"movies/{Stem}.mkv");
        tree.File($"movies/{Stem}.nfo", "<movie><title>Guardians of the Galaxy</title></movie>");
        tree.File($"movies/{Stem}-poster.jpg");
        tree.File($"movies/{Stem}-backdrop.jpg");
        var other = tree.File("movies/Other (2020)/Other (2020) Bluray-1080p.mkv");
        var readme = tree.File("movies/readme.txt", "keep me");
        var release = new ReleaseRef(
            library,
            library,
            true,
            "Стражи Галактики",
            2014,
            new Dictionary<string, string> { ["Tmdb"] = "118340" },
            [new ReleaseVideo(Guid.NewGuid(), video, null, null, 1080)],
            Stem);
        var service = Service(tree, release);
        var config = new PluginConfiguration();

        var candidate = Assert.Single(service.Candidates(config));
        Assert.Equal(library, candidate.Root);
        Assert.Equal(Stem, candidate.Name);
        Assert.Equal(Stem, candidate.Stem);
        Assert.Contains("the video lies in the library folder, not in its own folder", candidate.Problems);
        Assert.DoesNotContain("folder name differs from the template", candidate.Problems);

        // A library folder is not a release folder: without the stem there is nothing to analyze.
        Assert.Null(service.Analyze(library));

        var analysis = service.Analyze(library, Stem)!;
        Assert.Equal(Stem, analysis.Stem);
        Assert.Equal("movie file", Assert.Single(analysis.Rows).Reason);
        Assert.DoesNotContain("readme.txt", analysis.Leftovers);
        Assert.DoesNotContain("poster.jpg", analysis.Leftovers);

        var rows = analysis.Rows.Select(r => new PlanRow(r.Relative, r.Action, r.Season, r.Episode, r.EpisodeEnd, r.Part)).ToList();
        var plan = (await service.PlanAsync(
            new PlanRequest(analysis.SessionId, true, "Стражи Галактики", 2014, new Dictionary<string, string>(), rows),
            config,
            CancellationToken.None))!;

        Assert.Empty(plan.Conflicts);
        Assert.Equal("Стражи Галактики (2014)", Path.GetFileName(plan.TargetRoot));
        var from = plan.Moves.Select(m => m.From).ToList();
        Assert.Contains(Stem + ".mkv", from);
        Assert.Contains(Stem + "-poster.jpg", from);
        Assert.Contains(Stem + "-backdrop.jpg", from);
        Assert.DoesNotContain("Other (2020)/Other (2020) Bluray-1080p.mkv", from);
        Assert.DoesNotContain("readme.txt", from);
        Assert.DoesNotContain("poster.jpg", from);

        var applied = await service.ApplyAsync(analysis.SessionId, plan.Hash, CancellationToken.None);
        Assert.True(applied.Succeeded, applied.Error);
        Assert.False(File.Exists(video));
        var target = tree.P("movies/Стражи Галактики (2014)");
        Assert.Single(Directory.GetFiles(target, "*.mkv"));
        Assert.Single(Directory.GetFiles(target, "*-poster.jpg"));
        Assert.True(File.Exists(other));
        Assert.True(File.Exists(readme));
    }

    private static OrganizeService Service(TempTree tree, ReleaseRef release) => new(
        new FakeLibrary(tree.P("meta"), [tree.P("movies")], [], [release]),
        new FakeMetadata((_, _) => null),
        new FileSystemReader(),
        new EpisodeSourceStore(),
        new PlanExecutor(new JournalStore(tree.P("_data/j")), NullLogger<PlanExecutor>.Instance),
        new OperationGate(),
        new NamingOptions(),
        NullLogger<OrganizeService>.Instance);
}
