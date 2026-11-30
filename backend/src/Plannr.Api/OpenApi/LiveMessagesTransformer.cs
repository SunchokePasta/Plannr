using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using Plannr.Api.Contracts;

namespace Plannr.Api.OpenApi;

/// <summary>
/// Adds the live connection's messages to the API description. No endpoint
/// returns them, so .NET wouldn't list them; listed, the app's types for them
/// are generated like every other shape, with the same drift check (S6).
/// </summary>
internal sealed class LiveMessagesTransformer : IOpenApiDocumentTransformer
{
    public async Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        document.Components ??= new OpenApiComponents();
        document.Components.Schemas ??= new Dictionary<string, IOpenApiSchema>();
        Type[] messages =
        [
            typeof(CaptureFinishedMessage), typeof(PlanCreatedMessage), typeof(PlanAnsweredMessage),
            typeof(PlanGoingChangedMessage), typeof(PlanStatusChangedMessage), typeof(GroupMembersChangedMessage),
        ];
        foreach (var message in messages)
        {
            document.Components.Schemas[message.Name] = await context.GetOrCreateSchemaAsync(message, cancellationToken: cancellationToken);
        }
    }
}
