using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plannr.Data.Options;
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
        return services;
    }
}
