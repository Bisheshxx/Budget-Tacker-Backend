using System.Security.Cryptography;
using System.Text;
using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.OAuth;
using Xunit;

namespace BudgetTracker.UnitTests.Application.OAuth;

public class OAuthRulesTests
{
    private const string Mcp = "https://api.example.com/mcp";

    private static string ChallengeFor(string verifier) => SecureTokens.Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    [Theory]
    [InlineData("https://claude.ai/api/mcp/auth_callback")]
    [InlineData("http://localhost:33418/callback")]
    [InlineData("http://127.0.0.1:5000/cb")]
    [InlineData("http://[::1]:8080/cb")]
    public void Https_and_loopback_redirects_may_be_registered(string uri) => Assert.True(OAuthRules.IsAllowedRedirectUri(uri));

    [Theory]
    [InlineData("http://example.com/callback")]
    [InlineData("https://claude.ai/callback#fragment")]
    [InlineData("https://user:pass@claude.ai/callback")]
    [InlineData("javascript:alert(1)")]
    [InlineData("/relative/callback")]
    [InlineData("")]
    public void Other_redirects_are_refused(string uri) => Assert.False(OAuthRules.IsAllowedRedirectUri(uri));

    [Fact]
    public void A_redirect_must_match_exactly() =>
        Assert.False(OAuthRules.RedirectMatches("https://claude.ai/api/mcp/auth_callback", "https://claude.ai/api/mcp/auth_callback/extra"));

    [Fact]
    public void A_loopback_redirect_may_use_another_port() =>
        Assert.True(OAuthRules.RedirectMatches("http://localhost:1111/callback", "http://localhost:2222/callback"));

    [Theory]
    [InlineData("http://localhost:1111/callback", "http://localhost:2222/other")]
    [InlineData("http://localhost:1111/callback", "http://127.0.0.1:1111/callback")]
    [InlineData("https://claude.ai:443/cb", "https://claude.ai:8443/cb")]
    public void Only_the_loopback_port_may_differ(string registered, string requested) =>
        Assert.False(OAuthRules.RedirectMatches(registered, requested));

    [Fact]
    public void The_verifier_must_hash_to_the_challenge()
    {
        var verifier = SecureTokens.New() + SecureTokens.New();
        var challenge = ChallengeFor(verifier);

        Assert.True(OAuthRules.IsValidChallenge(challenge));
        Assert.True(OAuthRules.VerifierMatches(verifier, challenge));
        Assert.False(OAuthRules.VerifierMatches(verifier + "x", challenge));
        Assert.False(OAuthRules.VerifierMatches(null, challenge));
    }

    [Fact]
    public void Verifiers_outside_43_to_128_unreserved_characters_never_match()
    {
        var shortOne = new string('a', 42);
        var withSpace = new string('a', 42) + " ";

        Assert.False(OAuthRules.VerifierMatches(shortOne, ChallengeFor(shortOne)));
        Assert.False(OAuthRules.VerifierMatches(withSpace, ChallengeFor(withSpace)));
    }

    [Theory]
    [InlineData("plain-text-challenge")]
    [InlineData("")]
    [InlineData(null)]
    public void A_challenge_is_43_base64url_characters(string? challenge) => Assert.False(OAuthRules.IsValidChallenge(challenge));

    [Theory]
    [InlineData(null, Mcp)]
    [InlineData("", Mcp)]
    [InlineData(Mcp, Mcp)]
    [InlineData(Mcp + "/", Mcp)]
    [InlineData("https://api.example.com/other", null)]
    public void The_only_resource_is_the_mcp_endpoint(string? requested, string? expected) =>
        Assert.Equal(expected, OAuthRules.ResolveResource(requested, Mcp));

    [Fact]
    public void Redirect_parameters_are_appended_and_encoded()
    {
        var url = AuthorizationResponses.Success("https://claude.ai/cb?x=1", "c0de", "a b&c", "https://api.example.com");

        Assert.Equal("https://claude.ai/cb?x=1&code=c0de&state=a%20b%26c&iss=https%3A%2F%2Fapi.example.com", url);
    }
}
