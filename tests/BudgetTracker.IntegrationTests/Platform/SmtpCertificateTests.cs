using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using BudgetTracker.Infrastructure.Email;
using Xunit;

namespace BudgetTracker.IntegrationTests.Platform;

/// <summary>The Gmail connection accepts an undetermined revocation status and nothing else.</summary>
public sealed class SmtpCertificateTests
{
    [Fact]
    public void A_valid_certificate_is_accepted() =>
        Assert.True(SmtpEmailSender.AcceptCertificate(this, null, null, SslPolicyErrors.None));

    [Theory]
    [InlineData(SslPolicyErrors.RemoteCertificateNameMismatch)]
    [InlineData(SslPolicyErrors.RemoteCertificateNotAvailable)]
    [InlineData(SslPolicyErrors.RemoteCertificateChainErrors | SslPolicyErrors.RemoteCertificateNameMismatch)]
    public void Name_and_missing_certificate_errors_are_refused(SslPolicyErrors errors) =>
        Assert.False(SmtpEmailSender.AcceptCertificate(this, null, null, errors));

    [Fact]
    public void Chain_errors_without_a_chain_to_inspect_are_refused() =>
        Assert.False(SmtpEmailSender.AcceptCertificate(this, null, null, SslPolicyErrors.RemoteCertificateChainErrors));

    [Fact]
    public void An_untrusted_self_signed_certificate_is_refused()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=smtp.gmail.com", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
        using var chain = new X509Chain();
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;

        Assert.False(chain.Build(certificate));
        Assert.False(SmtpEmailSender.AcceptCertificate(this, certificate, chain, SslPolicyErrors.RemoteCertificateChainErrors));
    }
}
