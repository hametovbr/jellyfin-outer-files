using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.OuterFiles.IO;
using Jellyfin.Plugin.OuterFiles.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jellyfin.Plugin.OuterFiles.Tests;

public sealed class StaleFolderServiceTests
{
    private static (StaleFolderService Service, FakeLibrary Library, PlanExecutor Executor, JournalStore Journals) Create(TempTree tree)
    {
        var library = new FakeLibrary(tree.P("meta"), [tree.P("tv")], []);
        var journals = new JournalStore(tree.P("_data/journals"));
        var executor = new PlanExecutor(journals, NullLogger<PlanExecutor>.Instance);
        var service = new StaleFolderService(library, new FileSystemReader(), executor, new OperationGate(), NullLogger<StaleFolderService>.Instance);
        return (service, library, executor, journals);
    }

    [Fact]
    public void FindsOnlyMetadataOnlyTopLevelFolders()
    {
        using var tree = new TempTree();
        tree.File("tv/Ghost/tvshow.nfo", "nfo");
        tree.File("tv/Ghost/poster.jpg", "jpg");
        tree.File("tv/Ghost/Season 01/season.nfo", "season");
        tree.File("tv/.hidden/tvshow.nfo");
        Directory.CreateDirectory(tree.P("tv/Empty"));
        tree.File("tv/Show/episode.mkv");
        tree.File("tv/Show/tvshow.nfo");
        tree.File("tv/SubtitlesOnly/episode.srt");
        tree.File("tv/Unknown/readme.txt");
        var (service, _, _, _) = Create(tree);

        var stale = service.Find();

        Assert.Equal([tree.P("tv/Empty"), tree.P("tv/Ghost")], stale.Select(s => s.Folder).Order(StringComparer.Ordinal));
        var ghost = stale.Single(s => s.Name == "Ghost");
        Assert.Equal(3, ghost.Files);
        Assert.True(ghost.Bytes > 0);
    }

    [Fact]
    public async Task PlansAppliesAndUndoesToTheIdenticalTree()
    {
        using var tree = new TempTree();
        tree.File("tv/Ghost/tvshow.nfo", "nfo");
        tree.File("tv/Ghost/Season 01/season.nfo", "season");
        tree.File("tv/Show/episode.mkv", "video");
        var before = tree.Snapshot("_data");
        var (service, library, executor, journals) = Create(tree);

        var view = service.Plan(null);
        Assert.Empty(view.Conflicts);
        Assert.Single(view.Moves);
        Assert.Equal(2, view.Files);
        Assert.Equal(3, view.Operations); // trash root, trash run folder, directory move
        Assert.StartsWith(tree.P("tv/.outer-files-trash"), view.Moves[0].To, StringComparison.Ordinal);

        var result = await service.ApplyAsync(view.SessionId, view.Hash, CancellationToken.None);
        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(3, result.Done);
        Assert.Equal(1, library.Scans);
        Assert.False(Directory.Exists(tree.P("tv/Ghost")));
        Assert.True(File.Exists(view.Moves[0].To + "/Season 01/season.nfo"));
        Assert.Empty(service.Find());
        Assert.Equal("cleanup", journals.Read(result.JournalId!)!.Header.Kind);

        Assert.False((await service.ApplyAsync(view.SessionId, view.Hash, CancellationToken.None)).Succeeded);

        var undo = executor.Undo(result.JournalId!, [tree.P("tv")], CancellationToken.None);
        Assert.True(undo.Succeeded, undo.Error);
        Assert.Equal(before, tree.Snapshot("_data"));
    }

    [Fact]
    public async Task PlansOnlySelectedFoldersAndRefusesAChangedHash()
    {
        using var tree = new TempTree();
        tree.File("tv/A/a.nfo");
        tree.File("tv/B/b.nfo");
        var (service, _, _, _) = Create(tree);

        var view = service.Plan([tree.P("tv/B")]);
        Assert.Single(view.Moves);
        Assert.Equal(tree.P("tv/B"), view.Moves[0].From);

        Assert.False((await service.ApplyAsync(view.SessionId, "0000", CancellationToken.None)).Succeeded);
        Assert.True(File.Exists(tree.P("tv/B/b.nfo")));
        var result = await service.ApplyAsync(view.SessionId, view.Hash, CancellationToken.None);
        Assert.True(result.Succeeded, result.Error);
        Assert.True(Directory.Exists(tree.P("tv/A")));
        Assert.False(Directory.Exists(tree.P("tv/B")));
    }

    [Fact]
    public async Task EmptyPlanIsRefusedWhenApplied()
    {
        using var tree = new TempTree();
        tree.File("tv/Show/episode.mkv", "video");
        var (service, _, _, _) = Create(tree);
        var view = service.Plan(null);
        Assert.Empty(view.Moves);
        Assert.False((await service.ApplyAsync(view.SessionId, view.Hash, CancellationToken.None)).Succeeded);
    }
}
