using Domain.Interfaces;
using MediatR;
using NodaTime;

namespace Application.Accounts.Commands.VerifyPasswordResetCode
{
    public class VerifyPasswordResetCodeCommandHandler(IUnitOfWork unitOfWork, IClock clock) : IRequestHandler<VerifyPasswordResetCodeCommand, bool>
    {
        public async Task<bool> Handle(VerifyPasswordResetCodeCommand request, CancellationToken cancellationToken)
        {
            var user = await unitOfWork.Accounts.GetByEmailAsync(request.Email, cancellationToken).ConfigureAwait(false);

            var utcNow = clock.GetCurrentInstant().ToDateTimeUtc();

            if (user is null || !user.TrySpendResetCodeAttempt(utcNow))
                return false;

            // Saved before comparing: a request that cannot record its attempt learns nothing about the code.
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return user.MatchesResetCode(request.ResetCode);
        }
    }
}
