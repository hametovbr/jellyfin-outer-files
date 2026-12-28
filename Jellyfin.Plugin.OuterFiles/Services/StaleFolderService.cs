using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.OuterFiles.Domain.Cleanup;
using Jellyfin.Plugin.OuterFiles.Domain.Plans;
using Jellyfin.Plugin.OuterFiles.Host;
using Jellyfin.Plugin.OuterFiles.IO;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.OuterFiles.Services;

/// <summary>
/// A top-level library folder that holds no media — only Jellyfin/plugin metadata (or nothing).
/// </summary>
/// <param name="Folder">Absolute folder path.</param>
/// <param name="LibraryRoot">Library root that contains it.</param>
/// <param name="Name">Folder name.</param>
/// <param name="Files">Number of files inside.</param>
/// <param name="Bytes">Total size of the files inside.</param>
public sealed record StaleFolder(string Folder, string LibraryRoot, string Name, int Files, long Bytes);

/// <summary>
/// One stale folder moved to the quarantine in a cleanup plan.
/// </summary>
/// <param name="From">Current folder path.</param>
/// <param name="To">Trash path.</param>
/// <param name="Folder">Folder name.</param>
/// <param name="Files">Number of files moved with it.</param>
/// <param name="Bytes">Total size moved with it.</param>
public sealed record StaleMove(string From, string To, string Folder, int Files, long Bytes);

/// <summary>
/// A reviewed stale-folder cleanup plan.
/// </summary>
/// <param name="SessionId">Session holding the plan.</param>
/// <param name="Hash">Plan hash the user confirms.</param>
/// <param name="Moves">Folders that move to the trash.</param>
/// <param name="TrashFolders">Trash folders created by this run.</param>
/// <param name="Operations">Number of plan operations.</param>
/// <param name="Conflicts">Why the plan cannot be applied.</param>
/// <param name="Files">Total files selected.</param>
/// <param name="Bytes">Total bytes selected.</param>
public sealed record StalePlanView(string SessionId, string Hash, IReadOnlyList<StaleMove> Moves, IReadOnlyList<string> TrashFolders, int Operations, IReadOnlyList<Conflict> Conflicts, int Files, long Bytes);

/// <summary>
/// Finds metadata-only folders directly under library roots and moves selected ones to
/// <c>&lt;library&gt;/.outer-files-trash/&lt;timestamp&gt;/</c> through a journaled plan. Nothing is deleted:
/// the move can be undone from the journal like an organize run.
/// </summary>
public sealed class StaleFolderService
{
    private readonly ILibrarySource _library;
    private readonly FileSystemReader _reader;
    private readonly PlanExecutor _executor;
    private readonly OperationGate _gate;
    private readonly ILogger<StaleFolderService> _logger;
    private readonly ConcurrentDictionary<string, Session> _sessions = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of the <see cref="StaleFolderService"/> class.
    /// </summary>
    /// <param name="library">Library source.</param>
    /// <param name="reader">File system reader.</param>
    /// <param name="executor">Plan executor.</param>
    /// <param name="gate">Operation gate.</param>
    /// <param name="logger">Logger.</param>
    public StaleFolderService(ILibrarySource library, FileSystemReader reader, PlanExecutor executor, OperationGate gate, ILogger<StaleFolderService> logger)
    {
        _library = library;
        _reader = reader;
        _executor = executor;
        _gate = gate;
        _logger = logger;
    }

    /// <summary>
    /// Lists stale top-level library folders. Dot folders and symlinks are ignored.
    /// </summary>
    /// <returns>Stale folders.</returns>
    public IReadOnlyList<StaleFolder> Find()
    {
        var result = new List<StaleFolder>();
        foreach (var root in _library.LibraryRoots())
        {
            if (!Directory.Exists(root))
            {
                continue;
            }

            foreach (var folder in Directory.EnumerateDirectories(root).OrderBy(d => d, StringComparer.Ordinal))
            {
                var name = Path.GetFileName(folder);
                if (name.StartsWith('.') || new DirectoryInfo(folder).LinkTarget is not null)
                {
                    continue;
                }

                var files = _reader.Snapshot(folder);
                if (!StaleFolderRule.IsStale(files))
                {
                    continue;
                }

                long bytes = 0;
                foreach (var file in files)
                {
                    try
                    {
                        bytes += new FileInfo(file).Length;
                    }
                    catch (IOException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                }

                result.Add(new StaleFolder(folder, root, name, files.Count, bytes));
            }
        }

        return result.OrderBy(x => x.LibraryRoot, StringComparer.Ordinal).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Builds a plan for all stale folders, or only the requested absolute folder paths.
    /// </summary>
    /// <param name="paths">Selected folder paths, or null for all stale folders.</param>
    /// <returns>The plan view.</returns>
    public StalePlanView Plan(IReadOnlyCollection<string>? paths)
    {
        var stale = Find();
        if (paths is not null && paths.Count > 0)
        {
            var selectedPaths = new HashSet<string>(paths.Select(p => p.TrimEnd('/', '\\')), StringComparer.Ordinal);
            stale = stale.Where(s => selectedPaths.Contains(s.Folder)).ToList();
        }

        var timestamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture);
        var trashByLibrary = stale
            .Select(s => s.LibraryRoot)
            .Distinct(StringComparer.Ordinal)
            .ToDictionary(r => r, r => Path.Combine(r, ".outer-files-trash", timestamp), StringComparer.Ordinal);
        var operations = new List<Operation>();
        var conflicts = new List<Conflict>();
        foreach (var (root, trash) in trashByLibrary)
        {
            var trashRoot = Path.Combine(root, ".outer-files-trash");
            if (!Directory.Exists(trashRoot))
            {
                if (Exists(trashRoot))
                {
                    conflicts.Add(new Conflict("target-exists", trashRoot, "Trash root already exists but is not a folder."));
                }
                else
                {
                    operations.Add(new CreateDirectory(trashRoot, "cleanup trash root"));
                }
            }

            if (Exists(trash))
            {
                conflicts.Add(new Conflict("target-exists", trash, "Trash folder already exists."));
            }
            else
            {
                operations.Add(new CreateDirectory(trash, "cleanup trash folder"));
            }
        }

        var moves = new List<StaleMove>();
        foreach (var folder in stale)
        {
            var target = Path.Combine(trashByLibrary[folder.LibraryRoot], folder.Name);
            if (Exists(target))
            {
                conflicts.Add(new Conflict("target-exists", target, "Target already exists."));
            }

            operations.Add(new MoveDirectory(folder.Folder, target, "stale metadata-only folder"));
            moves.Add(new StaleMove(folder.Folder, target, folder.Name, folder.Files, folder.Bytes));
        }

        var plan = new Plan("Move stale folders to trash", operations);
        conflicts.AddRange(PlanValidator.Validate(plan, _library.LibraryRoots()));
        var id = Guid.NewGuid().ToString("N");
        _sessions[id] = new Session(plan, _library.LibraryRoots(), conflicts);
        return new StalePlanView(
            id,
            plan.Hash,
            moves,
            trashByLibrary.Values.Distinct(StringComparer.Ordinal).ToList(),
            operations.Count,
            conflicts,
            stale.Sum(s => s.Files),
            stale.Sum(s => s.Bytes));
    }

    /// <summary>
    /// Applies a reviewed cleanup plan.
    /// </summary>
    /// <param name="sessionId">Session id.</param>
    /// <param name="hash">Plan hash the user reviewed.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<ExecutionResult> ApplyAsync(string sessionId, string hash, CancellationToken cancellationToken)
    {
        if (!_sessions.TryGetValue(sessionId, out var session))
        {
            return new ExecutionResult(null, 0, 0, [], "No plan for this session; build the plan first.");
        }

        if (!string.Equals(session.Plan.Hash, hash, StringComparison.Ordinal))
        {
            return new ExecutionResult(null, 0, 0, [], "The plan changed since it was shown; review it again.");
        }

        if (session.Conflicts.Count > 0)
        {
            return new ExecutionResult(null, 0, 0, session.Conflicts, "The plan has conflicts.");
        }

        if (session.Plan.IsEmpty)
        {
            return new ExecutionResult(null, 0, 0, [], "Nothing to clean.");
        }

        var (ran, result) = await _gate.TryRunAsync("cleanup", ct => Task.Run(() => _executor.Apply(session.Plan, "cleanup", session.Roots, ct), ct), cancellationToken).ConfigureAwait(false);
        if (!ran)
        {
            return new ExecutionResult(null, 0, 0, [], $"Another operation is running ({_gate.Current}); try again in a moment.");
        }

        _logger.LogInformation("Outer Files: stale folder cleanup: {Done} steps, error: {Error}", result!.Done, result.Error ?? "none");
        _library.QueueLibraryScan();
        _sessions.TryRemove(sessionId, out _);
        return result;
    }

    private static bool Exists(string path)
        => File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget is not null;

    private sealed record Session(Plan Plan, IReadOnlyCollection<string> Roots, IReadOnlyList<Conflict> Conflicts);
}
