using ChannelManagement.Api.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Shared.Contracts;

// Stand-ins for the other teams' services. No calls, files or user notifications are real.
var rejectFiles = args.Contains("--reject");
var builder = Host.CreateApplicationBuilder(args.Where(a => a != "--reject").ToArray());
var connection = builder.Configuration["ConnectionStrings:RabbitMq"]
    ?? throw new InvalidOperationException("Set ConnectionStrings__RabbitMq at runtime.");
builder.Services.AddMessageClient(connection);
using var host = builder.Build();
var client = host.Services.GetRequiredService<IMessageClient>();
await client.SubscribeAsync<NotifyUsers>("demo-notify-users", async m =>
    await client.PublishAsync(new NotifyUsersSuccess { SagaId = m.SagaId, WorkspaceId = m.WorkspaceId }));
await client.SubscribeAsync<TerminateCalls>("demo-terminate-calls", async m =>
    await client.PublishAsync(new TerminateCallsSuccess { SagaId = m.SagaId, WorkspaceId = m.WorkspaceId }));
await client.SubscribeAsync<DeleteFiles>("demo-delete-files", async m =>
{
    if (rejectFiles)
        await client.PublishAsync(new DeleteFilesFailure
            { SagaId = m.SagaId, WorkspaceId = m.WorkspaceId, ErrorMessage = "Demo: file deletion is temporarily blocked." });
    else
        await client.PublishAsync(new DeleteFilesSuccess { SagaId = m.SagaId, WorkspaceId = m.WorkspaceId });
});
await client.SubscribeAsync<DeletionSuccessNotification>("demo-deletion-success-notice", async m =>
    await client.PublishAsync(new DeletionNotificationSent
        { SagaId = m.SagaId, WorkspaceId = m.WorkspaceId, DeletionSucceeded = true }));
await client.SubscribeAsync<DeletionFailureNotification>("demo-deletion-failure-notice", async m =>
    await client.PublishAsync(new DeletionNotificationSent
        { SagaId = m.SagaId, WorkspaceId = m.WorkspaceId, DeletionSucceeded = false }));
Console.WriteLine($"DEMO SUBSCRIBED: notification/VOIP/files; file result={(rejectFiles ? "failure" : "success")}");
await host.RunAsync();
