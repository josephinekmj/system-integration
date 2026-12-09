using ChannelManagement.Api.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using Shared.Contracts;

namespace ChannelManagement.Api.Sagas;

[ApiController, Route("api/workspace-archives"), Authorize(Roles = "admin")]
public class WorkspaceArchiveController(WorkspaceArchiveSaga saga, ChannelDbContext db) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Start(ArchiveWorkspace request, CancellationToken ct)
    {
        if (request.SagaId == Guid.Empty || request.WorkspaceId == Guid.Empty)
            return BadRequest("SagaId and WorkspaceId are required.");
        var previous = await db.WorkspaceArchiveSagas.FindAsync([request.SagaId], ct);
        if (previous is not null && previous.WorkspaceId != request.WorkspaceId)
            return Conflict("SagaId belongs to another workspace.");
        if (previous is null && await db.WorkspaceArchiveSagas.AnyAsync(s => s.WorkspaceId == request.WorkspaceId, ct))
            return Conflict("Workspace already has an archive saga.");
        var state = await saga.Start(request, ct);
        return AcceptedAtAction(nameof(Get), new { sagaId = state.SagaId }, state);
    }

    [HttpGet("{sagaId:guid}")]
    public async Task<IActionResult> Get(Guid sagaId, CancellationToken ct)
    {
        var state = await db.WorkspaceArchiveSagas.FindAsync([sagaId], ct);
        return state is null ? NotFound() : Ok(state);
    }
}
