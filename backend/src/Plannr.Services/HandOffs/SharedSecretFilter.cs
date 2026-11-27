using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;

namespace Plannr.Services.HandOffs;

/// <summary>
/// The check behind <see cref="RequireSharedSecretAttribute"/>, used by both
/// programs: lets a request through only if it carries this program's secret
/// in <see cref="SharedSecret.HeaderName"/>. An authorization filter runs
/// before the action; setting <c>context.Result</c> answers the request and
/// the action never runs.
/// </summary>
public sealed class SharedSecretFilter(IHasSharedSecret options, ILogger<SharedSecretFilter> logger)
    : IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var request = context.HttpContext.Request;
        if (SharedSecret.Matches(request.Headers[SharedSecret.HeaderName].ToString(), options.Secret))
        {
            return;
        }

        // The path only: never the presented or expected value.
        logger.LogWarning("Refused {Path}: missing or wrong shared secret.", request.Path);
        context.Result = new UnauthorizedResult();
    }
}
