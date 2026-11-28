using Application.Accounts.Commands.WipeoutData;
using Application.Common.Interfaces;
using Domain.Models;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace Application.Tests.Accounts.Commands.WipeoutData
{
    public class WipeoutDataCommandHandlerTests : TestBase<WipeoutDataCommandHandler>
    {
        private const string Password = "CorrectPassword1";
        private readonly Mock<IPasswordHasher<Account>> _passwordHasherMock = new();
        private readonly WipeoutDataCommandHandler _handler;

        public WipeoutDataCommandHandlerTests()
        {
            _passwordHasherMock.Setup(ph => ph.VerifyHashedPassword(It.IsAny<Account>(), It.IsAny<string>(), Password))
                               .Returns(PasswordVerificationResult.Success);
            _handler = new WipeoutDataCommandHandler(_unitOfWork, _passwordHasherMock.Object, new Mock<IPhotoService>().Object, _loggerMock.Object);
        }

        [Fact]
        public async Task Handle_RemovesModuleData_AndKeepsTheAccount()
        {
            var account = await AddAccountAsync("test@example.com", "hash", "testnick");
            var other = await AddAccountAsync("other@example.com", "hash", "othernick");
            var profileId = account.Profile.Id;
            await AddModuleOwnedDataAsync(profileId, 9001);
            await AddModuleOwnedDataAsync(other.Profile.Id, 9002);

            await _handler.Handle(new WipeoutDataCommand(Password, Password, profileId), CancellationToken.None);

            (await _context.FinanceCategories.AnyAsync(c => c.UserProfileId == profileId)).Should().BeFalse();
            (await _context.Exercises.AnyAsync(e => e.UserProfileId == profileId)).Should().BeFalse();
            (await _context.WorkoutRoutines.AnyAsync(r => r.UserProfileId == profileId)).Should().BeFalse();
            (await _context.Supplements.AnyAsync(s => s.UserProfileId == profileId)).Should().BeFalse();
            (await _context.Notebooks.AnyAsync(n => n.UserProfileId == profileId)).Should().BeFalse();
            (await _context.UserProfiles.AnyAsync(u => u.Id == profileId)).Should().BeTrue();

            (await _context.Supplements.CountAsync(s => s.UserProfileId == other.Profile.Id)).Should().Be(1);
        }
    }
}
