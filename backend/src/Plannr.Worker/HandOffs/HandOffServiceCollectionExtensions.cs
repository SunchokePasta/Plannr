using Microsoft.Extensions.DependencyInjection.Extensions;
using Plannr.Services.DependencyInjection;
using Plannr.Services.HandOffs;
using Plannr.Services.Options;
using Plannr.Worker.Options;

namespace Plannr.Worker.HandOffs;

public static class HandOffServiceCollectionExtensions
{
    /// <summary>The worker's side of both hand-offs. Needs AddPlannrCapture (the pipeline) registered too.</summary>
    public static IServiceCollection AddPlannrWorkerHandOffs(this IServiceCollection services, IConfiguration configuration)
    {
        // A missing or short secret stops the worker starting.
        var options = configuration.GetValidated<WorkerOptions>(WorkerOptions.SectionName);
        services.AddSingleton(options);
        services.AddSingleton<IHasSharedSecret>(options);

        // "Try": a test may have registered a fake clock already.
        services.TryAddSingleton(TimeProvider.System);

        // One, shared: WakeController and finished jobs nudge it, the job loop waits on it.
        services.AddSingleton<WakeSignal>();
        services.AddHostedService<JobLoop>();

        services.AddPlannrInternalApi(new Uri(options.ApiUrl), options.Secret, TimeSpan.FromSeconds(options.ApiTimeoutSeconds));

        // A new one per job, made in that job's scope.
        services.AddTransient<ICaptureJobProcessor, CaptureJobProcessor>();
        return services;
    }
}
