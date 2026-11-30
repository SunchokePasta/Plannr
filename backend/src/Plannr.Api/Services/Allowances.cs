using System.Globalization;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.JsonWebTokens;
using Plannr.Api.Models;
using Plannr.Api.Options;
using Plannr.Data.Options;
using Plannr.Services.Options;

namespace Plannr.Api.Services;

/// <summary>
/// The allowances: ASP.NET's built-in rate limiter, one token bucket per user
/// for each. Sharing (C3) and joining a group with an invite code (R3) each
/// take a token from their own bucket, which refills one at a time.
/// </summary>
public static class Allowances
{
    public const string SharePolicyName = "shares";

    public const string JoinPolicyName = "joins";

    public const string ShareTooManyMessage = "You've shared a lot in a short time. Try again in a minute.";

    public const string JoinTooManyMessage = "You've tried a lot of invite codes. Try again in a few minutes.";

    public static IServiceCollection AddPlannrAllowances(this IServiceCollection services, IConfiguration configuration)
    {
        var captures = configuration.GetValidated<CaptureOptions>(CaptureOptions.SectionName);
        var groups = configuration.GetValidated<GroupOptions>(GroupOptions.SectionName);

        services.AddRateLimiter(limiter =>
        {
            limiter.AddPolicy(SharePolicyName, context => PerUser(context, captures.ShareAllowance, captures.ShareRefillSeconds));
            limiter.AddPolicy(JoinPolicyName, context => PerUser(context, groups.JoinAllowance, groups.JoinRefillSeconds));

            // In the same shape as every other failure, with when to try again.
            limiter.OnRejected = async (rejected, cancellationToken) =>
            {
                var response = rejected.HttpContext.Response;
                response.StatusCode = StatusCodes.Status429TooManyRequests;
                if (rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    response.Headers.RetryAfter = Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                }

                // Which allowance ran out: the endpoint's [EnableRateLimiting] names it.
                var policy = rejected.HttpContext.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName;
                var message = policy == JoinPolicyName ? JoinTooManyMessage : ShareTooManyMessage;

                await response.WriteAsJsonAsync(
                    new ApiErrorResponse { Message = message, Status = StatusCodes.Status429TooManyRequests },
                    JsonSerializerOptions.Web,
                    cancellationToken);
            };
        });

        return services;
    }

    /// <summary>
    /// One bucket per user. Both endpoints need a login, so the user is always
    /// known by here. An empty bucket answers at once rather than holding the request.
    /// </summary>
    private static RateLimitPartition<string> PerUser(HttpContext context, int allowance, int refillSeconds) =>
        RateLimitPartition.GetTokenBucketLimiter(
            context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value ?? string.Empty,
            _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = allowance,
                TokensPerPeriod = 1,
                ReplenishmentPeriod = TimeSpan.FromSeconds(refillSeconds),
                AutoReplenishment = true,
                QueueLimit = 0,
            });
}
