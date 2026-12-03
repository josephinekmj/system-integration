using ChannelManagement.Api.Messaging;
using Shared.Contracts;

namespace ChannelManagement.Api.Sagas;

public class WorkspaceDeletionSagaOrchestrator(
    IMessageClient messageClient, ISagaStateRepository sagaRepo, IConfiguration configuration) :
    IMessageHandler<InitiateWorkspaceDeletion>,
    IMessageHandler<NotifyUsersSuccess>, IMessageHandler<NotifyUsersFailure>,
    IMessageHandler<TerminateCallsSuccess>, IMessageHandler<TerminateCallsFailure>,
    IMessageHandler<ArchiveChannelSuccess>, IMessageHandler<ArchiveChannelFailure>,
    IMessageHandler<DeleteFilesSuccess>, IMessageHandler<DeleteFilesFailure>,
    IMessageHandler<DeletionNotificationSent>, IMessageHandler<DeletionNotificationFailed>
{
    private int WarningSeconds => Math.Max(0, configuration.GetValue("Deletion:WarningSeconds", 60));

    public async Task Handle(InitiateWorkspaceDeletion message, CancellationToken ct)
    {
        if (message.SagaId == Guid.Empty || message.WorkspaceId == Guid.Empty)
            throw new ArgumentException("SagaId and WorkspaceId are required.");
        var state = await sagaRepo.GetById(message.SagaId);
        if (state is not null)
        {
            if (state.WorkspaceId != message.WorkspaceId)
                throw new InvalidOperationException("SagaId belongs to another workspace.");
            return;
        }
        if (await sagaRepo.GetByWorkspace(message.WorkspaceId) is not null)
            throw new InvalidOperationException("Workspace already has a deletion saga.");
        state = new WorkspaceDeletionState
        {
            SagaId = message.SagaId, WorkspaceId = message.WorkspaceId, RequestedAt = message.RequestedAt
        };
        await sagaRepo.Save(state);
        await Dispatch(state.SagaId, ct);
    }

    public async Task Handle(NotifyUsersSuccess message, CancellationToken ct)
    {
        var state = await Get(message.SagaId, message.WorkspaceId);
        if (state.IsFailed || state.IsCompleted || state.UsersNotified) return;
        state.UsersNotified = true;
        // Persist the deadline: restarting the process must not lose the warning period.
        state.DeleteAfter = DateTime.UtcNow.AddSeconds(WarningSeconds);
        await Continue(state, ct);
    }

    public async Task Handle(TerminateCallsSuccess message, CancellationToken ct)
    {
        var state = await Get(message.SagaId, message.WorkspaceId);
        if (state.IsFailed || state.IsCompleted || !state.UsersNotified || state.CallsTerminated
            || DateTime.UtcNow < state.DeleteAfter) return;
        state.CallsTerminated = true;
        await Continue(state, ct);
    }

    public async Task Handle(ArchiveChannelSuccess message, CancellationToken ct)
    {
        var state = await Get(message.SagaId, message.WorkspaceId);
        if (state.IsFailed || state.IsCompleted || !state.CallsTerminated || state.ChannelsArchived) return;
        state.ChannelsArchived = true;
        await Continue(state, ct);
    }

    public async Task Handle(DeleteFilesSuccess message, CancellationToken ct)
    {
        var state = await Get(message.SagaId, message.WorkspaceId);
        if (state.IsFailed || state.IsCompleted || !state.ChannelsArchived || state.FilesDeleted) return;
        state.FilesDeleted = true;
        await Continue(state, ct);
    }

    public Task Handle(NotifyUsersFailure m, CancellationToken ct) =>
        Fail(m.SagaId, m.WorkspaceId, "NotifyUsers", m.ErrorMessage, ct);
    public Task Handle(TerminateCallsFailure m, CancellationToken ct) =>
        Fail(m.SagaId, m.WorkspaceId, "TerminateCalls", m.ErrorMessage, ct);
    public Task Handle(ArchiveChannelFailure m, CancellationToken ct) =>
        Fail(m.SagaId, m.WorkspaceId, "ArchiveChannels", m.ErrorMessage, ct);
    public Task Handle(DeleteFilesFailure m, CancellationToken ct) =>
        Fail(m.SagaId, m.WorkspaceId, "DeleteFiles", m.ErrorMessage, ct);

    public async Task Handle(DeletionNotificationSent message, CancellationToken ct)
    {
        var state = await Get(message.SagaId, message.WorkspaceId);
        if (state.IsCompleted) return;
        if (message.DeletionSucceeded && !state.IsFailed && state.FilesDeleted)
        {
            state.IsCompleted = true;
            state.CompletedAt = DateTime.UtcNow;
        }
        else if (!message.DeletionSucceeded && state.IsFailed)
            state.FailureNotificationSent = true;
        else return;
        await sagaRepo.Save(state);
    }

    public async Task Handle(DeletionNotificationFailed message, CancellationToken ct)
    {
        if (message.DeletionSucceeded)
            await Fail(message.SagaId, message.WorkspaceId, "FinalNotification", message.ErrorMessage, ct);
        // Failure notices are retried by the worker until acknowledged.
    }

    public async Task Retry(Guid sagaId, CancellationToken ct)
    {
        var state = await sagaRepo.GetById(sagaId) ?? throw new InvalidOperationException("Unknown saga.");
        if (!state.IsFailed || state.IsCompleted) return;
        state.IsFailed = false;
        state.FailureNotificationSent = false;
        state.ErrorMessage = null;
        await Continue(state, ct);
    }

    private async Task Fail(Guid sagaId, Guid workspaceId, string step, string error, CancellationToken ct)
    {
        var state = await Get(sagaId, workspaceId);
        if (state.IsCompleted || state.IsFailed || NextStep(state) != step) return;
        state.IsFailed = true;
        state.ErrorMessage = string.IsNullOrWhiteSpace(error) ? step + " failed." : error;
        // No restore: completed business actions are kept, including archived channels.
        await Continue(state, ct);
    }

    private async Task Continue(WorkspaceDeletionState state, CancellationToken ct)
    {
        state.LastDispatchedAt = null;
        await sagaRepo.Save(state);
        await Dispatch(state.SagaId, ct);
    }

    private async Task<WorkspaceDeletionState> Get(Guid sagaId, Guid workspaceId)
    {
        var state = await sagaRepo.GetById(sagaId) ?? throw new InvalidOperationException("Unknown saga.");
        if (state.WorkspaceId != workspaceId) throw new InvalidOperationException("Workspace does not match saga.");
        return state;
    }

    private static string NextStep(WorkspaceDeletionState s) =>
        !s.UsersNotified ? "NotifyUsers" : !s.CallsTerminated ? "TerminateCalls" :
        !s.ChannelsArchived ? "ArchiveChannels" : !s.FilesDeleted ? "DeleteFiles" : "FinalNotification";

    // Also called by the worker after a crash or a missing reply. Receivers must be idempotent.
    public async Task Dispatch(Guid sagaId, CancellationToken ct)
    {
        var s = await sagaRepo.GetById(sagaId) ?? throw new InvalidOperationException("Unknown saga.");
        if (s.IsCompleted || (s.IsFailed && s.FailureNotificationSent)) return;
        if (s.LastDispatchedAt > DateTime.UtcNow.AddSeconds(-15)) return;
        if (!s.IsFailed && s.UsersNotified && !s.CallsTerminated && DateTime.UtcNow < s.DeleteAfter) return;
        // Persist before publishing. A fast reply may change the state immediately.
        s.LastDispatchedAt = DateTime.UtcNow;
        await sagaRepo.Save(s);
        if (s.IsFailed)
            await messageClient.PublishAsync(new DeletionFailureNotification
                { SagaId = s.SagaId, WorkspaceId = s.WorkspaceId, ErrorMessage = s.ErrorMessage ?? "Deletion failed." }, ct);
        else if (!s.UsersNotified)
            await messageClient.PublishAsync(new NotifyUsers
                { SagaId = s.SagaId, WorkspaceId = s.WorkspaceId, WarningSeconds = WarningSeconds }, ct);
        else if (!s.CallsTerminated)
            await messageClient.PublishAsync(new TerminateCalls { SagaId = s.SagaId, WorkspaceId = s.WorkspaceId }, ct);
        else if (!s.ChannelsArchived)
            await messageClient.PublishAsync(new ArchiveChannels { SagaId = s.SagaId, WorkspaceId = s.WorkspaceId }, ct);
        else if (!s.FilesDeleted)
            await messageClient.PublishAsync(new DeleteFiles { SagaId = s.SagaId, WorkspaceId = s.WorkspaceId }, ct);
        else
            await messageClient.PublishAsync(new DeletionSuccessNotification { SagaId = s.SagaId, WorkspaceId = s.WorkspaceId }, ct);
    }
}
