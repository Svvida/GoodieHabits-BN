using Domain.Exceptions;
using Domain.Interfaces;
using Domain.Models;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using NodaTime;

namespace Application.Accounts.Commands.ResetPassword
{
    public class ResetPasswordCommandHandler(IUnitOfWork unitOfWork, IPasswordHasher<Account> passwordHasher, IClock clock, ILogger<ResetPasswordCommandHandler> logger) : IRequestHandler<ResetPasswordCommand, Unit>
    {
        public async Task<Unit> Handle(ResetPasswordCommand request, CancellationToken cancellationToken)
        {
            var account = await unitOfWork.Accounts.GetByEmailAsync(request.Email, cancellationToken).ConfigureAwait(false);

            var utcNow = clock.GetCurrentInstant().ToDateTimeUtc();
            if (account is null || !account.TrySpendResetCodeAttempt(utcNow))
                throw Rejected(request.Email);

            // Saved before comparing: a request that cannot record its attempt learns nothing about the code.
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            if (!account.MatchesResetCode(request.ResetCode))
                throw Rejected(request.Email);

            var hashedPassword = passwordHasher.HashPassword(account, request.NewPassword);
            account.ResetPassword(hashedPassword);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return Unit.Value;
        }

        private InvalidCredentialsException Rejected(string email)
        {
            logger.LogWarning("Failed password reset attempt for email: {Email}.", email);
            return new InvalidCredentialsException("Invalid email or reset code.");
        }
    }
}
