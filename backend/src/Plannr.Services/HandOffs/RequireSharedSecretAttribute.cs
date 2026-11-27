using Microsoft.AspNetCore.Mvc;

namespace Plannr.Services.HandOffs;

/// <summary>
/// Refuses (401) any request to the controller or action it's on that
/// doesn't carry the shared secret. The check itself is
/// <see cref="SharedSecretFilter"/>; this attribute has ASP.NET create it
/// through dependency injection for each request, so the filter gets its
/// options and logger in its constructor.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequireSharedSecretAttribute() : TypeFilterAttribute(typeof(SharedSecretFilter));
