using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Plannr.Data.Options;
using Plannr.Data.Repositories;
using Plannr.Services.Options;

namespace Plannr.Data.DependencyInjection;

public static class DataServiceCollectionExtensions
{
    /// <summary>Everything that touches MySQL. The server's Program.cs calls it, and so do the tests.</summary>
    public static IServiceCollection AddPlannrData(this IServiceCollection services, IConfiguration configuration)
    {
        // A missing connection string stops the server starting.
        var options = configuration.GetValidated<DatabaseOptions>(DatabaseOptions.SectionName);

        // Fixed rather than ServerVersion.AutoDetect, which connects to find out: starting up never needs the database.
        var mySqlVersion = new MySqlServerVersion(Version.Parse(options.MySqlVersion));
        services.AddDbContext<PlannrDbContext>(db => db.UseMySql(options.ConnectionString, mySqlVersion));

        // "Try": a test may have registered a fake clock already.
        services.TryAddSingleton(TimeProvider.System);

        // Scoped, like the database class they share: one per request.
        services.AddScoped<ICardRepository, CardRepository>();
        services.AddScoped<ICaptureRepository, CaptureRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddScoped<IGroupRepository, GroupRepository>();
        services.AddScoped<IPlanRepository, PlanRepository>();
        services.AddScoped<IDeviceTokenRepository, DeviceTokenRepository>();

        // A member cap outside its range stops the server starting.
        services.AddSingleton(configuration.GetValidated<GroupOptions>(GroupOptions.SectionName));
        services.AddSingleton(configuration.GetValidated<PushOptions>(PushOptions.SectionName));
        return services;
    }
}
