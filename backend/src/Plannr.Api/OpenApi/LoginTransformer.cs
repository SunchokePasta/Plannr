using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using Plannr.Api.Models;

namespace Plannr.Api.OpenApi;

/// <summary>
/// Adds what .NET can't see when it writes the API description (S6): how
/// logging in works, and which endpoints need it. "Closed unless
/// [AllowAnonymous]" is a rule checked while requests run, not a label on
/// each endpoint, so it's added here. One class, called at both levels of the
/// document: once for the whole document, then once per endpoint.
/// </summary>
internal sealed class LoginTransformer : IOpenApiDocumentTransformer, IOpenApiOperationTransformer
{
    public const string SchemeName = "Bearer";

    /// <summary>Once, for the whole document: define the login, and drop this machine's address so the saved copy is the same everywhere.</summary>
    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        document.Servers = [];
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[SchemeName] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "The access token from /api/v1/auth: sign up, log in or refresh.",
        };
        return Task.CompletedTask;
    }

    /// <summary>Once per endpoint: unless it's [AllowAnonymous], it needs the login and can answer 401.</summary>
    public async Task TransformAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        if (context.Description.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any())
        {
            return;
        }

        operation.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(SchemeName, context.Document)] = [] }];
        operation.Responses ??= new OpenApiResponses();
        operation.Responses["401"] = new OpenApiResponse
        {
            Description = "Not logged in, or the login has run out.",
            Content = new Dictionary<string, OpenApiMediaType>
            {
                ["application/json"] = new() { Schema = await context.GetOrCreateSchemaAsync(typeof(ApiErrorResponse), cancellationToken: cancellationToken) },
            },
        };
    }
}
