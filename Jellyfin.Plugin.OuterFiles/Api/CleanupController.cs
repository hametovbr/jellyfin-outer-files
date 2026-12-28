using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.OuterFiles.IO;
using Jellyfin.Plugin.OuterFiles.Services;
using MediaBrowser.Common.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.OuterFiles.Api;

/// <summary>
/// Stale-folder cleanup endpoints: list metadata-only library folders and quarantine the selected ones
/// in <c>.outer-files-trash</c> through a journaled, undoable plan.
/// </summary>
[ApiController]
[Route("OuterFiles/Cleanup")]
[Authorize(Policy = Policies.RequiresElevation)]
public class CleanupController : ControllerBase
{
    private readonly StaleFolderService _stale;

    /// <summary>
    /// Initializes a new instance of the <see cref="CleanupController"/> class.
    /// </summary>
    /// <param name="stale">Stale folder service.</param>
    public CleanupController(StaleFolderService stale)
    {
        _stale = stale;
    }

    /// <summary>Lists top-level library folders that contain no media.</summary>
    /// <returns>Stale folders.</returns>
    [HttpGet("Stale")]
    public ActionResult<IReadOnlyList<StaleFolder>> Stale() => Ok(_stale.Find());

    /// <summary>Builds a quarantine plan for all stale folders or the selected ones.</summary>
    /// <param name="body">Selected folder paths; null means all.</param>
    /// <returns>The plan view.</returns>
    [HttpPost("Plan")]
    public ActionResult<StalePlanView> Plan([FromBody, Required] StalePlanBody body) => Ok(_stale.Plan(body.Paths));

    /// <summary>Applies the reviewed cleanup plan.</summary>
    /// <param name="body">Session and plan hash.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Result.</returns>
    [HttpPost("Apply")]
    public async Task<ActionResult<ExecutionResult>> Apply([FromBody, Required] StaleApplyBody body, CancellationToken cancellationToken)
        => Ok(await _stale.ApplyAsync(body.SessionId, body.Hash, cancellationToken).ConfigureAwait(false));
}

/// <summary>Body of Cleanup Plan.</summary>
/// <param name="Paths">Selected stale folder paths, or null for every stale folder.</param>
public sealed record StalePlanBody(IReadOnlyList<string>? Paths = null);

/// <summary>Body of Cleanup Apply.</summary>
/// <param name="SessionId">Session.</param>
/// <param name="Hash">Plan hash.</param>
public sealed record StaleApplyBody(string SessionId, string Hash);
