using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ChannelManagement.Api.Context;

// Migration scaffolding must not start JWT, RabbitMQ or background workers.
public class ChannelDbContextFactory : IDesignTimeDbContextFactory<ChannelDbContext>
{
    public ChannelDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Server=localhost;Database=ChannelManagementDB;Integrated Security=True;TrustServerCertificate=True";
        return new ChannelDbContext(new DbContextOptionsBuilder<ChannelDbContext>()
            .UseSqlServer(connection).Options);
    }
}
