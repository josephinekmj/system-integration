using ChannelManagement.Api.Services;
using HotChocolate;

namespace ChannelManagement.Api.GraphQL;

// Deliberately expose a client view, not the EF entity's roles or write-rights fields.
public record ChannelView(Guid Id, Guid ServerId, string Title, string Description, string Type);

public class ChannelQuery
{
    public async Task<IEnumerable<ChannelView>> GetChannels([Service] ChannelService service)
        => (await service.GetChannelsAsync()).Select(c =>
            new ChannelView(c.id, c.serverId, c.title, c.description, c.type));

    public async Task<ChannelView?> GetChannel(Guid id, [Service] ChannelService service)
    {
        var c = await service.GetChannelByIdAsync(id);
        return c is null ? null : new ChannelView(c.id, c.serverId, c.title, c.description, c.type);
    }
}
