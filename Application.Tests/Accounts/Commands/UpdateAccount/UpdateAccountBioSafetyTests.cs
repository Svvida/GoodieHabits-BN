using Application.Accounts.Commands.UpdateAccount;
using Domain.Interfaces;
using FluentAssertions;
using FluentValidation.TestHelper;
using Moq;

namespace Application.Tests.Accounts.Commands.UpdateAccount
{
    public class UpdateAccountBioSafetyTests
    {
        private readonly UpdateAccountCommandValidator _validator =
            new(new Mock<IUnitOfWork> { DefaultValue = DefaultValue.Mock }.Object);

        [Theory]
        [InlineData("<script>x()</script>")]
        [InlineData("<a href=\"javascript:x\">y</a>")]
        [InlineData("<a href=\"JavaScript:x\">y</a>")]
        [InlineData("<p onclick=\"x()\">y</p>")]
        public async Task Bio_WithExecutableMarkup_IsRejected(string bio)
        {
            var result = await ValidateAsync(bio);

            result.Errors.Should().Contain(e => e.ErrorMessage.Contains("unsafe HTML"));
        }

        [Theory]
        [InlineData("plain text")]
        [InlineData("<p><strong>bold</strong></p>")]
        public async Task Bio_WithAllowedMarkup_IsAccepted(string bio)
        {
            var result = await ValidateAsync(bio);

            result.ShouldNotHaveValidationErrorFor(x => x.Bio);
        }

        private Task<TestValidationResult<UpdateAccountCommand>> ValidateAsync(string bio) =>
            _validator.TestValidateAsync(new UpdateAccountCommand("login", "user@example.com", "nickname", bio, 1, 1));
    }
}
