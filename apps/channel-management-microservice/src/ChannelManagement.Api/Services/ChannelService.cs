using ChannelManagement.Api.Context;
using ChannelManagement.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace ChannelManagement.Api.Services;

public class ChannelService
{
    private readonly ChannelDbContext _context;
    private readonly ILogger<ChannelService> _logger;

    public ChannelService(ChannelDbContext context, ILogger<ChannelService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task<List<Channels>> GetChannelsAsync()
    {
        return await _context.Channels
            .AsNoTracking()
            .ToListAsync();
    }

    public async Task<Channels?> GetChannelByIdAsync(Guid id)
    {
        return await _context.Channels
            .AsNoTracking()
            .FirstOrDefaultAsync(channel => channel.id == id);
    }

    public async Task<Channels> CreateChannelAsync(CreateChannelRequest request)
    {
        if (await _context.WorkspaceDeletionSagas.AnyAsync(s => s.WorkspaceId == request.ServerId)
            || await _context.WorkspaceArchiveSagas.AnyAsync(s => s.WorkspaceId == request.ServerId))
            throw new InvalidOperationException("Workspace deletion has already been accepted.");
        var channel = new Channels
        {
            id = Guid.NewGuid(),
            serverId = request.ServerId,
            title = request.Title.Trim(),
            type = request.Type,
            categories = request.Categories,
            userroles = request.UserRoles,
            visibility = request.Visibility,
            writerights = request.WriteRights,
            description = request.Description
        };

        _context.Channels.Add(channel);
        await _context.SaveChangesAsync();
        _logger.LogInformation("Kanal {ChannelId} oprettet i workspace {WorkspaceId}",
            channel.id, channel.serverId);

        return channel;
    }

    public async Task<bool> UpdateChannelAsync(Guid id, UpdateChannelRequest request)
    {
        var channel = await _context.Channels
            .FirstOrDefaultAsync(channel => channel.id == id);

        if (channel is null)
        {
            return false;
        }

        channel.title = request.Title.Trim();
        channel.type = request.Type;
        channel.categories = request.Categories;
        channel.userroles = request.UserRoles;
        channel.visibility = request.Visibility;
        channel.writerights = request.WriteRights;
        channel.description = request.Description;

        await _context.SaveChangesAsync();
        _logger.LogInformation("Kanal {ChannelId} opdateret i workspace {WorkspaceId}",
            channel.id, channel.serverId);

        return true;
    }

    public async Task<bool> DeleteChannelAsync(Guid id)
    {
        var channel = await _context.Channels
            .FirstOrDefaultAsync(channel => channel.id == id);

        if (channel is null)
        {
            return false;
        }

        _context.Channels.Remove(channel);
        await _context.SaveChangesAsync();
        _logger.LogInformation("Kanal {ChannelId} slettet fra workspace {WorkspaceId}",
            channel.id, channel.serverId);

        return true;
    }

}