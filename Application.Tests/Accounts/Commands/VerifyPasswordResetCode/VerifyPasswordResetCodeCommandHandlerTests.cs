using Application.Accounts.Commands.VerifyPasswordResetCode;
using Domain.Models;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NodaTime;

namespace Application.Tests.Accounts.Commands.VerifyPasswordResetCode
{
    public class VerifyPasswordResetCodeCommandHandlerTests : TestBase<VerifyPasswordResetCodeCommandHandler>
    {
        private readonly VerifyPasswordResetCodeCommandHandler _handler;

        public VerifyPasswordResetCodeCommandHandlerTests() : base()
        {
            _clockMock.Setup(c => c.GetCurrentInstant()).Returns(_fixedTestInstant);

            _handler = new VerifyPasswordResetCodeCommandHandler(_unitOfWork, _clockMock.Object);
        }

        [Fact]
        public async Task Handle_ValidCodeAndNotExpired_ReturnsTrue()
        {
            // Arrange
            var account = await AddAccountAsync("test@example.com", "hashedpass", "testnick");
            account.InitializePasswordReset(_fixedTestInstant.ToDateTimeUtc()); // Set code and expiration
            await _unitOfWork.SaveChangesAsync(CancellationToken.None);

            var command = new VerifyPasswordResetCodeCommand(account.Email, account.ResetPasswordCode!);

            // Act
            var result = await _handler.Handle(command, CancellationToken.None);

            // Assert
            result.Should().BeTrue();
        }

        [Fact]
        public async Task Handle_AccountNotFound_ReturnsFalse()
        {
            // Arrange
            var command = new VerifyPasswordResetCodeCommand("nonexistent@example.com", "123456");

            // Act
            var result = await _handler.Handle(command, CancellationToken.None);

            // Assert
            result.Should().BeFalse();
        }

        [Fact]
        public async Task Handle_NoResetCodeSet_ReturnsFalse()
        {
            // Arrange
            var account = await AddAccountAsync("test@example.com", "hashedpass", "testnick");
            // Don't call InitializePasswordReset, so ResetPasswordCode is null
            await _unitOfWork.SaveChangesAsync(CancellationToken.None); // Save account without reset code

            var command = new VerifyPasswordResetCodeCommand(account.Email, "123456");

            // Act
            var result = await _handler.Handle(command, CancellationToken.None);

            // Assert
            result.Should().BeFalse();
        }

        [Fact]
        public async Task Handle_ExpiredResetCode_ReturnsFalse()
        {
            // Arrange
            var account = await AddAccountAsync("test@example.com", "hashedpass", "testnick");
            account.InitializePasswordReset(_fixedTestInstant.Minus(Duration.FromMinutes(30)).ToDateTimeUtc()); // Set code to be expired
            await _unitOfWork.SaveChangesAsync(CancellationToken.None);

            var command = new VerifyPasswordResetCodeCommand(account.Email, account.ResetPasswordCode!);

            // Act
            var result = await _handler.Handle(command, CancellationToken.None);

            // Assert
            result.Should().BeFalse();
        }

        [Fact]
        public async Task Handle_MismatchedResetCode_ReturnsFalse()
        {
            // Arrange
            var account = await AddAccountAsync("test@example.com", "hashedpass", "testnick");
            account.InitializePasswordReset(_fixedTestInstant.ToDateTimeUtc()); // Set a valid code
            await _unitOfWork.SaveChangesAsync(CancellationToken.None);

            var command = new VerifyPasswordResetCodeCommand(account.Email, "999999"); // Incorrect code

            // Act
            var result = await _handler.Handle(command, CancellationToken.None);

            // Assert
            result.Should().BeFalse();
        }

        [Fact]
        public async Task Handle_AttemptsUsedUp_RejectsEvenTheCorrectCode()
        {
            var account = await AddAccountAsync("test@example.com", "hashedpass", "testnick");
            var code = account.InitializePasswordReset(_fixedTestInstant.ToDateTimeUtc())!;
            await _unitOfWork.SaveChangesAsync(CancellationToken.None);
            var wrongCode = code == "000000" ? "111111" : "000000";

            for (var i = 0; i < Account.MaxResetCodeAttempts; i++)
                await _handler.Handle(new VerifyPasswordResetCodeCommand(account.Email, wrongCode), CancellationToken.None);
            _context.ChangeTracker.Clear(); // the count has to be in the store, not just in memory

            var result = await _handler.Handle(new VerifyPasswordResetCodeCommand(account.Email, code), CancellationToken.None);

            result.Should().BeFalse();
        }

        [Fact]
        public async Task Handle_AnotherRequestRecordedAnAttemptFirst_Throws()
        {
            var account = await AddAccountAsync("test@example.com", "hashedpass", "testnick");
            var code = account.InitializePasswordReset(_fixedTestInstant.ToDateTimeUtc())!;
            await _unitOfWork.SaveChangesAsync(CancellationToken.None);

            // As if the store had moved on after this context read the account.
            _context.Entry(account).Property(a => a.ResetPasswordAttempts).OriginalValue = 5;

            var act = () => _handler.Handle(new VerifyPasswordResetCodeCommand(account.Email, code), CancellationToken.None);

            await act.Should().ThrowAsync<DbUpdateConcurrencyException>();
        }
    }
}
