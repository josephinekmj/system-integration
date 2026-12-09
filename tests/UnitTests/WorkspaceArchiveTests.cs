using ChannelManagement.Api.Context;
using ChannelManagement.Api.Models;
using ChannelManagement.Api.Sagas;
using Microsoft.EntityFrameworkCore;
using Shared.Contracts;

namespace UnitTests;

public class WorkspaceArchiveTests
{
    private static ChannelDbContext Open(string name) => new(
        new DbContextOptionsBuilder<ChannelDbContext>().UseInMemoryDatabase(name).Options);

    private static Channels Channel(Guid workspace, Guid? archive = null) => new()
    {
        id = Guid.NewGuid(), serverId = workspace, title = "General", type = "Text",
        categories = "General", userroles = "Member", writerights = "Member",
        description = "Example", visibility = true, ArchivedBySagaId = archive
    };

    [Fact]
    public async Task Success_PreservesArchive_AndSurvivesNewContext()
    {
        var name = Guid.NewGuid().ToString();
        var workspace = Guid.NewGuid(); var id = Guid.NewGuid();
        await using (var db = Open(name))
        {
            db.Channels.Add(Channel(workspace)); await db.SaveChangesAsync();
            await new WorkspaceArchiveSaga(db).Start(new(id, workspace), default);
            Assert.Empty(await db.Channels.ToListAsync());
        }
        await using (var db = Open(name))
        {
            await new WorkspaceArchiveSaga(db).Prepared(new(id, workspace), default);
            Assert.Equal(ArchiveStatus.Completed, (await db.WorkspaceArchiveSagas.SingleAsync()).Status);
            Assert.Empty(await db.Channels.ToListAsync());
            Assert.Equal(id, (await db.Channels.IgnoreQueryFilters().SingleAsync()).ArchivedBySagaId);
        }
    }

    [Fact]
    public async Task Rejection_RestoresOnlyThisSagasChannels_AndIsIdempotent()
    {
        await using var db = Open(Guid.NewGuid().ToString());
        var workspace = Guid.NewGuid(); var id = Guid.NewGuid(); var earlier = Guid.NewGuid();
        db.Channels.AddRange(Channel(workspace), Channel(workspace, earlier), Channel(Guid.NewGuid()));
        await db.SaveChangesAsync();
        var saga = new WorkspaceArchiveSaga(db);
        await saga.Start(new(id, workspace), default);
        await saga.Rejected(new(id, workspace, "Workspace is under retention"), default);
        await saga.Rejected(new(id, workspace, "Workspace is under retention"), default);
        Assert.Equal(2, await db.Channels.CountAsync());
        Assert.Equal(1, await db.Channels.IgnoreQueryFilters().CountAsync(c => c.ArchivedBySagaId == earlier));
        Assert.Equal(ArchiveStatus.Compensated, (await db.WorkspaceArchiveSagas.SingleAsync()).Status);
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
        await Assert.ThrowsAsync<InvalidOperationException>(() => saga.Prepared(new(command.SagaId, Guid.NewGuid()), default));
    }

    [Fact]
    public async Task ConflictingOutcome_DoesNotUndoCompletedSaga()
    {
        await using var db = Open(Guid.NewGuid().ToString()); var saga = new WorkspaceArchiveSaga(db);
        var command = new ArchiveWorkspace(Guid.NewGuid(), Guid.NewGuid());
        await saga.Start(command, default); await saga.Prepared(new(command.SagaId, command.WorkspaceId), default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => saga.Rejected(new(command.SagaId, command.WorkspaceId, "Late rejection"), default));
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
    public async Task RelationalStateAndArchive_PersistOnDisk_AndCompensateAfterReopen()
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
                Assert.Equal(ArchiveStatus.WaitingForFiles, (await db.WorkspaceArchiveSagas.SingleAsync()).Status);
                await new WorkspaceArchiveSaga(db).Rejected(new(id, workspace, "Retention"), default);
            }
            await using (var db = new ChannelDbContext(options))
            {
                Assert.Single(await db.Channels.ToListAsync());
                Assert.Equal(ArchiveStatus.Compensated, (await db.WorkspaceArchiveSagas.SingleAsync()).Status);
            }
        }
        finally { File.Delete(path); }
    }
}
