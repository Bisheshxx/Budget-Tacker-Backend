using BudgetTracker.Application.Abstractions;
using BudgetTracker.Application.Abstractions.Behaviors;
using BudgetTracker.Domain.SharedKernel;
using FluentValidation;
using Mediator;

namespace BudgetTracker.Application.Auth.Sessions;

// ---- login ------------------------------------------------------------------

/// <summary>Not one transaction: a failed attempt must still count towards lockout.</summary>
public sealed record LoginCommand(string Email, string Password) : ICommand<Result<AuthTokensResponse>>, INoTransaction;

internal sealed class LoginValidator : AbstractValidator<LoginCommand>
{
    public LoginValidator()
    {
        RuleFor(x => x.Email).NotEmpty();
        RuleFor(x => x.Password).NotEmpty();
    }
}

internal sealed class LoginHandler(IIdentityService identity, ITokenService tokens)
    : ICommandHandler<LoginCommand, Result<AuthTokensResponse>>
{
    public async ValueTask<Result<AuthTokensResponse>> Handle(LoginCommand command, CancellationToken cancellationToken)
    {
        var user = await identity.CheckPasswordAsync(command.Email.Trim(), command.Password, cancellationToken);
        return user.IsFailure ? user.Error : await tokens.IssueAsync(user.Value, cancellationToken);
    }
}

// ---- refresh ----------------------------------------------------------------

/// <summary>Not one transaction: revoking a family on reuse must persist even though the call fails.</summary>
public sealed record RefreshCommand(string RefreshToken) : ICommand<Result<AuthTokensResponse>>, INoTransaction;

internal sealed class RefreshValidator : AbstractValidator<RefreshCommand>
{
    public RefreshValidator() => RuleFor(x => x.RefreshToken).NotEmpty().MaximumLength(200);
}

internal sealed class RefreshHandler(ITokenService tokens) : ICommandHandler<RefreshCommand, Result<AuthTokensResponse>>
{
    public async ValueTask<Result<AuthTokensResponse>> Handle(RefreshCommand command, CancellationToken cancellationToken) =>
        await tokens.RefreshAsync(command.RefreshToken, cancellationToken);
}

// ---- logout -----------------------------------------------------------------

/// <summary>Always succeeds, even for an unknown token, so it is safe to retry.</summary>
public sealed record LogoutCommand(string RefreshToken) : ICommand<Result>, INoTransaction;

internal sealed class LogoutHandler(ITokenService tokens) : ICommandHandler<LogoutCommand, Result>
{
    public async ValueTask<Result> Handle(LogoutCommand command, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(command.RefreshToken))
        {
            await tokens.RevokeFamilyAsync(command.RefreshToken, cancellationToken);
        }

        return Result.Success();
    }
}

// ---- session ----------------------------------------------------------------

public sealed record GetSessionQuery : IQuery<Result<SessionResponse>>;

public sealed record SessionResponse(AuthUserResponse User);

internal sealed class GetSessionHandler(IIdentityService identity, ICurrentUser user)
    : IQueryHandler<GetSessionQuery, Result<SessionResponse>>
{
    public async ValueTask<Result<SessionResponse>> Handle(GetSessionQuery query, CancellationToken cancellationToken)
    {
        var found = await identity.FindAsync(user.Id, cancellationToken);
        return found is null
            ? Error.Unauthenticated("auth.unauthenticated", "Please sign in.")
            : new SessionResponse(found);
    }
}

// ---- email confirmation -----------------------------------------------------

/// <summary>From the emailed link: <c>AccountId</c> is whose email is being confirmed (not the actor; there is none yet).</summary>
public sealed record ConfirmEmailCommand(Guid AccountId, string Token) : ICommand<Result<AuthTokensResponse>>;

internal sealed class ConfirmEmailValidator : AbstractValidator<ConfirmEmailCommand>
{
    public ConfirmEmailValidator()
    {
        RuleFor(x => x.AccountId).NotEmpty();
        RuleFor(x => x.Token).NotEmpty().MaximumLength(2000);
    }
}

internal sealed class ConfirmEmailHandler(IIdentityService identity, ITokenService tokens)
    : ICommandHandler<ConfirmEmailCommand, Result<AuthTokensResponse>>
{
    public async ValueTask<Result<AuthTokensResponse>> Handle(ConfirmEmailCommand command, CancellationToken cancellationToken)
    {
        var confirmed = await identity.ConfirmEmailAsync(command.AccountId, command.Token, cancellationToken);
        return confirmed.IsFailure ? confirmed.Error : await tokens.IssueAsync(confirmed.Value, cancellationToken);
    }
}

/// <summary>Always succeeds: whether the account exists is never revealed.</summary>
public sealed record ResendConfirmationCommand(string Email) : ICommand<Result>, INoTransaction;

internal sealed class ResendConfirmationHandler(IIdentityService identity) : ICommandHandler<ResendConfirmationCommand, Result>
{
    public async ValueTask<Result> Handle(ResendConfirmationCommand command, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(command.Email))
        {
            var account = await identity.FindUnconfirmedAsync(command.Email.Trim(), cancellationToken);
            if (account is { } id)
            {
                await identity.SendConfirmationAsync(id, cancellationToken);
            }
        }

        return Result.Success();
    }
}

// ---- password reset ---------------------------------------------------------

/// <summary>Always succeeds: whether the account exists is never revealed.</summary>
public sealed record ForgotPasswordCommand(string Email) : ICommand<Result>, INoTransaction;

internal sealed class ForgotPasswordHandler(IIdentityService identity) : ICommandHandler<ForgotPasswordCommand, Result>
{
    public async ValueTask<Result> Handle(ForgotPasswordCommand command, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(command.Email))
        {
            await identity.SendPasswordResetAsync(command.Email.Trim(), cancellationToken);
        }

        return Result.Success();
    }
}

/// <summary>From the emailed link. A successful reset signs out every session (all refresh tokens revoked).</summary>
public sealed record ResetPasswordCommand(Guid AccountId, string Token, string NewPassword) : ICommand<Result>;

internal sealed class ResetPasswordValidator : AbstractValidator<ResetPasswordCommand>
{
    public ResetPasswordValidator()
    {
        RuleFor(x => x.AccountId).NotEmpty();
        RuleFor(x => x.Token).NotEmpty().MaximumLength(2000);
        RuleFor(x => x.NewPassword).NotEmpty().MaximumLength(256);
    }
}

internal sealed class ResetPasswordHandler(IIdentityService identity, ITokenService tokens)
    : ICommandHandler<ResetPasswordCommand, Result>
{
    public async ValueTask<Result> Handle(ResetPasswordCommand command, CancellationToken cancellationToken)
    {
        var reset = await identity.ResetPasswordAsync(command.AccountId, command.Token, command.NewPassword, cancellationToken);
        if (reset.IsFailure)
        {
            return reset;
        }

        await tokens.RevokeAllAsync(command.AccountId, cancellationToken);
        return Result.Success();
    }
}
