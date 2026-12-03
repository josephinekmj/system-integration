using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shared.Contracts;

namespace ChannelManagement.Api.Sagas;

[ApiController, Route("api/workspace-deletions"), Authorize(Roles = "admin")]
public class WorkspaceDeletionController(WorkspaceDeletionSagaOrchestrator saga, ISagaStateRepository repo) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Start(InitiateWorkspaceDeletion request, CancellationToken ct)
    {
        if (request.SagaId == Guid.Empty || request.WorkspaceId == Guid.Empty)
            return BadRequest("SagaId and WorkspaceId are required.");
        try { await saga.Handle(request, ct); }
        catch (InvalidOperationException ex) { return Conflict(ex.Message); }
        return AcceptedAtAction(nameof(Get), new { sagaId = request.SagaId }, await repo.GetById(request.SagaId));
    }

    [HttpPost("{sagaId:guid}/retry")]
    public async Task<IActionResult> Retry(Guid sagaId, CancellationToken ct)
    {
        if (await repo.GetById(sagaId) is null) return NotFound();
        await saga.Retry(sagaId, ct);
        return Accepted(await repo.GetById(sagaId));
    }

    [HttpGet("{sagaId:guid}")]
    public async Task<IActionResult> Get(Guid sagaId)
    {
        var state = await repo.GetById(sagaId);
        return state is null ? NotFound() : Ok(state);
    }
}
