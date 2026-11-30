using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Plannr.Api.OpenApi;

/// <summary>
/// Copies a request's checks into the API description. Our requests are
/// records, whose checks ([StringLength], [Range] ...) sit on the record's
/// parameters, and .NET's generator only reads them from properties; without
/// this, the description would say nothing about the limits the server enforces.
/// </summary>
internal sealed class RequestRulesTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        var parameter = context.JsonPropertyInfo?.AssociatedParameter?.AttributeProvider;
        if (parameter is null)
        {
            return Task.CompletedTask;
        }

        foreach (var rule in parameter.GetCustomAttributes(typeof(ValidationAttribute), inherit: true))
        {
            switch (rule)
            {
                case StringLengthAttribute length:
                    schema.MaxLength = length.MaximumLength;
                    if (length.MinimumLength > 0)
                    {
                        schema.MinLength = length.MinimumLength;
                    }

                    break;
                case RangeAttribute range:
                    schema.Minimum = Convert.ToString(range.Minimum, CultureInfo.InvariantCulture);
                    schema.Maximum = Convert.ToString(range.Maximum, CultureInfo.InvariantCulture);
                    break;
                case RegularExpressionAttribute pattern:
                    schema.Pattern = pattern.Pattern;
                    break;
                case EmailAddressAttribute:
                    schema.Format = "email";
                    break;
            }
        }

        return Task.CompletedTask;
    }
}
