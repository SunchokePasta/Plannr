using System.Globalization;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.JsonWebTokens;
using Plannr.Api.Models;
using Plannr.Api.Options;
using Plannr.Services.Options;

namespace Plannr.Api.Services;

/// <summary>
/// The share allowance (C3): ASP.NET's built-in rate limiter, one token
/// bucket per user. Each share takes a token; the bucket refills one at a time.
/// </summary>
public static class ShareAllowance
{
    public const string PolicyName = "shares";

    public const string TooManyMessage = "You've shared a lot in a short time. Try again in a minute.";

    public static IServiceCollection AddPlannrShareAllowance(this IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetValidated<CaptureOptions>(CaptureOptions.SectionName);

        services.AddRateLimiter(limiter =>
        {
            // One bucket per user. Sharing needs a login, so the user is always known by here.
            limiter.AddPolicy(PolicyName, context => RateLimitPartition.GetTokenBucketLimiter(
                context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value ?? string.Empty,
                _ => new TokenBucketRateLimiterOptions
                {
                    TokenLimit = options.ShareAllowance,
                    TokensPerPeriod = 1,
                    ReplenishmentPeriod = TimeSpan.FromSeconds(options.ShareRefillSeconds),
                    AutoReplenishment = true,

                    // An empty bucket answers at once rather than holding the request.
                    QueueLimit = 0,
                }));

            // In the same shape as every other failure, with when to try again.
            limiter.OnRejected = async (rejected, cancellationToken) =>
            {
                var response = rejected.HttpContext.Response;
                response.StatusCode = StatusCodes.Status429TooManyRequests;
                if (rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    response.Headers.RetryAfter = Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                }

                await response.WriteAsJsonAsync(
                    new ApiErrorResponse { Message = TooManyMessage, Status = StatusCodes.Status429TooManyRequests },
                    JsonSerializerOptions.Web,
                    cancellationToken);
            };
        });

        return services;
    }
}
