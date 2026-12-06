using System.Text.Json;
using System.Text.Json.Serialization;

namespace BudgetTracker.Api.Http;

/// <summary>One JSON policy for the whole API: camelCase, enums as kebab-case strings ("day-of-month", "admin").</summary>
public static class JsonDefaults
{
    public static void Apply(JsonSerializerOptions options)
    {
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower));
        // Polymorphic bodies (the monthly rule) may send "type" anywhere in the object.
        options.AllowOutOfOrderMetadataProperties = true;
    }
}
