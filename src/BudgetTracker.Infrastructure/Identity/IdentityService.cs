using System.Text;
using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Auth;
using BudgetTracker.Domain.SharedKernel;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BudgetTracker.Infrastructure.Identity;

/// <summary>Where emailed links point: the frontend's pages, which POST the token back in a body.</summary>
public sealed class AppLinkOptions
{
    public const string Section = "App";

    public string FrontendBaseUrl { get; set; } = string.Empty;
}

/// <summary>Password reset tokens live 1 hour (confirmation tokens use the default provider's 24 hours).</summary>
public sealed class PasswordResetTokenProvider(
    IDataProtectionProvider dataProtectionProvider,
    IOptions<PasswordResetTokenProviderOptions> options,
    ILogger<DataProtectorTokenProvider<AppUser>> logger)
    : DataProtectorTokenProvider<AppUser>(dataProtectionProvider, options, logger)
{
    public const string ProviderName = "PasswordReset";
}

public sealed class PasswordResetTokenProviderOptions : DataProtectionTokenProviderOptions
{
    public PasswordResetTokenProviderOptions()
    {
        Name = PasswordResetTokenProvider.ProviderName;
        TokenLifespan = TimeSpan.FromHours(1);
    }
}

internal sealed class IdentityService(
    UserManager<AppUser> users,
    IEmailSender email,
    IOptions<AppLinkOptions> links,
    TimeProvider clock) : IIdentityService
{
    public static readonly TimeSpan LockoutWindow = TimeSpan.FromMinutes(15);

    public async Task<Result<Guid>> CreateUserAsync(string emailAddress, string password, CancellationToken cancellationToken)
    {
        var user = new AppUser { Id = Guid.CreateVersion7(), UserName = emailAddress, Email = emailAddress };
        var created = await users.CreateAsync(user, password);
        if (created.Succeeded)
        {
            return user.Id;
        }

        var codes = created.Errors.Select(e => e.Code).ToList();
        if (codes.Any(c => c is nameof(IdentityErrorDescriber.DuplicateUserName) or nameof(IdentityErrorDescriber.DuplicateEmail)))
        {
            return AuthErrors.EmailTaken;
        }

        if (codes.Any(c => c is nameof(IdentityErrorDescriber.InvalidEmail) or nameof(IdentityErrorDescriber.InvalidUserName)))
        {
            return Error.Validation("auth.invalid-email", "Enter a valid email address.", new Dictionary<string, string[]> { ["email"] = ["Enter a valid email address."] });
        }

        return AuthErrors.WeakPassword(created.Errors.Select(e => e.Description).ToList());
    }

    public async Task<Result<AuthUserResponse>> CheckPasswordAsync(string emailAddress, string password, CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(emailAddress);
        if (user is null)
        {
            return AuthErrors.InvalidCredentials;
        }

        if (await users.IsLockedOutAsync(user))
        {
            return LockedOut(user);
        }

        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user);
            return await users.IsLockedOutAsync(user) ? LockedOut(user) : AuthErrors.InvalidCredentials;
        }

        await users.ResetAccessFailedCountAsync(user);

        // Only now, with the right password, may we say the email is unconfirmed (no account enumeration).
        return user.EmailConfirmed ? new AuthUserResponse(user.Id, user.Email) : AuthErrors.EmailUnconfirmed;
    }

    public async Task<Result<AuthUserResponse>> ConfirmEmailAsync(Guid userId, string token, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.ToString());

        // The link signs the user in, so it must work once only: an already-confirmed account rejects it.
        if (user is null || user.EmailConfirmed || Decode(token) is not { } raw)
        {
            return AuthErrors.ConfirmationTokenInvalid;
        }

        var confirmed = await users.ConfirmEmailAsync(user, raw);
        return confirmed.Succeeded ? new AuthUserResponse(user.Id, user.Email) : AuthErrors.ConfirmationTokenInvalid;
    }

    public async Task SendConfirmationAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user?.Email is null || user.EmailConfirmed)
        {
            return;
        }

        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        var link = Link("confirm-email", user.Id, token);
        await email.SendAsync(
            new EmailMessage(
                user.Email,
                "Confirm your email for Budget Tracker",
                $"Welcome to Budget Tracker.\n\nConfirm your email address to finish signing up:\n{link}\n\nThe link works once and expires in 24 hours. If you didn't sign up, ignore this email."),
            cancellationToken);
    }

    public async Task<Guid?> FindUnconfirmedAsync(string emailAddress, CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(emailAddress);
        return user is { EmailConfirmed: false } ? user.Id : null;
    }

    public async Task SendPasswordResetAsync(string emailAddress, CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(emailAddress);
        if (user?.Email is null || !await users.HasPasswordAsync(user))
        {
            return;
        }

        var token = await users.GeneratePasswordResetTokenAsync(user);
        var link = Link("reset-password", user.Id, token);
        await email.SendAsync(
            new EmailMessage(
                user.Email,
                "Reset your Budget Tracker password",
                $"Someone asked to reset the password for this account.\n\nChoose a new password here:\n{link}\n\nThe link works once and expires in 1 hour. If this wasn't you, ignore this email; your password stays the same."),
            cancellationToken);
    }

    public async Task<Result> ResetPasswordAsync(Guid userId, string token, string newPassword, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || Decode(token) is not { } raw)
        {
            return Result.Failure(AuthErrors.ResetTokenInvalid);
        }

        var reset = await users.ResetPasswordAsync(user, raw, newPassword);
        if (!reset.Succeeded)
        {
            return reset.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken))
                ? Result.Failure(AuthErrors.ResetTokenInvalid)
                : Result.Failure(AuthErrors.WeakPassword(reset.Errors.Select(e => e.Description).ToList()));
        }

        // The emailed link proves the address, and the owner is back in control: confirm and unlock.
        user.EmailConfirmed = true;
        user.LockoutEnd = null;
        user.AccessFailedCount = 0;
        await users.UpdateAsync(user);
        return Result.Success();
    }

    public async Task<AuthUserResponse?> FindAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        return user is null ? null : new AuthUserResponse(user.Id, user.Email);
    }

    public async Task<Result<ExternalAccount>> SignInExternalAsync(ExternalLogin login, CancellationToken cancellationToken)
    {
        var known = await users.FindByLoginAsync(login.Provider, login.ProviderKey);
        if (known is not null)
        {
            return new ExternalAccount(known.Id, known.Email ?? string.Empty, Created: false);
        }

        // From here on the provider's word about the email is what links or creates an account.
        if (!login.EmailVerified || string.IsNullOrWhiteSpace(login.Email))
        {
            return AuthErrors.ExternalLoginFailed;
        }

        var info = new UserLoginInfo(login.Provider, login.ProviderKey, login.Provider);
        var existing = await users.FindByEmailAsync(login.Email);
        if (existing is not null)
        {
            // An unconfirmed account may belong to someone who typed this address without owning it.
            if (!existing.EmailConfirmed)
            {
                return AuthErrors.ExternalLoginFailed;
            }

            var linked = await users.AddLoginAsync(existing, info);
            return linked.Succeeded ? new ExternalAccount(existing.Id, existing.Email ?? login.Email, Created: false) : AuthErrors.ExternalLoginFailed;
        }

        var user = new AppUser { Id = Guid.CreateVersion7(), UserName = login.Email, Email = login.Email, EmailConfirmed = true };
        var created = await users.CreateAsync(user);
        if (!created.Succeeded || !(await users.AddLoginAsync(user, info)).Succeeded)
        {
            return AuthErrors.ExternalLoginFailed;
        }

        return new ExternalAccount(user.Id, login.Email, Created: true);
    }

    private Error LockedOut(AppUser user)
    {
        // Clamped to the lockout window, so the hint stays sane whichever clock Identity stamped LockoutEnd with.
        var window = (int)LockoutWindow.TotalSeconds;
        var seconds = user.LockoutEnd is { } end ? (int)Math.Ceiling((end - clock.GetUtcNow()).TotalSeconds) : window;
        return AuthErrors.LockedOut(Math.Clamp(seconds, 1, window));
    }

    // Identity tokens are not URL-safe; links carry them base64url-encoded.
    private string Link(string page, Guid userId, string token) =>
        $"{links.Value.FrontendBaseUrl.TrimEnd('/')}/{page}?userId={userId}&token={WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token))}";

    private static string? Decode(string token)
    {
        try
        {
            return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token));
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
