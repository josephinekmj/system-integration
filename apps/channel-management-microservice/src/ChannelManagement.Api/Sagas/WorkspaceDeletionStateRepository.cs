using ChannelManagement.Api.Context;
using Microsoft.EntityFrameworkCore;

namespace ChannelManagement.Api.Sagas;

public interface ISagaStateRepository
{
    Task<WorkspaceDeletionState?> GetById(Guid sagaId);
    Task<WorkspaceDeletionState?> GetByWorkspace(Guid workspaceId);
    Task<List<Guid>> GetPending();
    Task Save(WorkspaceDeletionState state);
}

public class WorkspaceDeletionStateRepository(ChannelDbContext db) : ISagaStateRepository
{
    public Task<WorkspaceDeletionState?> GetById(Guid sagaId) =>
        db.WorkspaceDeletionSagas.SingleOrDefaultAsync(s => s.SagaId == sagaId);
    public Task<WorkspaceDeletionState?> GetByWorkspace(Guid workspaceId) =>
        db.WorkspaceDeletionSagas.SingleOrDefaultAsync(s => s.WorkspaceId == workspaceId);
    public Task<List<Guid>> GetPending() => db.WorkspaceDeletionSagas
        .Where(s => !s.IsCompleted && (!s.IsFailed || !s.FailureNotificationSent))
        .Select(s => s.SagaId).ToListAsync();
    public async Task Save(WorkspaceDeletionState state)
    {
        if (db.Entry(state).State == EntityState.Detached) db.WorkspaceDeletionSagas.Add(state);
        state.Version = Guid.NewGuid();
        await db.SaveChangesAsync();
    }
}
