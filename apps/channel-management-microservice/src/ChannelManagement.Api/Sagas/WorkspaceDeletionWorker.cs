using ChannelManagement.Api.Messaging;
using Shared.Contracts;

namespace ChannelManagement.Api.Sagas;

public class WorkspaceDeletionWorker(IMessageClient client, IServiceScopeFactory scopes,
    ILogger<WorkspaceDeletionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Subscribe<InitiateWorkspaceDeletion>((s, m) => s.Handle(m, ct), ct);
        await Subscribe<NotifyUsersSuccess>((s, m) => s.Handle(m, ct), ct);
        await Subscribe<NotifyUsersFailure>((s, m) => s.Handle(m, ct), ct);
        await Subscribe<TerminateCallsSuccess>((s, m) => s.Handle(m, ct), ct);
        await Subscribe<TerminateCallsFailure>((s, m) => s.Handle(m, ct), ct);
        await Subscribe<ArchiveChannelSuccess>((s, m) => s.Handle(m, ct), ct);
        await Subscribe<ArchiveChannelFailure>((s, m) => s.Handle(m, ct), ct);
        await Subscribe<DeleteFilesSuccess>((s, m) => s.Handle(m, ct), ct);
        await Subscribe<DeleteFilesFailure>((s, m) => s.Handle(m, ct), ct);
        await Subscribe<DeletionNotificationSent>((s, m) => s.Handle(m, ct), ct);
        await Subscribe<DeletionNotificationFailed>((s, m) => s.Handle(m, ct), ct);
        await client.SubscribeAsync<ArchiveChannels>("workspace-channel-archive", async message =>
        {
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<ArchiveChannelsHandler>().Handle(message, ct);
        }, ct);

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        do
        {
            try
            {
                List<Guid> pending;
                using (var scope = scopes.CreateScope())
                    pending = await scope.ServiceProvider.GetRequiredService<ISagaStateRepository>().GetPending();
                foreach (var sagaId in pending)
                {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<WorkspaceDeletionSagaOrchestrator>().Dispatch(sagaId, ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogWarning(ex, "Workspace deletion dispatch will retry"); }
        } while (await timer.WaitForNextTickAsync(ct));
    }

    private Task Subscribe<T>(Func<WorkspaceDeletionSagaOrchestrator, T, Task> handle, CancellationToken ct)
        where T : class => client.SubscribeAsync<T>("workspace-deletion-" + typeof(T).Name, async message =>
        {
            using var scope = scopes.CreateScope();
            await handle(scope.ServiceProvider.GetRequiredService<WorkspaceDeletionSagaOrchestrator>(), message);
        }, ct);
}
