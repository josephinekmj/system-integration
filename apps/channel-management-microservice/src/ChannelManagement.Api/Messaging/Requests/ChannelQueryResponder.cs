//Libraries
using Microsoft.EntityFrameworkCore;

//References
using ChannelManagement.Api.Context;
using Microsoft.EntityFrameworkCore.Storage;

namespace ChannelManagement.Api.Messaging.Requests;

public class ChannelQueryResponder(
    IMessageClient client,
    IServiceScopeFactory scopes,
    ILogger<ChannelQueryResponder> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        // RETRY the registration until RabbitMQ is reachable.
        // Without this, an exception here faults the BackgroundService, and .NET's default
        // (BackgroundServiceExceptionBehavior.StopHost) shuts down the WHOLE app - including
        // the HTTP API that doesn't need RabbitMQ at all.
        var delay = TimeSpan.FromSeconds(2);

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await client.RespondAsync<ChannelsAndCategoriesRequest, ChannelsAndCategoriesReply>(
                    HandleAsync, ct);

                logger.LogInformation("ChannelQueryResponder registered");
                return;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Could not register ChannelQueryResponder, retrying in {Delay}", delay);
                await Task.Delay(delay, ct);
                delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, 30)); //2, 4, 8, 16, 30, 30...
            }
        }
    }

    private async Task<ChannelsAndCategoriesReply> HandleAsync(ChannelsAndCategoriesRequest request)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ChannelDbContext>();

            var channels = await db.Channels
                .Where(c => c.serverId == request.ServerId)
                .ToListAsync();
            var categories = channels
                .GroupBy(c => c.categories)
                .Select(g => new CategoryDto(g.Key,
                    g.Select(c => new ChannelDto(c.id, c.title, c.description, c.type, c.visibility)).ToList()))
                .ToList();

            return new ChannelsAndCategoriesReply(request.ServerId, categories);

        }
        catch (Exception ex)
        {
            // Full details stay in OUR logs. EasyNetQ sends the exception message back to the
            // requester, so we replace it with a generic one instead of leaking SQL internals.
            logger.LogError(ex, "Failed to answer ChannelsAndCategoriesRequest for server {ServerId}",
                request.ServerId);
            throw new InvalidOperationException("ChannelManagement could not load channels right now.");
        }
    }
}