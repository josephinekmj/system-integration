using ChannelManagement.Api.Context;
using ChannelManagement.Api.Messaging;
using Microsoft.EntityFrameworkCore;
using Shared.Contracts;

namespace ChannelManagement.Api.Sagas;

// Persistent pending state doubles as a small outbox: unfinished commands are
// redispatched after a crash or missing response. Receivers MUST deduplicate SagaId.
public class WorkspaceArchiveWorker(
    IMessageClient client, IServiceScopeFactory scopes,
    ILogger<WorkspaceArchiveWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await client.SubscribeAsync<WorkspaceFilesDeleted>("channel-workspace-files-deleted", async message =>
        {
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<WorkspaceArchiveSaga>().FilesDeleted(message, ct);
        }, ct);
        await client.SubscribeAsync<WorkspaceFilesDeletionFailed>("channel-workspace-files-failed", async message =>
        {
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<WorkspaceArchiveSaga>().FilesFailed(message, ct);
        }, ct);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ChannelDbContext>();
                var threshold = DateTime.UtcNow.AddSeconds(-30);
                var pending = await db.WorkspaceArchiveSagas.Where(s =>
                    s.Status == ArchiveStatus.WaitingForFiles &&
                    (s.LastDispatchedAt == null || s.LastDispatchedAt < threshold)).ToListAsync(ct);
                foreach (var state in pending)
                {
                    await client.PublishAsync(new DeleteWorkspaceFiles(state.SagaId, state.WorkspaceId), ct);
                    state.LastDispatchedAt = DateTime.UtcNow;
                    state.Version = Guid.NewGuid();
                    await db.SaveChangesAsync(ct);
                    logger.LogInformation("Dispatched archive saga {SagaId}", state.SagaId);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Archive dispatch failed; persistent state will be retried");
            }
        } while (await timer.WaitForNextTickAsync(ct));
    }
}
