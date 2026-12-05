using System.Text.Json;
using System.Text.Json.Serialization;

namespace BudgetTracker.Api.Http;

/// <summary>One JSON policy for the whole API: camelCase, enums as camelCase strings.</summary>
public static class JsonDefaults
{
    public static void Apply(JsonSerializerOptions options)
    {
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    }
}
