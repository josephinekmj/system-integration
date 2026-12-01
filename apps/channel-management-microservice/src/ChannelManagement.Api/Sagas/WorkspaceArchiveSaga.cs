using ChannelManagement.Api.Context;
using Microsoft.EntityFrameworkCore;
using Shared.Contracts;

namespace ChannelManagement.Api.Sagas;

// Once deletion is accepted, channels are never restored.
// Technical failures propagate for retry; business failures need an explicit retry.
public class WorkspaceArchiveSaga(ChannelDbContext db)
{
    public async Task<WorkspaceArchiveState> Start(ArchiveWorkspace command, CancellationToken ct)
    {
        if (command.SagaId == Guid.Empty || command.WorkspaceId == Guid.Empty)
            throw new ArgumentException("SagaId and WorkspaceId are required.");
        var existing = await db.WorkspaceArchiveSagas.FindAsync([command.SagaId], ct);
        if (existing is not null)
        {
            if (existing.WorkspaceId != command.WorkspaceId)
                throw new InvalidOperationException("SagaId belongs to another workspace.");
            return existing;
        }
        if (await db.WorkspaceArchiveSagas.AnyAsync(s => s.WorkspaceId == command.WorkspaceId, ct))
            throw new InvalidOperationException("Workspace already has a deletion saga.");

        var channels = await db.Channels.Where(c => c.serverId == command.WorkspaceId).ToListAsync(ct);
        foreach (var channel in channels) channel.ArchivedBySagaId = command.SagaId;
        var state = new WorkspaceArchiveState
        {
            SagaId = command.SagaId, WorkspaceId = command.WorkspaceId,
            Status = ArchiveStatus.WaitingForFiles, StartedAt = DateTime.UtcNow
        };
        db.WorkspaceArchiveSagas.Add(state);
        // Hiding channels and recording the pending command happen in one local commit.
        await db.SaveChangesAsync(ct);
        return state;
    }

    public async Task FilesDeleted(WorkspaceFilesDeleted message, CancellationToken ct)
    {
        var state = await Get(message.SagaId, message.WorkspaceId, ct);
        if (state.Status == ArchiveStatus.Completed) return;
        // A confirmed success can arrive after a failure. Never undo irreversible work.
        var channels = await db.Channels.IgnoreQueryFilters()
            .Where(c => c.serverId == state.WorkspaceId).ToListAsync(ct);
        db.Channels.RemoveRange(channels);
        state.Status = ArchiveStatus.Completed;
        state.FailureReason = null;
        state.FinishedAt = DateTime.UtcNow;
        state.Version = Guid.NewGuid();
        await db.SaveChangesAsync(ct);
    }

    public async Task FilesFailed(WorkspaceFilesDeletionFailed message, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(message.Reason))
            throw new ArgumentException("A failure requires a reason.");
        var state = await Get(message.SagaId, message.WorkspaceId, ct);
        if (state.Status == ArchiveStatus.Completed) return; // A late failure cannot undo success.
        if (state.Status == ArchiveStatus.NeedsAttention) return;
        state.Status = ArchiveStatus.NeedsAttention;
        state.FailureReason = message.Reason;
        state.Version = Guid.NewGuid();
        await db.SaveChangesAsync(ct);
    }

    public async Task<WorkspaceArchiveState> Retry(RetryWorkspaceDeletion command, CancellationToken ct)
    {
        var state = await db.WorkspaceArchiveSagas.FindAsync([command.SagaId], ct)
            ?? throw new InvalidOperationException("Unknown deletion saga.");
        if (state.Status != ArchiveStatus.NeedsAttention) return state;
        state.Status = ArchiveStatus.WaitingForFiles;
        state.FailureReason = null;
        state.LastDispatchedAt = null;
        state.Version = Guid.NewGuid();
        await db.SaveChangesAsync(ct);
        return state;
    }

    private async Task<WorkspaceArchiveState> Get(Guid sagaId, Guid workspaceId, CancellationToken ct)
    {
        var state = await db.WorkspaceArchiveSagas.FindAsync([sagaId], ct)
            ?? throw new InvalidOperationException("Unknown saga; retry after its start is persisted.");
        if (state.WorkspaceId != workspaceId)
            throw new InvalidOperationException("Workspace does not match saga.");
        return state;
    }
}
