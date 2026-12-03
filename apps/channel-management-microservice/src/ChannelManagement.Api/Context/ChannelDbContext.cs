using ChannelManagement.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace ChannelManagement.Api.Context;

public class ChannelDbContext : DbContext
{
    public ChannelDbContext(DbContextOptions<ChannelDbContext> options)
        : base(options)
    {
    }

    public DbSet<ChannelManagement.Api.Sagas.WorkspaceArchiveState> WorkspaceArchiveSagas => Set<ChannelManagement.Api.Sagas.WorkspaceArchiveState>();

    public DbSet<ChannelManagement.Api.Sagas.WorkspaceDeletionState> WorkspaceDeletionSagas => Set<ChannelManagement.Api.Sagas.WorkspaceDeletionState>();

    public DbSet<Channels> Channels => Set<Channels>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ChannelManagement.Api.Sagas.WorkspaceArchiveState>()
            .HasIndex(s => s.WorkspaceId).IsUnique();
        modelBuilder.Entity<ChannelManagement.Api.Sagas.WorkspaceDeletionState>()
            .HasIndex(s => s.WorkspaceId).IsUnique();
        // Archive state is a visibility rule shared by REST, GraphQL and RPC.
        modelBuilder.Entity<Channels>().HasQueryFilter(c => c.ArchivedBySagaId == null);
    }
}
