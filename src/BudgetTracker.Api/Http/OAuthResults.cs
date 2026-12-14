using System.Text.Json.Serialization;
using BudgetTracker.Domain.SharedKernel;
using Microsoft.AspNetCore.Mvc;

namespace BudgetTracker.Api.Http;

/// <summary>
/// The RFC 6749 section 5.2 error format for the <c>/oauth/*</c> endpoints (<c>{ error, error_description }</c>),
/// instead of problem+json: OAuth clients such as Claude parse only this. <c>oauth.invalid-grant</c> becomes
/// <c>invalid_grant</c>; <c>invalid_client</c> is a 401, everything else a 400. Responses are never cached.
/// </summary>
public static class OAuthResults
{
    public static string ErrorName(Error error) => error.Code switch
    {
        "validation.failed" => "invalid_request",
        var code when code.StartsWith("oauth.", StringComparison.Ordinal) => code["oauth.".Length..].Replace('-', '_'),
        _ => "server_error",
    };

    public static IActionResult ToOAuthError(this Error error, HttpContext http)
    {
        var name = ErrorName(error);
        var status = name switch
        {
            "invalid_client" => StatusCodes.Status401Unauthorized,
            "server_error" => StatusCodes.Status500InternalServerError,
            _ => StatusCodes.Status400BadRequest,
        };
        if (status == StatusCodes.Status401Unauthorized)
        {
            http.Response.Headers.WWWAuthenticate = "Basic realm=\"oauth\"";
        }

        return NoStore(http, new ObjectResult(new OAuthError(name, error.Detail)) { StatusCode = status });
    }

    /// <summary>Token responses carry credentials: <c>Cache-Control: no-store</c> (RFC 6749 section 5.1).</summary>
    public static IActionResult NoStore(HttpContext http, IActionResult result)
    {
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers.Pragma = "no-cache";
        return result;
    }

    public sealed record OAuthError(
        [property: JsonPropertyName("error")] string Error,
        [property: JsonPropertyName("error_description")] string Description);
}
