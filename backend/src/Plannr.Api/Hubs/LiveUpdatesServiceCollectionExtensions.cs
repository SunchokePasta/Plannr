using Microsoft.AspNetCore.SignalR;
using Plannr.Api.Notifications;
using Plannr.Services.DTOs;

namespace Plannr.Api.Hubs;

public static class LiveUpdatesServiceCollectionExtensions
{
    /// <summary>The live connection (C1): SignalR, who a connection belongs to, and the notifier the announcer calls.</summary>
    public static IServiceCollection AddPlannrLiveUpdates(this IServiceCollection services)
    {
        // SignalR has its own JSON settings: enums as names, as the API writes them.
        services.AddSignalR().AddJsonProtocol(json => PlannrJson.Configure(json.PayloadSerializerOptions));
        services.AddSingleton<IUserIdProvider, SubUserIdProvider>();

        // One for the whole server: it only holds the hub's context, which is one too.
        services.AddSingleton<INotificationService, SignalRNotificationService>();
        return services;
    }
}
