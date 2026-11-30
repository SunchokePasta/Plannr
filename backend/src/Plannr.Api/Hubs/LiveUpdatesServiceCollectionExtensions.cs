using Microsoft.AspNetCore.SignalR;
using Plannr.Api.Notifications;
using Plannr.Services.DependencyInjection;
using Plannr.Services.DTOs;
using Plannr.Services.Options;

namespace Plannr.Api.Hubs;

public static class LiveUpdatesServiceCollectionExtensions
{
    /// <summary>
    /// The live connection (C1) and push notifications (R6): SignalR, who a
    /// connection belongs to, the notifier, the push queue and its sender, and
    /// Expo's client. Expo needs no settings by default ("Expo" section, D68).
    /// </summary>
    public static IServiceCollection AddPlannrLiveUpdates(this IServiceCollection services, IConfiguration configuration)
    {
        // SignalR has its own JSON settings: enums as names, as the API writes them.
        services.AddSignalR().AddJsonProtocol(json => PlannrJson.Configure(json.PayloadSerializerOptions));
        services.AddSingleton<IUserIdProvider, SubUserIdProvider>();

        // One for the whole server: it only holds the hub's context, which is one too.
        services.AddSingleton<INotificationService, SignalRNotificationService>();

        services.AddSingleton<PushQueue>();
        services.AddHostedService<PushSender>();
        services.AddPlannrExpoPush(configuration.GetValidated<ExpoOptions>(ExpoOptions.SectionName));
        return services;
    }
}
