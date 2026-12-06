using System.Buffers.Text;
using System.Text.Json;
using BudgetTracker.Domain.SharedKernel;

namespace BudgetTracker.Application.Abstractions;

/// <summary>One page of a keyset-paginated list. <c>NextCursor</c> is opaque to the client and null on the last page.</summary>
public sealed record Page<T>(IReadOnlyList<T> Items, string? NextCursor);

/// <summary>Shared paging and list limits (docs/endpoints.md section 1).</summary>
public static class Paging
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 200;

    /// <summary>Unpaged lists stop here; asking for more is <c>request.range-too-large</c>.</summary>
    public const int MaxUnpagedRows = 5000;

    public static Error InvalidCursor { get; } =
        Error.Validation("request.invalid-cursor", "That page link is no longer valid. Start from the first page.");

    public static Error RangeTooLarge { get; } =
        Error.Validation("request.range-too-large", "That range has too many entries. Choose a shorter range.");

    /// <summary>Encodes a keyset position as opaque base64url JSON.</summary>
    public static string Encode<T>(T position) =>
        Base64Url.EncodeToString(JsonSerializer.SerializeToUtf8Bytes(position));

    public static bool TryDecode<T>(string? cursor, out T? position)
    {
        position = default;
        if (string.IsNullOrEmpty(cursor))
        {
            return true;
        }

        try
        {
            position = JsonSerializer.Deserialize<T>(Base64Url.DecodeFromChars(cursor));
            return position is not null;
        }
        catch (Exception ex) when (ex is FormatException or JsonException or ArgumentException)
        {
            return false;
        }
    }
}
