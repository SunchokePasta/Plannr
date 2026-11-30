using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Plannr.Services.APIs;
using Plannr.Services.Options;
using Plannr.Services.Services;
using Refit;

namespace Plannr.Services.DependencyInjection;

public static class PushServiceCollectionExtensions
{
    /// <summary>Expo's push service (R6.2): the Refit client and <see cref="ExpoPushClient"/>. The API calls it; tests replace IExpoPushApi.</summary>
    public static IServiceCollection AddPlannrExpoPush(this IServiceCollection services, ExpoOptions options)
    {
        services.AddSingleton(options);
        services.TryAddSingleton(TimeProvider.System);

        services
            .AddRefitGeneratedClient<IExpoPushApi>()
            .ConfigureHttpClient(client =>
            {
                client.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/'));
                client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
                if (options.AccessToken.Length > 0)
                {
                    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", options.AccessToken);
                }
            });

        services.AddTransient<ExpoPushClient>();
        return services;
    }
}
