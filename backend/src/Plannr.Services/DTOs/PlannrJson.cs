using System.Text.Json;
using System.Text.Json.Serialization;

namespace Plannr.Services.DTOs;

/// <summary>
/// How Plannr's programs write JSON to each other and to the phone:
/// ASP.NET Core's web defaults (camelCase names), plus enums as camelCase
/// names ("webPage", "waiting") rather than numbers. Refit, which the
/// worker sends with, already writes enums that way; without this the API
/// refused every result the worker sent (issue #34). Names also survive
/// reordering an enum, where numbers would silently change meaning.
///
/// Numbers are strict: 500, never "500" (the web defaults accept both). The
/// API description then says "number" only, so the app's generated types do
/// too (issue #46). Groq's answers and web pages' event data, which often
/// write numbers as text, have their own lenient readers and don't use this.
/// </summary>
public static class PlannrJson
{
    /// <summary>Applies Plannr's rules to options that already have the web defaults (ASP.NET Core's).</summary>
    public static void Configure(JsonSerializerOptions options)
    {
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        options.NumberHandling = JsonNumberHandling.Strict;
    }
}
