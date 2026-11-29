using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Plannr.Api.Hubs;
using Plannr.Api.Models;
using Plannr.Api.Options;
using Plannr.Api.Services;
using Plannr.Data;
using Plannr.Data.Entities;
using Plannr.Services.Options;

namespace Plannr.Api.Accounts;

public static class AccountServiceCollectionExtensions
{
    private const string PleaseLogIn = "Please log in again.";

    /// <summary>
    /// Accounts (S4): Identity for users and passwords, the two tokens, and
    /// every endpoint needing a login unless it's marked [AllowAnonymous].
    /// Needs AddPlannrData (the users and refresh tokens tables).
    /// </summary>
    public static IServiceCollection AddPlannrAccounts(this IServiceCollection services, IConfiguration configuration)
    {
        // A missing or short signing key stops the server starting.
        var options = configuration.GetValidated<JwtOptions>(JwtOptions.SectionName);
        services.AddSingleton(options);
        services.TryAddSingleton(TimeProvider.System);

        services.AddIdentityCore<PlannrUser>(identity =>
            {
                identity.User.RequireUniqueEmail = true;

                // The email is the user name, so any character an email may have.
                identity.User.AllowedUserNameCharacters = string.Empty;

                // Length, not symbol rules.
                identity.Password.RequiredLength = 8;
                identity.Password.RequireNonAlphanumeric = false;
                identity.Password.RequireUppercase = false;
                identity.Password.RequireLowercase = false;
                identity.Password.RequireDigit = false;

                // Stops password guessing.
                identity.Lockout.MaxFailedAccessAttempts = 5;
                identity.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddEntityFrameworkStores<PlannrDbContext>()
            .AddSignInManager();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(jwt =>
            {
                // Keep "sub" as "sub" rather than .NET's long claim-type name.
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = options.Issuer,
                    ValidAudience = options.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(options.SigningKeyBytes),
                    ClockSkew = TimeSpan.FromSeconds(30),
                };

                jwt.Events = new JwtBearerEvents
                {
                    // A live connection can't send the usual header, so SignalR's client puts the
                    // token in the address; it's only read there for the hub. (The request log
                    // records paths only, so the token never reaches it.)
                    OnMessageReceived = context =>
                    {
                        if (context.Request.Path.StartsWithSegments(UpdatesHub.Path)
                            && context.Request.Query["access_token"] is { Count: > 0 } token)
                        {
                            context.Token = token;
                        }

                        return Task.CompletedTask;
                    },
                    // A missing or bad token answers in the same shape as every other failure.
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        await context.Response.WriteAsJsonAsync(
                            new ApiErrorResponse { Message = PleaseLogIn, Status = StatusCodes.Status401Unauthorized },
                            JsonSerializerOptions.Web,
                            context.HttpContext.RequestAborted);
                    },
                };
            });

        // Closed until opened: an endpoint that doesn't say otherwise needs a logged-in user.
        services.AddAuthorization(auth =>
            auth.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        services.AddScoped<JwtTokenService>();
        return services;
    }
}
