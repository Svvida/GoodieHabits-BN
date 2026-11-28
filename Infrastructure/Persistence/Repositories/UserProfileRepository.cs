using Domain.Enums;
using Domain.Interfaces.Repositories;
using Domain.Models;
using Domain.ValueObjects;
using Infrastructure.Persistence.Repositories.Common;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence.Repositories
{
    public class UserProfileRepository(AppDbContext context) : BaseRepository<UserProfile>(context), IUserProfileRepository
    {
        public async Task<bool> DoesNicknameExistAsync(string nickname, int userProfileId, CancellationToken cancellationToken = default)
        {
            return await _context.UserProfiles.AnyAsync(u => u.Nickname == nickname && u.Id != userProfileId, cancellationToken)
                .ConfigureAwait(false);
        }
        public async Task<bool> DoesNicknameExistAsync(string nickname, CancellationToken cancellationToken = default)
        {
            return await _context.UserProfiles.AnyAsync(u => u.Nickname == nickname, cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task<UserProfile?> GetUserProfileWithGoalsAsync(int userProfileId, CancellationToken cancellationToken = default)
        {
            return await _context.UserProfiles
                .AsNoTracking()
                .Include(u => u.UserGoals)
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == userProfileId, cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task<IEnumerable<UserProfile>> GetTenProfilesWithMostXpAsync(CancellationToken cancellationToken = default)
        {
            return await _context.UserProfiles
                .OrderByDescending(u => u.TotalXp)
                .Take(10)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task<UserProfile?> GetUserProfileToWipeoutDataAsync(int userProfileId, CancellationToken cancellationToken = default)
        {
            return await _context.UserProfiles
                .Include(u => u.Account)
                .Include(u => u.Labels)
                .Include(u => u.UserProfile_Badges)
                .Include(u => u.Quests)
                .Include(u => u.Notifications)
                .Include(u => u.SentFriendInvitations)
                .Include(u => u.ReceivedFriendInvitations)
                .Include(u => u.SentBlocks)
                .Include(u => u.FriendshipsAsUser1)
                .Include(u => u.FriendshipsAsUser2)
                .Include(u => u.InventoryItems)
                .Include(u => u.ActiveUserEffects)
                .FirstOrDefaultAsync(u => u.Id == userProfileId, cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task DeleteModuleDataAsync(int userProfileId, CancellationToken cancellationToken = default)
        {
            // Order matters: every statement runs before anything that its rows reference.

            // Supplements: intakes reference supplements and schedule slots (Restrict); slots cascade from supplements.
            await DeleteStageAsync(_context.SupplementIntakes.Where(i => i.UserProfileId == userProfileId), cancellationToken).ConfigureAwait(false);
            await DeleteStageAsync(_context.Supplements.Where(s => s.UserProfileId == userProfileId), cancellationToken).ConfigureAwait(false);

            // Workouts: session/routine exercises cascade from their parents and Restrict on Exercise, so the
            // user's custom exercises go last. System exercises (UserProfileId null) are never touched.
            await DeleteStageAsync(_context.WorkoutSessions.Where(s => s.UserProfileId == userProfileId), cancellationToken).ConfigureAwait(false);
            await DeleteStageAsync(_context.WorkoutRoutines.Where(r => r.UserProfileId == userProfileId), cancellationToken).ConfigureAwait(false);
            await DeleteStageAsync(_context.Exercises.Where(e => e.UserProfileId == userProfileId), cancellationToken).ConfigureAwait(false);

            // Finance: corrections before the transactions they correct, transactions before the recurring
            // templates and categories they reference, subcategories before their main categories.
            await DeleteStageAsync(_context.FinanceTransactions.Where(t => t.UserProfileId == userProfileId && t.CorrectsTransactionId != null), cancellationToken).ConfigureAwait(false);
            await DeleteStageAsync(_context.FinanceTransactions.Where(t => t.UserProfileId == userProfileId), cancellationToken).ConfigureAwait(false);
            await DeleteStageAsync(_context.RecurringTransactions.Where(r => r.UserProfileId == userProfileId), cancellationToken).ConfigureAwait(false);
            await DeleteStageAsync(_context.Budgets.Where(b => b.UserProfileId == userProfileId), cancellationToken).ConfigureAwait(false);
            await DeleteStageAsync(_context.FinanceCategories.Where(c => c.UserProfileId == userProfileId && c.ParentCategoryId != null), cancellationToken).ConfigureAwait(false);
            await DeleteStageAsync(_context.FinanceCategories.Where(c => c.UserProfileId == userProfileId), cancellationToken).ConfigureAwait(false);

            // Notebooks cascade from UserProfile (so account deletion needs nothing), but a wipeout keeps the
            // profile. Entries cascade from their notebook.
            await DeleteStageAsync(_context.Notebooks.Where(n => n.UserProfileId == userProfileId), cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// One stage of <see cref="DeleteModuleDataAsync"/>: load, remove, save. A save per stage is what makes
        /// the ordering hold on the database — within a single save EF only orders rows it is tracking, and the
        /// cascaded children here (session exercises, sets, slots) are not. Staged tracked deletes rather than
        /// <c>ExecuteDelete</c> because the latter does not run on the InMemory provider the handler tests use;
        /// at this app's data volumes the difference is irrelevant.
        /// </summary>
        private async Task DeleteStageAsync<T>(IQueryable<T> rows, CancellationToken cancellationToken) where T : class
        {
            var loaded = await rows.ToListAsync(cancellationToken).ConfigureAwait(false);
            if (loaded.Count == 0)
                return;

            _context.RemoveRange(loaded);
            await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<IEnumerable<UserProfile>> GetProfilesWithGoalsToExpireAsync(DateTime nowUtc, CancellationToken cancellationToken = default)
        {
            return await _context.UserProfiles
                .Include(a => a.UserGoals.Where(ug => ug.EndsAt <= nowUtc && !ug.IsExpired))
                .Where(ug => ug.UserGoals.Any(ug => ug.EndsAt <= nowUtc && !ug.IsExpired))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task<MaintenanceWatermark> GetMaintenanceWatermarkAsync(int userProfileId, CancellationToken cancellationToken = default)
        {
            return await _context.UserProfiles
                .AsNoTracking()
                .Where(up => up.Id == userProfileId)
                .Select(up => new MaintenanceWatermark(up.TimeZone, up.MaintainedThrough))
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task<UserProfile?> GetProfileForMaintenanceAsync(int userProfileId, CancellationToken cancellationToken = default)
        {
            return await _context.UserProfiles
                .Where(up => up.Id == userProfileId)
                // Every occurrence of every quest: generation de-duplicates in memory against this
                // collection, and a partial load would emit a row that collides with the unique index.
                .Include(up => up.Quests).ThenInclude(q => q.QuestOccurrences)
                .Include(up => up.Quests).ThenInclude(q => q.Statistics)
                // Needed for the recalculated TotalCompletions; without it every quest reports zero taps.
                .Include(up => up.Quests).ThenInclude(q => q.Completions)
                .Include(up => up.UserGoals)
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task<IEnumerable<UserProfile>> GetProfilesNeedingMaintenanceAsync(DateOnly utcToday, CancellationToken cancellationToken = default)
        {
            // Widened by a day because each user's local date may lead or trail the server's; the domain
            // re-checks against the real local date and no-ops if it is already up to date.
            var earliest = utcToday.AddDays(-1);

            return await _context.UserProfiles
                .Where(up => up.MaintainedThrough == null || up.MaintainedThrough < earliest)
                .Include(up => up.Quests).ThenInclude(q => q.QuestOccurrences)
                .Include(up => up.Quests).ThenInclude(q => q.Statistics)
                .Include(up => up.Quests).ThenInclude(q => q.Completions)
                .Include(up => up.UserGoals)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task<UserProfile?> GetUserProfileWithBadgesAsync(int userProfileId, CancellationToken cancellationToken = default)
        {
            return await _context.UserProfiles
                .Include(up => up.UserProfile_Badges)
                    .ThenInclude(upb => upb.Badge)
                .FirstOrDefaultAsync(up => up.Id == userProfileId, cancellationToken)
                .ConfigureAwait(false);
        }

        public IQueryable<UserProfile> SearchUserProfilesByNickname(string? nickname)
        {
            var query = _context.UserProfiles.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(nickname))
            {
                query = query.Where(u => u.Nickname.Contains(nickname));
            }

            return query;
        }

        public async Task<UserProfile?> GetUserProfileByIdForPublicDisplayAsync(int viewedUserProfileId, CancellationToken cancellationToken = default)
        {
            // The handler will figure out what's important. We will fetch related data later.
            return await _context.UserProfiles
                .AsNoTracking()
                .Where(u => u.Id == viewedUserProfileId)
                .Include(u => u.UserProfile_Badges).ThenInclude(upb => upb.Badge)
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task<UserProfile?> GetUserProfileWithInventoryItemsForShopContextAsync(int userProfileId, bool asNoTracking = true, CancellationToken cancellationToken = default)
        {
            var query = _context.UserProfiles.AsQueryable();

            if (asNoTracking)
                query = query.AsNoTracking();

            return await query
                .Include(up => up.InventoryItems)
                .FirstOrDefaultAsync(up => up.Id == userProfileId, cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task<UserProfile?> GetUserProfileForAvatarUploadAsync(int userProfileId, CancellationToken cancellationToken = default)
        {
            return await _context.UserProfiles
                .Include(up => up.InventoryItems.Where(ii => ii.IsActive && ii.ShopItem.Category == ShopItemsCategoryEnum.Avatars))
                    .ThenInclude(ii => ii.ShopItem)
                .FirstOrDefaultAsync(up => up.Id == userProfileId, cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
