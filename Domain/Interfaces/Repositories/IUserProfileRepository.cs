using Domain.Interfaces.Domain.Interfaces;
using Domain.Models;
using Domain.ValueObjects;

namespace Domain.Interfaces.Repositories
{
    public interface IUserProfileRepository : IBaseRepository<UserProfile>
    {
        Task<bool> DoesNicknameExistAsync(string nickname, int userProfileId, CancellationToken cancellationToken = default);
        Task<bool> DoesNicknameExistAsync(string nickname, CancellationToken cancellationToken = default);
        Task<UserProfile?> GetUserProfileWithGoalsAsync(int userProfileId, CancellationToken cancellationToken = default);
        Task<IEnumerable<UserProfile>> GetTenProfilesWithMostXpAsync(CancellationToken cancellationToken = default);
        Task<UserProfile?> GetUserProfileToWipeoutDataAsync(int userProfileId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Deletes every row the finance, workouts, supplements and notebooks modules own for this profile.
        /// <para>
        /// Those tables reach <c>UserProfiles</c> through <c>NoAction</c>/<c>Restrict</c> foreign keys (to avoid
        /// multiple cascade paths), so neither clearing a navigation collection nor deleting the profile removes
        /// them — deleting the account would fail on the FK, and a wipeout would leave them behind. Both
        /// <c>WipeoutData</c> and <c>DeleteAccount</c> call this first.
        /// </para>
        /// ⚠️ Saves as it goes (one table per stage, in FK-safe order) rather than waiting for the caller's
        /// <c>SaveChangesAsync</c> — so anything else pending in the unit of work is flushed with the first stage.
        /// It is idempotent: if a later step fails, retrying the whole operation finishes the job.
        /// </summary>
        Task DeleteModuleDataAsync(int userProfileId, CancellationToken cancellationToken = default);
        Task<IEnumerable<UserProfile>> GetProfilesWithGoalsToExpireAsync(DateTime nowUtc, CancellationToken cancellationToken = default);
        /// <summary>
        /// Just the timezone and the maintenance watermark, so the common case — the pass has already run
        /// today — costs one narrow query instead of loading every quest to discover there is nothing to do.
        /// </summary>
        Task<MaintenanceWatermark> GetMaintenanceWatermarkAsync(int userProfileId, CancellationToken cancellationToken = default);

        /// <summary>
        /// The profile with everything <see cref="UserProfile.RunDailyMaintenance"/> touches: quests with
        /// their periods and statistics, plus goals.
        /// </summary>
        Task<UserProfile?> GetProfileForMaintenanceAsync(int userProfileId, CancellationToken cancellationToken = default);

        /// <summary>Profiles whose maintenance pass has not run recently — the startup safety net's input.</summary>
        Task<IEnumerable<UserProfile>> GetProfilesNeedingMaintenanceAsync(DateOnly utcToday, CancellationToken cancellationToken = default);
        Task<UserProfile?> GetUserProfileWithBadgesAsync(int userProfileId, CancellationToken cancellationToken = default);
        IQueryable<UserProfile> SearchUserProfilesByNickname(string? nickname);
        Task<UserProfile?> GetUserProfileByIdForPublicDisplayAsync(int viewedUserProfileId, CancellationToken cancellationToken = default);
        Task<UserProfile?> GetUserProfileWithInventoryItemsForShopContextAsync(int userProfileId, bool asNoTracking = true, CancellationToken cancellationToken = default);
        Task<UserProfile?> GetUserProfileForAvatarUploadAsync(int userProfileId, CancellationToken cancellationToken = default);
    }
}
