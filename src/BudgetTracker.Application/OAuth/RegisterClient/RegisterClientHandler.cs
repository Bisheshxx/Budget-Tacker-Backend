using BudgetTracker.Application.Abstractions;
using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.OAuth.RegisterClient;

internal sealed class RegisterClientHandler(IOAuthClientStore clients, TimeProvider clock)
    : ICommandHandler<RegisterClientCommand, Result<OAuthClientRegistration>>
{
    public const int MaxRedirectUris = 10;

    private static readonly string[] SupportedGrantTypes = ["authorization_code", "refresh_token"];
    private static readonly string[] SecretMethods = ["client_secret_post", "client_secret_basic"];

    public ValueTask<Result<OAuthClientRegistration>> Handle(RegisterClientCommand command, CancellationToken cancellationToken)
    {
        var redirects = command.RedirectUris?.Distinct(StringComparer.Ordinal).ToList() ?? [];
        if (redirects.Count is 0 or > MaxRedirectUris)
        {
            return Fail(OAuthErrors.InvalidRedirectUriMetadata($"Register 1 to {MaxRedirectUris} redirect_uris."));
        }

        if (redirects.FirstOrDefault(uri => !OAuthRules.IsAllowedRedirectUri(uri)) is { } bad)
        {
            return Fail(OAuthErrors.InvalidRedirectUriMetadata($"\"{bad}\" is not allowed: use https, or http on a loopback address, without a fragment."));
        }

        var method = string.IsNullOrEmpty(command.TokenEndpointAuthMethod) ? "none" : command.TokenEndpointAuthMethod;
        if (method != "none" && !SecretMethods.Contains(method))
        {
            return Fail(OAuthErrors.InvalidClientMetadata("token_endpoint_auth_method must be none, client_secret_post or client_secret_basic."));
        }

        if (command.GrantTypes is { Count: > 0 } grants && grants.Any(g => !SupportedGrantTypes.Contains(g)))
        {
            return Fail(OAuthErrors.InvalidClientMetadata("Only the authorization_code and refresh_token grant types are supported."));
        }

        if (command.ResponseTypes is { Count: > 0 } responses && responses.Any(r => r != "code"))
        {
            return Fail(OAuthErrors.InvalidClientMetadata("Only the code response type is supported."));
        }

        var name = string.IsNullOrWhiteSpace(command.ClientName) ? null : command.ClientName.Trim();
        if (name is { Length: > 200 })
        {
            return Fail(OAuthErrors.InvalidClientMetadata("client_name is too long."));
        }

        var clientId = SecureTokens.New()[..22];
        var secret = method == "none" ? null : SecureTokens.New();
        var now = clock.GetUtcNow();
        clients.Add(new OAuthClientInfo(clientId, name, redirects, secret is null ? null : SecureTokens.Hash(secret)), now);

        return ValueTask.FromResult<Result<OAuthClientRegistration>>(new OAuthClientRegistration(
            clientId, secret, name, redirects, method, SupportedGrantTypes, ["code"], now.ToUnixTimeSeconds()));
    }

    private static ValueTask<Result<OAuthClientRegistration>> Fail(Error error) => ValueTask.FromResult<Result<OAuthClientRegistration>>(error);
}
