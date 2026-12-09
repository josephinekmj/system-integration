using ChannelManagement.Api.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Shared.Contracts;

// Teaching stand-in only: no files are read, changed or purged.
var builder = Host.CreateApplicationBuilder(args);
var connection = builder.Configuration["ConnectionStrings:RabbitMq"]
    ?? throw new InvalidOperationException("Set ConnectionStrings__RabbitMq at runtime.");
builder.Services.AddMessageClient(connection);
using var host = builder.Build();
var client = host.Services.GetRequiredService<IMessageClient>();
var reject = args.Contains("--reject");
Console.WriteLine($"FILE SERVICE DEMO ONLY: {(reject ? "reject" : "prepare")} mode; no real files changed.");
await client.SubscribeAsync<PrepareWorkspaceFileDeletion>("workspace-files-classroom-demo", async command =>
{
    // Same mode always gives the same response. Repeated commands have no side effects.
    if (reject)
        await client.PublishAsync(new WorkspaceFilesRejected(command.SagaId, command.WorkspaceId,
            "Demonstration: workspace is under retention"));
    else
        await client.PublishAsync(new WorkspaceFilesPrepared(command.SagaId, command.WorkspaceId));
    Console.WriteLine($"Replied to saga {command.SagaId}");
});
await host.RunAsync();
