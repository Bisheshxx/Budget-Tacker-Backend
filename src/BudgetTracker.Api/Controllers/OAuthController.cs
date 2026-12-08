using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Serialization;
using BudgetTracker.Api.Http;
using BudgetTracker.Application.Auth;
using BudgetTracker.Application.OAuth;
using BudgetTracker.Application.OAuth.ExchangeAuthorizationCode;
using BudgetTracker.Application.OAuth.GetAuthorization;
using BudgetTracker.Application.OAuth.RefreshAccessToken;
using BudgetTracker.Application.OAuth.RegisterClient;
using BudgetTracker.Domain.SharedKernel;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BudgetTracker.Api.Controllers;

/// <summary>
/// The OAuth 2.1 authorization server for the MCP endpoint (docs/endpoints.md section 15). Outside <c>/v1</c> and in
/// the RFC 6749 error format, because OAuth clients expect exactly that. The user signs in and approves on the
/// frontend's consent page (<see cref="OAuthConsentController"/>); this API never renders a page or sets a cookie.
/// </summary>
[Route("oauth")]
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.Auth)]
public sealed class OAuthController(ISender sender, IOAuthServer server) : ApiControllerBase(sender)
{
    public sealed record RegistrationRequest(
        [property: JsonPropertyName("redirect_uris")] IReadOnlyList<string>? RedirectUris,
        [property: JsonPropertyName("client_name")] string? ClientName,
        [property: JsonPropertyName("token_endpoint_auth_method")] string? TokenEndpointAuthMethod,
        [property: JsonPropertyName("grant_types")] IReadOnlyList<string>? GrantTypes,
        [property: JsonPropertyName("response_types")] IReadOnlyList<string>? ResponseTypes);

    public sealed record RegistrationResponse(
        [property: JsonPropertyName("client_id")] string ClientId,
        [property: JsonPropertyName("client_secret"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ClientSecret,
        [property: JsonPropertyName("client_secret_expires_at"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? ClientSecretExpiresAt,
        [property: JsonPropertyName("client_id_issued_at")] long ClientIdIssuedAt,
        [property: JsonPropertyName("client_name"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ClientName,
        [property: JsonPropertyName("redirect_uris")] IReadOnlyList<string> RedirectUris,
        [property: JsonPropertyName("token_endpoint_auth_method")] string TokenEndpointAuthMethod,
        [property: JsonPropertyName("grant_types")] IReadOnlyList<string> GrantTypes,
        [property: JsonPropertyName("response_types")] IReadOnlyList<string> ResponseTypes);

    public sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("token_type")] string TokenType,
        [property: JsonPropertyName("expires_in")] int ExpiresIn,
        [property: JsonPropertyName("refresh_token")] string RefreshToken);

    /// <summary>Dynamic client registration (RFC 7591). Claude registers itself here the first time it connects.</summary>
    [HttpPost("register")]
    [ProducesResponseType<RegistrationResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Register(RegistrationRequest request, CancellationToken ct)
    {
        var result = await Sender.Send(
            new RegisterClientCommand(request.RedirectUris, request.ClientName, request.TokenEndpointAuthMethod, request.GrantTypes, request.ResponseTypes),
            ct);
        if (result.IsFailure)
        {
            return result.Error.ToOAuthError(HttpContext);
        }

        var c = result.Value;
        return OAuthResults.NoStore(HttpContext, StatusCode(StatusCodes.Status201Created, new RegistrationResponse(
            c.ClientId,
            c.ClientSecret,
            c.ClientSecret is null ? null : 0,
            c.ClientIdIssuedAt,
            c.ClientName,
            c.RedirectUris,
            c.TokenEndpointAuthMethod,
            c.GrantTypes,
            c.ResponseTypes)));
    }

    /// <summary>
    /// Start of the authorization code flow. A valid request is sent on to the frontend's consent page with the same
    /// parameters. A bad client or redirect URI is answered here (never redirected); other errors go back to the client.
    /// </summary>
    [HttpGet("authorize")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    public async Task<IActionResult> Authorize(
        [FromQuery(Name = "response_type")] string? responseType,
        [FromQuery(Name = "client_id")] string? clientId,
        [FromQuery(Name = "redirect_uri")] string? redirectUri,
        [FromQuery(Name = "code_challenge")] string? codeChallenge,
        [FromQuery(Name = "code_challenge_method")] string? codeChallengeMethod,
        [FromQuery(Name = "state")] string? state,
        [FromQuery(Name = "scope")] string? scope,
        [FromQuery(Name = "resource")] string? resource,
        CancellationToken ct)
    {
        var request = new AuthorizationRequest(responseType, clientId, redirectUri, codeChallenge, codeChallengeMethod, state, scope, resource);
        var result = await Sender.Send(new GetAuthorizationQuery(request), ct);
        if (!result.IsFailure)
        {
            return Redirect(server.ConsentPageUrl + Request.QueryString.Value);
        }

        return OAuthErrors.IsRedirectable(result.Error)
            ? Redirect(AuthorizationResponses.Failure(redirectUri!, OAuthResults.ErrorName(result.Error), result.Error.Detail, state, server.Issuer))
            : result.Error.ToOAuthError(HttpContext);
    }

    /// <summary>The token endpoint: <c>authorization_code</c> (with PKCE) and <c>refresh_token</c>. Form-encoded, per RFC 6749.</summary>
    [HttpPost("token")]
    [Consumes("application/x-www-form-urlencoded")]
    [ProducesResponseType<TokenResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Token(
        [FromForm(Name = "grant_type")] string? grantType,
        [FromForm(Name = "client_id")] string? clientId,
        [FromForm(Name = "client_secret")] string? clientSecret,
        [FromForm(Name = "code")] string? code,
        [FromForm(Name = "redirect_uri")] string? redirectUri,
        [FromForm(Name = "code_verifier")] string? codeVerifier,
        [FromForm(Name = "refresh_token")] string? refreshToken,
        [FromForm(Name = "resource")] string? resource,
        CancellationToken ct)
    {
        // client_secret_basic: the credentials come in the Authorization header instead of the form.
        if (BasicCredentials() is { } basic)
        {
            (clientId, clientSecret) = basic;
        }

        Result<AuthTokensResponse> result = grantType switch
        {
            "authorization_code" => await Sender.Send(
                new ExchangeAuthorizationCodeCommand(clientId, clientSecret, code, redirectUri, codeVerifier, resource), ct),
            "refresh_token" => await Sender.Send(new RefreshAccessTokenCommand(clientId, clientSecret, refreshToken), ct),
            _ => OAuthErrors.UnsupportedGrantType,
        };

        return result.IsFailure
            ? result.Error.ToOAuthError(HttpContext)
            : OAuthResults.NoStore(HttpContext, Ok(new TokenResponse(result.Value.AccessToken, "Bearer", result.Value.ExpiresIn, result.Value.RefreshToken)));
    }

    private (string Id, string Secret)? BasicCredentials()
    {
        if (!AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var header)
            || !string.Equals(header.Scheme, "Basic", StringComparison.OrdinalIgnoreCase)
            || header.Parameter is null)
        {
            return null;
        }

        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(header.Parameter));
            var colon = decoded.IndexOf(':', StringComparison.Ordinal);
            return colon < 0 ? null : (Uri.UnescapeDataString(decoded[..colon]), Uri.UnescapeDataString(decoded[(colon + 1)..]));
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
