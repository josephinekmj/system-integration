using ChannelManagement.Api.Context;
using ChannelManagement.Api.Models;
using ChannelManagement.Api.Sagas;
using ChannelManagement.Api.Services;
using Microsoft.EntityFrameworkCore;
using Shared.Contracts;

namespace UnitTests;

public class WorkspaceArchiveTests
{
    private static ChannelDbContext Open(string name) => new(
        new DbContextOptionsBuilder<ChannelDbContext>().UseInMemoryDatabase(name).Options);
    private static Channels Channel(Guid workspace) => new()
    {
        id = Guid.NewGuid(), serverId = workspace, title = "General", type = "Text",
        categories = "General", userroles = "Member", writerights = "Member",
        description = "Example", visibility = true
    };

    [Fact]
    public async Task Success_DeletesChannels_AndDuplicateSuccessDoesNothing()
    {
        await using var db = Open(Guid.NewGuid().ToString());
        var workspace = Guid.NewGuid(); var id = Guid.NewGuid();
        db.Channels.AddRange(Channel(workspace), Channel(Guid.NewGuid()));
        await db.SaveChangesAsync();
        var saga = new WorkspaceArchiveSaga(db);
        await saga.Start(new(id, workspace), default);
        Assert.Single(await db.Channels.ToListAsync());
        await saga.FilesDeleted(new(id, workspace), default);
        await saga.FilesDeleted(new(id, workspace), default);
        Assert.False(await db.Channels.IgnoreQueryFilters().AnyAsync(c => c.serverId == workspace));
        Assert.Single(await db.Channels.ToListAsync()); // Other workspace unaffected.
        Assert.Equal(ArchiveStatus.Completed, (await db.WorkspaceArchiveSagas.SingleAsync()).Status);
    }

    [Fact]
    public async Task Failure_DoesNotRestoreChannels_AndRetryCanComplete()
    {
        await using var db = Open(Guid.NewGuid().ToString());
        var workspace = Guid.NewGuid(); var id = Guid.NewGuid();
        db.Channels.Add(Channel(workspace)); await db.SaveChangesAsync();
        var saga = new WorkspaceArchiveSaga(db);
        await saga.Start(new(id, workspace), default);
        await saga.FilesFailed(new(id, workspace, "Retention"), default);
        await saga.FilesFailed(new(id, workspace, "Retention"), default);
        Assert.Empty(await db.Channels.ToListAsync());
        Assert.Single(await db.Channels.IgnoreQueryFilters().ToListAsync());
        var state = await db.WorkspaceArchiveSagas.SingleAsync();
        Assert.Equal(ArchiveStatus.NeedsAttention, state.Status);
        Assert.Null(state.FinishedAt);
        Assert.Equal("Retention", state.FailureReason);
        await saga.Retry(new(id), default);
        Assert.Equal(ArchiveStatus.WaitingForFiles, state.Status);
        Assert.Null(state.LastDispatchedAt);
        await saga.FilesDeleted(new(id, workspace), default);
        Assert.Empty(await db.Channels.IgnoreQueryFilters().ToListAsync());
        Assert.Equal(ArchiveStatus.Completed, state.Status);
    }

    [Fact]
    public async Task DuplicateStart_UsesSamePersistedState()
    {
        await using var db = Open(Guid.NewGuid().ToString());
        var saga = new WorkspaceArchiveSaga(db); var command = new ArchiveWorkspace(Guid.NewGuid(), Guid.NewGuid());
        await saga.Start(command, default); await saga.Start(command, default);
        Assert.Equal(1, await db.WorkspaceArchiveSagas.CountAsync());
    }

    [Fact]
    public async Task MismatchedWorkspace_IsRejected()
    {
        await using var db = Open(Guid.NewGuid().ToString()); var saga = new WorkspaceArchiveSaga(db);
        var command = new ArchiveWorkspace(Guid.NewGuid(), Guid.NewGuid());
        await saga.Start(command, default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => saga.FilesDeleted(new(command.SagaId, Guid.NewGuid()), default));
    }

    [Fact]
    public async Task LateFailure_DoesNotUndoCompletedDeletion()
    {
        await using var db = Open(Guid.NewGuid().ToString()); var saga = new WorkspaceArchiveSaga(db);
        var command = new ArchiveWorkspace(Guid.NewGuid(), Guid.NewGuid());
        await saga.Start(command, default);
        await saga.FilesDeleted(new(command.SagaId, command.WorkspaceId), default);
        await saga.FilesFailed(new(command.SagaId, command.WorkspaceId, "Late failure"), default);
        await saga.Retry(new(command.SagaId), default);
        Assert.Equal(ArchiveStatus.Completed, (await db.WorkspaceArchiveSagas.SingleAsync()).Status);
    }

    [Fact]
    public async Task EmptyIdentifiers_AreRejectedWithoutState()
    {
        await using var db = Open(Guid.NewGuid().ToString());
        await Assert.ThrowsAsync<ArgumentException>(() => new WorkspaceArchiveSaga(db).Start(new(Guid.Empty, Guid.NewGuid()), default));
        Assert.Empty(await db.WorkspaceArchiveSagas.ToListAsync());
    }

    [Fact]
    public async Task RelationalState_PersistsFailureAndRetry_AcrossReopen()
    {
        var path = Path.Combine(Path.GetTempPath(), $"bizcord-{Guid.NewGuid()}.db");
        var options = new DbContextOptionsBuilder<ChannelDbContext>().UseSqlite($"Data Source={path};Pooling=False").Options;
        var workspace = Guid.NewGuid(); var id = Guid.NewGuid();
        try
        {
            await using (var db = new ChannelDbContext(options))
            {
                await db.Database.EnsureCreatedAsync();
                db.Channels.Add(Channel(workspace)); await db.SaveChangesAsync();
                await new WorkspaceArchiveSaga(db).Start(new(id, workspace), default);
            }
            await using (var db = new ChannelDbContext(options))
            {
                Assert.Empty(await db.Channels.ToListAsync());
                await new WorkspaceArchiveSaga(db).FilesFailed(new(id, workspace, "Retention"), default);
            }
            await using (var db = new ChannelDbContext(options))
            {
                Assert.Empty(await db.Channels.ToListAsync());
                Assert.Equal(ArchiveStatus.NeedsAttention, (await db.WorkspaceArchiveSagas.SingleAsync()).Status);
                var saga = new WorkspaceArchiveSaga(db);
                await saga.Retry(new(id), default);
                await saga.FilesDeleted(new(id, workspace), default);
            }
            await using (var db = new ChannelDbContext(options))
            {
                Assert.Empty(await db.Channels.IgnoreQueryFilters().ToListAsync());
                Assert.Equal(ArchiveStatus.Completed, (await db.WorkspaceArchiveSagas.SingleAsync()).Status);
            }
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task CannotCreateChannel_AfterWorkspaceDeletionWasAccepted()
    {
        await using var db = Open(Guid.NewGuid().ToString());
        var workspace = Guid.NewGuid();
        await new WorkspaceArchiveSaga(db).Start(new(Guid.NewGuid(), workspace), default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new ChannelService(db).CreateChannelAsync(
            new CreateChannelRequest { ServerId = workspace, Title = "Too late", Type = "Text" }));
    }
}
