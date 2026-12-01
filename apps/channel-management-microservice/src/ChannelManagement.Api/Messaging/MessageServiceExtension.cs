using EasyNetQ;

namespace ChannelManagement.Api.Messaging;

public static class MessagingServiceExtensions
{
    public static IServiceCollection AddMessageClient(
        this IServiceCollection services, string connectionString)
    {
        services.AddEasyNetQ(connectionString);
        services.AddSingleton<MessageClient>();

        services.AddSingleton<IMessageClient>(sp => new ResilientMessageClient(
            sp.GetRequiredService<MessageClient>(),
            sp.GetRequiredService<ILogger<ResilientMessageClient>>()
        ));

        return services;
    }
}