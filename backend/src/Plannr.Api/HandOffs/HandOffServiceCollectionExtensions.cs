using Microsoft.Extensions.DependencyInjection.Extensions;
using Plannr.Api.Options;
using Plannr.Api.Services;
using Plannr.Services.DependencyInjection;
using Plannr.Services.HandOffs;
using Plannr.Services.Interfaces;
using Plannr.Services.Options;
using Plannr.Services.Services;

namespace Plannr.Api.HandOffs;

public static class HandOffServiceCollectionExtensions
{
    /// <summary>
    /// The API's side of both hand-offs. Needs the repositories
    /// (AddPlannrData, M3) and an INotificationService (M4) registered too.
    /// </summary>
    public static IServiceCollection AddPlannrApiHandOffServices(this IServiceCollection services, IConfiguration configuration)
    {
        // A missing or short secret stops the API starting.
        var options = configuration.GetValidated<HandOffOptions>(HandOffOptions.SectionName);
        services.AddSingleton(options);
        services.AddSingleton<IHasSharedSecret>(options);

        // "Try": a test may have registered a fake clock already.
        services.TryAddSingleton(TimeProvider.System);

        // One, shared: the result endpoint nudges it, the announcer waits on it.
        services.AddSingleton<WakeSignal>();
        services.AddHostedService<ResultAnnouncer>();

        services.AddPlannrWorkerWakeApi(new Uri(options.WorkerUrl), options.Secret, TimeSpan.FromSeconds(options.NudgeTimeoutSeconds));

        // A singleton: its nudge carries on in the background after the request that started it has ended.
        services.AddSingleton<IWorkerNudger, WorkerNudger>();
        services.TryAddSingleton<ILinkClassifier, LinkClassifier>();

        // Scoped: it uses the database repository, which is scoped.
        services.AddScoped<CaptureService>();
        return services;
    }
}
