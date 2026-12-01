using ChannelManagement.Api.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Shared.Contracts;

// Protocol stand-in only; real File Sharing must perform and persist the file deletion.
var reject = args.Contains("--reject");
var builder = Host.CreateApplicationBuilder(args.Where(a => a != "--reject").ToArray());
var connection = builder.Configuration["ConnectionStrings:RabbitMq"]
    ?? throw new InvalidOperationException("Set ConnectionStrings__RabbitMq at runtime.");
builder.Services.AddMessageClient(connection);
using var host = builder.Build();
var client = host.Services.GetRequiredService<IMessageClient>();
await client.SubscribeAsync<DeleteWorkspaceFiles>("workspace-files-classroom-demo", async command =>
{
    if (reject)
        await client.PublishAsync(new WorkspaceFilesDeletionFailed(command.SagaId, command.WorkspaceId,
            "Demonstration: workspace is under retention"));
    else
        await client.PublishAsync(new WorkspaceFilesDeleted(command.SagaId, command.WorkspaceId));
    Console.WriteLine($"Replied to saga {command.SagaId}");
});
Console.WriteLine($"DEMO SUBSCRIBED: {(reject ? "failure" : "success")}; no real files are stored or deleted.");
await host.RunAsync();
