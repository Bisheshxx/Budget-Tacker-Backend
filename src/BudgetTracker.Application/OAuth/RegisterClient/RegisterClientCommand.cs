using BudgetTracker.Domain.SharedKernel;
using Mediator;

namespace BudgetTracker.Application.OAuth.RegisterClient;

/// <summary>
/// Dynamic client registration (RFC 7591), open to anyone: a client can do nothing until a signed-in user approves
/// it. Public clients (<c>none</c>, the default) rely on PKCE; <c>client_secret_post</c> / <c>client_secret_basic</c>
/// get a secret, shown once.
/// </summary>
public sealed record RegisterClientCommand(
    IReadOnlyList<string>? RedirectUris,
    string? ClientName,
    string? TokenEndpointAuthMethod,
    IReadOnlyList<string>? GrantTypes,
    IReadOnlyList<string>? ResponseTypes) : ICommand<Result<OAuthClientRegistration>>;
