using ChannelManagement.Api.Context;
using ChannelManagement.Api.Messaging;
using ChannelManagement.Api.Models;
using ChannelManagement.Api.Sagas;
using ChannelManagement.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Shared.Contracts;

namespace UnitTests;

public class WorkspaceDeletionTests
{
    private sealed class Client : IMessageClient
    {
        public List<object> Published { get; } = [];
        public Task PublishAsync<T>(T message, CancellationToken ct = default) where T : class
        { Published.Add(message); return Task.CompletedTask; }
        public Task SubscribeAsync<T>(string id, Func<T, Task> handler, CancellationToken ct = default) where T : class => throw new NotSupportedException();
        public Task<TReply> RequestAsync<T, TReply>(T message, CancellationToken ct = default) where T : class where TReply : class => throw new NotSupportedException();
        public Task RespondAsync<T, TReply>(Func<T, Task<TReply>> handler, CancellationToken ct = default) where T : class where TReply : class => throw new NotSupportedException();
    }

    private static ChannelDbContext Open() => new(new DbContextOptionsBuilder<ChannelDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private static WorkspaceDeletionSagaOrchestrator Saga(ChannelDbContext db, Client client, int seconds = 0) =>
        new(client, new WorkspaceDeletionStateRepository(db), new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Deletion:WarningSeconds"] = seconds.ToString() }).Build());
    private static Channels Channel(Guid workspace) => new()
    {
        id = Guid.NewGuid(), serverId = workspace, title = "General", type = "Text",
        categories = "General", userroles = "Member", writerights = "Member", description = "Example"
    };

    [Fact]
    public async Task HappyPath_SendsCommandsInOrder_AndWaitsForFinalNotification()
    {
        await using var db = Open(); var client = new Client(); var saga = Saga(db, client);
        var start = new InitiateWorkspaceDeletion { WorkspaceId = Guid.NewGuid() };
        db.Channels.AddRange(Channel(start.WorkspaceId), Channel(Guid.NewGuid())); await db.SaveChangesAsync();
        await saga.Handle(start, default);
        Assert.IsType<NotifyUsers>(client.Published.Last());
        await saga.Handle(new NotifyUsersSuccess { SagaId = start.SagaId, WorkspaceId = start.WorkspaceId }, default);
        Assert.IsType<TerminateCalls>(client.Published.Last());
        await saga.Handle(new TerminateCallsSuccess { SagaId = start.SagaId, WorkspaceId = start.WorkspaceId }, default);
        var command = Assert.IsType<ArchiveChannels>(client.Published.Last());
        await new ArchiveChannelsHandler(db, client).Handle(command, default);
        await saga.Handle(Assert.IsType<ArchiveChannelSuccess>(client.Published.Last()), default);
        Assert.IsType<DeleteFiles>(client.Published.Last());
        Assert.Single(await db.Channels.ToListAsync()); // Only the other workspace remains visible.
        await saga.Handle(new DeleteFilesSuccess { SagaId = start.SagaId, WorkspaceId = start.WorkspaceId }, default);
        Assert.IsType<DeletionSuccessNotification>(client.Published.Last());
        var state = await db.WorkspaceDeletionSagas.SingleAsync();
        Assert.False(state.IsCompleted);
        await saga.Handle(new DeletionNotificationSent
            { SagaId = start.SagaId, WorkspaceId = start.WorkspaceId, DeletionSucceeded = true }, default);
        Assert.True(state.IsCompleted); Assert.NotNull(state.CompletedAt);
        Assert.Equal(2, await db.Channels.IgnoreQueryFilters().CountAsync()); // Archive, not physical channel deletion.
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    public async Task EveryFailure_PreservesProgress_AndRetryResendsOnlyMissingStep(int step)
    {
        await using var db = Open(); var client = new Client(); var saga = Saga(db, client);
        var state = new WorkspaceDeletionState
        {
            SagaId = Guid.NewGuid(), WorkspaceId = Guid.NewGuid(), RequestedAt = DateTime.UtcNow,
            UsersNotified = step > 0, CallsTerminated = step > 1, ChannelsArchived = step > 2,
            FilesDeleted = step > 3, DeleteAfter = DateTime.UtcNow.AddSeconds(-1)
        };
        var channel = Channel(state.WorkspaceId);
        if (state.ChannelsArchived) channel.ArchivedBySagaId = state.SagaId;
        db.Channels.Add(channel); await new WorkspaceDeletionStateRepository(db).Save(state);
        var id = state.SagaId; var workspace = state.WorkspaceId;
        switch (step)
        {
            case 0: await saga.Handle(new NotifyUsersFailure { SagaId = id, WorkspaceId = workspace, ErrorMessage = "Offline" }, default); break;
            case 1: await saga.Handle(new TerminateCallsFailure { SagaId = id, WorkspaceId = workspace, ErrorMessage = "Offline" }, default); break;
            case 2: await saga.Handle(new ArchiveChannelFailure { SagaId = id, WorkspaceId = workspace, ErrorMessage = "Offline" }, default); break;
            case 3: await saga.Handle(new DeleteFilesFailure { SagaId = id, WorkspaceId = workspace, ErrorMessage = "Offline" }, default); break;
            case 4: await saga.Handle(new DeletionNotificationFailed { SagaId = id, WorkspaceId = workspace, ErrorMessage = "Offline", DeletionSucceeded = true }, default); break;
        }
        Assert.True(state.IsFailed); Assert.False(state.IsCompleted);
        Assert.IsType<DeletionFailureNotification>(client.Published.Last());
        Assert.Equal(step > 2, state.ChannelsArchived);
        Assert.Equal(step > 2, channel.ArchivedBySagaId.HasValue); // No restore.
        await saga.Handle(new DeletionNotificationSent { SagaId = id, WorkspaceId = workspace, DeletionSucceeded = false }, default);
        Assert.True(state.FailureNotificationSent);
        await saga.Retry(id, default);
        Assert.False(state.IsFailed);
        var expected = new[] { typeof(NotifyUsers), typeof(TerminateCalls), typeof(ArchiveChannels), typeof(DeleteFiles), typeof(DeletionSuccessNotification) };
        Assert.Equal(expected[step], client.Published.Last().GetType());
    }

    [Fact]
    public async Task WarningDeadline_IsPersisted_AndPreventsEarlyCallTermination()
    {
        await using var db = Open(); var client = new Client(); var saga = Saga(db, client, 60);
        var start = new InitiateWorkspaceDeletion { WorkspaceId = Guid.NewGuid() };
        await saga.Handle(start, default);
        await saga.Handle(new NotifyUsersSuccess { SagaId = start.SagaId, WorkspaceId = start.WorkspaceId }, default);
        var state = await db.WorkspaceDeletionSagas.SingleAsync();
        Assert.True(state.DeleteAfter > DateTime.UtcNow.AddSeconds(55));
        Assert.DoesNotContain(client.Published, m => m is TerminateCalls);
        await saga.Handle(new TerminateCallsSuccess { SagaId = start.SagaId, WorkspaceId = start.WorkspaceId }, default);
        Assert.False(state.CallsTerminated);
        state.DeleteAfter = DateTime.UtcNow.AddSeconds(-1);
        await new WorkspaceDeletionStateRepository(db).Save(state);
        await saga.Dispatch(start.SagaId, default);
        Assert.IsType<TerminateCalls>(client.Published.Last());
    }

    [Fact]
    public async Task DuplicateAndOutOfOrderMessages_DoNotAdvanceTheSaga()
    {
        await using var db = Open(); var client = new Client(); var saga = Saga(db, client);
        var start = new InitiateWorkspaceDeletion { WorkspaceId = Guid.NewGuid() };
        await saga.Handle(start, default); await saga.Handle(start, default);
        await saga.Handle(new DeleteFilesSuccess { SagaId = start.SagaId, WorkspaceId = start.WorkspaceId }, default);
        Assert.Single(client.Published);
        var message = new NotifyUsersSuccess { SagaId = start.SagaId, WorkspaceId = start.WorkspaceId };
        await saga.Handle(message, default); var count = client.Published.Count;
        await saga.Handle(message, default);
        await saga.Handle(new NotifyUsersFailure { SagaId = start.SagaId, WorkspaceId = start.WorkspaceId, ErrorMessage = "Late" }, default);
        Assert.Equal(count, client.Published.Count);
        Assert.False((await db.WorkspaceDeletionSagas.SingleAsync()).IsFailed);
    }

    [Fact]
    public async Task WrongWorkspaceAndEmptyIds_AreRejected()
    {
        await using var db = Open(); var client = new Client(); var saga = Saga(db, client);
        await Assert.ThrowsAsync<ArgumentException>(() => saga.Handle(new InitiateWorkspaceDeletion { WorkspaceId = Guid.Empty }, default));
        var start = new InitiateWorkspaceDeletion { WorkspaceId = Guid.NewGuid() };
        await saga.Handle(start, default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => saga.Handle(
            new NotifyUsersSuccess { SagaId = start.SagaId, WorkspaceId = Guid.NewGuid() }, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => new ChannelService(db, Microsoft.Extensions.Logging.Abstractions.NullLogger<ChannelService>.Instance).CreateChannelAsync(
            new CreateChannelRequest { ServerId = start.WorkspaceId, Title = "Too late", Type = "Text" }));
    }

    [Fact]
    public async Task StateAndDeadline_SurviveDatabaseReopen()
    {
        var path = Path.Combine(Path.GetTempPath(), $"workspace-{Guid.NewGuid()}.db");
        var options = new DbContextOptionsBuilder<ChannelDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options;
        var id = Guid.NewGuid(); var workspace = Guid.NewGuid();
        try
        {
            await using (var db = new ChannelDbContext(options))
            {
                await db.Database.EnsureCreatedAsync();
                await new WorkspaceDeletionStateRepository(db).Save(new WorkspaceDeletionState
                {
                    SagaId = id, WorkspaceId = workspace, UsersNotified = true, CallsTerminated = true,
                    ChannelsArchived = true, IsFailed = true, ErrorMessage = "File service unavailable",
                    DeleteAfter = DateTime.UtcNow.AddSeconds(60)
                });
            }
            await using (var db = new ChannelDbContext(options))
            {
                var state = await new WorkspaceDeletionStateRepository(db).GetById(id);
                Assert.NotNull(state); Assert.True(state.IsFailed); Assert.True(state.ChannelsArchived);
                Assert.NotNull(state.DeleteAfter); Assert.Equal(workspace, state.WorkspaceId);
                await Saga(db, new Client()).Retry(id, default);
                Assert.False(state.IsFailed); Assert.True(state.ChannelsArchived);
            }
        }
        finally { File.Delete(path); }
    }
}
