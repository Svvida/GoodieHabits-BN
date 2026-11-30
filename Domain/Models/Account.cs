using System.Security.Cryptography;
using System.Text;
using Domain.Common;
using Domain.Exceptions;

namespace Domain.Models
{
    public class Account : EntityBase
    {
        /// <summary>How many times one reset code may be checked, correct checks included.</summary>
        public const int MaxResetCodeAttempts = 10;

        public int Id { get; set; }
        public string? Login { get; private set; } = null;
        public string HashPassword { get; private set; } = null!;
        public string Email { get; private set; } = null!;
        public string? ResetPasswordCode { get; private set; } = null;
        public DateTime? ResetPasswordCodeExpiresAt { get; private set; } = null;
        public int ResetPasswordAttempts { get; private set; }
        public UserProfile Profile { get; set; } = null!;

        protected Account() { }

        private Account(string hashPassword, string email, string nickname, string timeZone)
        {
            HashPassword = hashPassword;
            Email = email;

            SetCreatedAt(DateTime.UtcNow);

            Profile = new UserProfile(this, nickname, timeZone);
        }

        public static Account Create(string hashPassword, string email, string nickname, string timeZone = "Etc/UTC")
        {
            if (string.IsNullOrWhiteSpace(hashPassword))
                throw new InvalidArgumentException("HashPassword cannot be null or whitespace.");
            if (string.IsNullOrWhiteSpace(email))
                throw new InvalidArgumentException("Email cannot be null or whitespace.");
            if (string.IsNullOrWhiteSpace(nickname))
                throw new InvalidArgumentException("Nickname cannot be null or whitespace.");
            return new Account(hashPassword, email, nickname, timeZone);
        }

        public void UpdateLogin(string? login)
        {
            Login = login;
        }

        public void UpdateEmail(string? email)
        {
            if (string.IsNullOrWhiteSpace(email))
                throw new InvalidArgumentException("Email cannot be null or whitespace.");
            Email = email;
        }

        public void UpdateHashPassword(string hashPassword)
        {
            if (string.IsNullOrWhiteSpace(hashPassword))
                throw new InvalidArgumentException("HashPassword cannot be null or whitespace.");
            HashPassword = hashPassword;
        }


        /// <summary>
        /// Returns the code to send, or null when the current one has no attempts left. A code that is still
        /// valid is returned unchanged: issuing a fresh one on demand would hand out fresh attempts too.
        /// </summary>
        public string? InitializePasswordReset(DateTime utcNow)
        {
            if (HasActiveResetCode(utcNow))
                return ResetPasswordAttempts < MaxResetCodeAttempts ? ResetPasswordCode : null;

            var codeBuilder = new StringBuilder();
            for (int i = 0; i < 6; i++)
            {
                codeBuilder.Append(RandomNumberGenerator.GetInt32(0, 10));
            }

            var code = codeBuilder.ToString();

            ResetPasswordCode = code;
            ResetPasswordCodeExpiresAt = utcNow.AddMinutes(15);
            ResetPasswordAttempts = 0;

            return code;
        }

        /// <summary>
        /// Counts one check of the reset code. False when there is no valid code or no attempts are left.
        /// The caller saves before comparing, so that no check goes uncounted.
        /// </summary>
        public bool TrySpendResetCodeAttempt(DateTime utcNow)
        {
            if (!HasActiveResetCode(utcNow) || ResetPasswordAttempts >= MaxResetCodeAttempts)
                return false;

            ResetPasswordAttempts++;
            return true;
        }

        public bool MatchesResetCode(string code) => ResetPasswordCode is not null && ResetPasswordCode == code;

        private bool HasActiveResetCode(DateTime utcNow)
            => ResetPasswordCode is not null && ResetPasswordCodeExpiresAt >= utcNow;

        public void ResetPassword(string hashPassword)
        {
            HashPassword = hashPassword;
            ResetPasswordCode = null;
            ResetPasswordCodeExpiresAt = null;
            ResetPasswordAttempts = 0;
        }
    }
}
