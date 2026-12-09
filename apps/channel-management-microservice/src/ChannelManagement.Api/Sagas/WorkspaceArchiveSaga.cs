using ChannelManagement.Api.Context;
using Microsoft.EntityFrameworkCore;
using Shared.Contracts;

namespace ChannelManagement.Api.Sagas;

// Business coordination only. A technical failure propagates for retry; it is not
// converted into a business rejection. EF saves local state and channel changes together.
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
            throw new InvalidOperationException("Workspace already has an archive saga; inspect its status.");

        // Only this saga's previously active channels receive its ownership marker.
        var channels = await db.Channels.Where(c => c.serverId == command.WorkspaceId
            && c.ArchivedBySagaId == null).ToListAsync(ct);
        foreach (var channel in channels) channel.ArchivedBySagaId = command.SagaId;

        var state = new WorkspaceArchiveState
        {
            SagaId = command.SagaId, WorkspaceId = command.WorkspaceId,
            Status = ArchiveStatus.WaitingForFiles, StartedAt = DateTime.UtcNow
        };
        db.WorkspaceArchiveSagas.Add(state);
        await db.SaveChangesAsync(ct);
        return state;
    }

    public Task Prepared(WorkspaceFilesPrepared message, CancellationToken ct) =>
        Finish(message.SagaId, message.WorkspaceId, null, ct);

    public Task Rejected(WorkspaceFilesRejected message, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(message.Reason))
            throw new ArgumentException("A business rejection requires a reason.");
        return Finish(message.SagaId, message.WorkspaceId, message.Reason, ct);
    }

    private async Task Finish(Guid sagaId, Guid workspaceId, string? reason, CancellationToken ct)
    {
        var state = await db.WorkspaceArchiveSagas.FindAsync([sagaId], ct)
            ?? throw new InvalidOperationException("Unknown saga; retry after its start is persisted.");
        if (state.WorkspaceId != workspaceId)
            throw new InvalidOperationException("Workspace does not match saga.");
        var result = reason is null ? ArchiveStatus.Completed : ArchiveStatus.Compensated;
        if (state.Status != ArchiveStatus.WaitingForFiles)
        {
            if (state.Status != result)
                throw new InvalidOperationException("Conflicting outcome; manual investigation required.");
            return; // Duplicate delivery: do not repeat compensation.
        }
        if (reason is not null)
        {
            var channels = await db.Channels.IgnoreQueryFilters().Where(c => c.ArchivedBySagaId == sagaId).ToListAsync(ct);
            foreach (var channel in channels) channel.ArchivedBySagaId = null;
        }
        state.Status = result;
        state.FailureReason = reason;
        state.FinishedAt = DateTime.UtcNow;
        state.Version = Guid.NewGuid();
        await db.SaveChangesAsync(ct);
    }
}
