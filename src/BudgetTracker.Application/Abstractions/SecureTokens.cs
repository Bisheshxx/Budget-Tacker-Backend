using System.Security.Cryptography;
using System.Text;

namespace BudgetTracker.Application.Abstractions;

/// <summary>Random bearer secrets (invite links, refresh tokens) and the hash that is the only thing stored.</summary>
public static class SecureTokens
{
    /// <summary>256 random bits, base64url (URL-safe, no padding).</summary>
    public static string New() => Base64Url(RandomNumberGenerator.GetBytes(32));

    /// <summary>SHA-256, lowercase hex. A high-entropy secret needs no salt or slow hash.</summary>
    public static string Hash(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public static string Base64Url(ReadOnlySpan<byte> bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
