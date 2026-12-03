using ChannelManagement.Api.Context;
using ChannelManagement.Api.Messaging;
using Microsoft.EntityFrameworkCore;
using Shared.Contracts;

namespace ChannelManagement.Api.Sagas;

public class ArchiveChannelsHandler(ChannelDbContext db, IMessageClient client) : IMessageHandler<ArchiveChannels>
{
    public async Task Handle(ArchiveChannels message, CancellationToken ct)
    {
        // Reject unrelated commands. Channel Management is the coordinator in this exercise.
        var state = await db.WorkspaceDeletionSagas.SingleAsync(s => s.SagaId == message.SagaId, ct);
        if (state.WorkspaceId != message.WorkspaceId) throw new InvalidOperationException("Workspace does not match saga.");
        if (!state.CallsTerminated || state.IsFailed || state.IsCompleted) return;
        try
        {
            var channels = await db.Channels.Where(c => c.serverId == message.WorkspaceId).ToListAsync(ct);
            foreach (var channel in channels) channel.ArchivedBySagaId = message.SagaId;
            await db.SaveChangesAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            await client.PublishAsync(new ArchiveChannelFailure
                { SagaId = message.SagaId, WorkspaceId = message.WorkspaceId, ErrorMessage = "Channel archive failed." }, ct);
            return;
        }
        // Outside the try: a publishing error is not a failed database operation.
        await client.PublishAsync(new ArchiveChannelSuccess
            { SagaId = message.SagaId, WorkspaceId = message.WorkspaceId }, ct);
    }
}
