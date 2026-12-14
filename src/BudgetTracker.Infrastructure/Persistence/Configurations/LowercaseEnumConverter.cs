using System.Text;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace BudgetTracker.Infrastructure.Persistence.Configurations;

/// <summary>Stores an enum as the same kebab-case text the API speaks ("admin", "day-of-month"), checked by a constraint.</summary>
internal sealed class LowercaseEnumConverter<TEnum>() : ValueConverter<TEnum, string>(
    value => ToText(value),
    text => Enum.Parse<TEnum>(text.Replace("-", string.Empty, StringComparison.Ordinal), ignoreCase: true))
    where TEnum : struct, Enum
{
    public static string ToText(TEnum value)
    {
        var name = value.ToString();
        var text = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            if (char.IsUpper(name[i]) && i > 0)
            {
                text.Append('-');
            }

            text.Append(char.ToLowerInvariant(name[i]));
        }

        return text.ToString();
    }

    /// <summary>A check-constraint body: <c>column IN ('a', 'b')</c>.</summary>
    public static string CheckIn(string column) =>
        $"{column} IN ({string.Join(", ", Enum.GetValues<TEnum>().Select(v => $"'{ToText(v)}'"))})";
}
