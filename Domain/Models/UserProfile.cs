using Domain.Calculators;
using Domain.Common;
using Domain.Enums;
using Domain.Events.Badges;
using Domain.Exceptions;
using Domain.ValueObjects;
using NodaTime;

namespace Domain.Models
{
    public class UserProfile : EntityBase
    {
        public int Id { get; set; }
        public int AccountId { get; set; }
        public string TimeZone { get; private set; } = "Etc/UTC";
        public string Nickname { get; set; } = null!;
        public string? UploadedAvatarUrl { get; private set; }
        public string? CurrentAvatarUrl { get; private set; }
        public string? Bio { get; set; }
        public int TotalXp { get; set; } = 0;
        public int Coins { get; set; } = 0;
        // Finance
        public string Currency { get; private set; } = "USD";
        // Workouts — the unit every logged weight is displayed in. Like Currency, changing it does NOT convert
        // historical values; weights are stored exactly as the user typed them.
        public string WeightUnit { get; private set; } = SupportedWeightUnits.Default;

        /// <summary>
        /// Which day the user's week begins on, for Week-unit quest periods and the weekly analytics
        /// buckets. Changing it only affects periods generated afterwards; the transition period is
        /// clipped and prorated like any other partial period.
        /// </summary>
        public DayOfWeek WeekStartsOn { get; private set; } = DayOfWeek.Monday;

        /// <summary>
        /// The last local date the per-user maintenance pass has run for. The pass materializes missing
        /// quest periods, refreshes statistics and expires goals; this watermark makes it run at most once
        /// per user per local day, which is what lets the app stay correct on hosting with no always-on
        /// process (see docs/quests-module-plan.md §9).
        /// </summary>
        public DateOnly? MaintainedThrough { get; private set; }

        // Stats for quests
        public int CompletedQuests { get; set; } = 0;
        public int CompletedDailyQuests { get; set; } = 0;
        public int CompletedWeeklyQuests { get; set; } = 0;
        public int CompletedMonthlyQuests { get; set; } = 0;
        public int TotalQuests { get; set; } = 0;
        public int ExistingQuests { get; set; } = 0;
        public int CurrentlyCompletedExistingQuests { get; set; } = 0;
        public int EverCompletedExistingQuests { get; set; } = 0;
        // Stats for goals
        public int CompletedGoals { get; set; } = 0;
        public int ExpiredGoals { get; set; } = 0;
        public int TotalGoals { get; set; } = 0;
        public int ActiveGoals { get; set; } = 0;

        // Stats for friends
        public int FriendsCount { get; set; } = 0;

        public Account Account { get; set; } = null!;
        public ICollection<Quest> Quests { get; set; } = [];
        public ICollection<QuestCompletion> QuestCompletions { get; private set; } = [];
        public ICollection<QuestLabel> Labels { get; set; } = [];
        public ICollection<UserGoal> UserGoals { get; set; } = [];
        public ICollection<UserProfile_Badge> UserProfile_Badges { get; set; } = [];
        public ICollection<Notification> Notifications { get; set; } = [];
        public ICollection<FriendInvitation> SentFriendInvitations { get; private set; } = [];
        public ICollection<FriendInvitation> ReceivedFriendInvitations { get; private set; } = [];
        public ICollection<UserBlock> SentBlocks { get; private set; } = [];
        public ICollection<UserBlock> ReceivedBlocks { get; private set; } = [];
        public ICollection<Friendship> FriendshipsAsUser1 { get; private set; } = [];
        public ICollection<Friendship> FriendshipsAsUser2 { get; private set; } = [];
        public ICollection<UserInventory> InventoryItems { get; private set; } = [];
        public ICollection<ActiveUserEffect> ActiveUserEffects { get; private set; } = [];
        public ICollection<FinanceCategory> FinanceCategories { get; private set; } = [];
        public ICollection<FinanceTransaction> FinanceTransactions { get; private set; } = [];
        public ICollection<Budget> Budgets { get; private set; } = [];
        public ICollection<RecurringTransaction> RecurringTransactions { get; private set; } = [];
        public ICollection<Exercise> Exercises { get; private set; } = [];
        public ICollection<WorkoutRoutine> WorkoutRoutines { get; private set; } = [];
        public ICollection<WorkoutSession> WorkoutSessions { get; private set; } = [];
        public ICollection<Supplement> Supplements { get; private set; } = [];
        public ICollection<SupplementIntake> SupplementIntakes { get; private set; } = [];
        public ICollection<Notebook> Notebooks { get; private set; } = [];

        public UserProfile() { }
        public UserProfile(Account account, string nickname, string timeZone = "Etc/Utc")
        {
            Account = account ?? throw new InvalidArgumentException("Account cannot be null.");
            TimeZone = DateTimeZoneProviders.Tzdb.GetZoneOrNull(timeZone)?.Id
                ?? throw new Exceptions.InvalidTimeZoneException(Id, timeZone);
            Nickname = nickname ?? throw new InvalidArgumentException("Nickname cannot be null.");
        }

        public void UpdateTimeZone(string? timeZone)
        {
            if (string.IsNullOrWhiteSpace(timeZone))
                throw new InvalidArgumentException("TimeZone cannot be null or whitespace.");
            TimeZone = DateTimeZoneProviders.Tzdb.GetZoneOrNull(timeZone)?.Id
                ?? throw new Exceptions.InvalidTimeZoneException(Id, timeZone);
        }

        public void WipeoutData()
        {
            Bio = null;
            TotalXp = 0;
            Coins = 0;
            CurrentAvatarUrl = null;
            UploadedAvatarUrl = null;
            FriendsCount = 0;

            // Stats for quests
            CompletedQuests = 0;
            CompletedDailyQuests = 0;
            CompletedWeeklyQuests = 0;
            CompletedMonthlyQuests = 0;
            TotalQuests = 0;
            ExistingQuests = 0;
            CurrentlyCompletedExistingQuests = 0;
            EverCompletedExistingQuests = 0;

            // Stats for goals
            CompletedGoals = 0;
            ExpiredGoals = 0;
            TotalGoals = 0;
            ActiveGoals = 0;

            MaintainedThrough = null;

            Labels.Clear();
            Quests.Clear();
            QuestCompletions.Clear();
            UserProfile_Badges.Clear();
            Notifications.Clear();
            SentFriendInvitations.Clear();
            ReceivedFriendInvitations.Clear();
            SentBlocks.Clear();
            FriendshipsAsUser1.Clear();
            FriendshipsAsUser2.Clear();
            InventoryItems.Clear();
            ActiveUserEffects.Clear();
            // Finance, workouts and supplements are not cleared here: their FKs are NoAction, so the handler
            // bulk-deletes them via IUserProfileRepository.DeleteModuleDataAsync before calling this.
        }

        public void UpdateCurrency(string currency)
        {
            if (!SupportedCurrencies.IsSupported(currency))
                throw new InvalidArgumentException($"Currency '{currency}' is not supported.");
            Currency = currency.Trim().ToUpperInvariant();
        }

        /// <summary>
        /// Sets the unit logged weights are read in. Deliberately does not convert anything already stored —
        /// same call as <see cref="UpdateCurrency"/>, and the module docs state it as a contract line.
        /// </summary>
        public void UpdateWeightUnit(string weightUnit)
        {
            if (!SupportedWeightUnits.IsSupported(weightUnit))
                throw new InvalidArgumentException($"Weight unit '{weightUnit}' is not supported.");
            WeightUnit = weightUnit.Trim().ToLowerInvariant();
        }

        /// <summary>
        /// Applies the payout for one completed quest period. Coins moved inside this method (they used to
        /// be handed out on every tap, including ones that earned no XP, which made complete/uncomplete a
        /// coin farm); the caller only reaches here once per period, ever.
        /// </summary>
        /// <summary>
        /// Sets the day the user's week begins on. Like <see cref="UpdateCurrency"/> and
        /// <see cref="UpdateWeightUnit"/>, it does not rewrite anything already stored — existing week
        /// periods keep the boundaries they were generated with.
        /// </summary>
        public void UpdateWeekStartsOn(DayOfWeek weekStartsOn)
        {
            if (!Enum.IsDefined(weekStartsOn))
                throw new InvalidArgumentException("WeekStartsOn must be a valid day of the week.");

            WeekStartsOn = weekStartsOn;
        }

        public void ApplyQuestPeriodCompletion(
            QuestReward reward,
            int goalBonusXp,
            bool isGoalCompleted,
            bool isFirstTimeCompleted,
            PeriodUnitEnum unit)
        {
            if (!reward.IsNothing)
                CompletedQuests++;

            TotalXp += reward.Xp + goalBonusXp;
            Coins += reward.Coins;

            if (isFirstTimeCompleted)
                EverCompletedExistingQuests++;

            if (isGoalCompleted)
                CompletedGoals++;

            CurrentlyCompletedExistingQuests++;

            switch (unit)
            {
                case PeriodUnitEnum.Day:
                    CompletedDailyQuests++;
                    break;
                case PeriodUnitEnum.Week:
                    CompletedWeeklyQuests++;
                    break;
                case PeriodUnitEnum.Month:
                    CompletedMonthlyQuests++;
                    break;
            }
        }

        /// <summary>
        /// Undoes the counters when a period drops back below its target. XP and coins are deliberately not
        /// reclaimed — see <see cref="Models.QuestOccurrence.RewardGrantedAt"/>.
        /// </summary>
        public void RevertQuestPeriodCompletion(PeriodUnitEnum unit)
        {
            CurrentlyCompletedExistingQuests = Math.Max(CurrentlyCompletedExistingQuests - 1, 0);

            switch (unit)
            {
                case PeriodUnitEnum.Day:
                    CompletedDailyQuests = Math.Max(CompletedDailyQuests - 1, 0);
                    break;
                case PeriodUnitEnum.Week:
                    CompletedWeeklyQuests = Math.Max(CompletedWeeklyQuests - 1, 0);
                    break;
                case PeriodUnitEnum.Month:
                    CompletedMonthlyQuests = Math.Max(CompletedMonthlyQuests - 1, 0);
                    break;
            }
        }

        public void UpdateAfterQuestDeletion(
            bool isQuestEverCompleted,
            bool isQuestActiveGoal)
        {
            ExistingQuests = Math.Max(ExistingQuests - 1, 0);
            if (isQuestEverCompleted)
                EverCompletedExistingQuests = Math.Max(EverCompletedExistingQuests - 1, 0);
            if (isQuestActiveGoal)
                ActiveGoals = Math.Max(ActiveGoals - 1, 0);
        }

        public void UpdateAfterQuestCreation()
        {
            ExistingQuests++;
            TotalQuests++;
            TotalXp += 2;
        }

        public void UpdateAfterUserGoalCreation()
        {
            ActiveGoals++;
            TotalGoals++;
            TotalXp += 2;
        }

        public void UpdateNickname(string nickname)
        {
            if (string.IsNullOrWhiteSpace(nickname))
                throw new InvalidArgumentException("Nickname cannot be null or whitespace.");
            Nickname = nickname;
        }

        public void UpdateBio(string? bio)
        {
            if (bio != null && bio.Length > 30)
                throw new InvalidArgumentException("Bio cannot exceed 30 characters.");
            Bio = bio;
        }

        public void IncrementExpiredGoals(int count)
        {
            if (count <= 0)
                return;

            ExpiredGoals += count;
            ActiveGoals = Math.Max(ActiveGoals - count, 0);
        }

        public int ExpireGoals(DateTime nowUtc)
        {
            int expiredCount = 0;
            foreach (var goal in UserGoals)
            {
                if (goal.Expire(nowUtc))
                    expiredCount++;
            }
            IncrementExpiredGoals(expiredCount);
            return expiredCount;
        }

        /// <summary>
        /// Projects a UTC instant onto this user's local calendar date. This is the single place
        /// where "what day is it for this user" is decided — quest occurrence periods are calendar
        /// facts, so every period boundary is derived through here.
        /// </summary>
        public DateOnly LocalDateOn(DateTime instantUtc)
        {
            try
            {
                return LocalCalendar.LocalDateOn(TimeZone, instantUtc);
            }
            catch (InvalidArgumentException)
            {
                throw new Exceptions.InvalidTimeZoneException(Id, TimeZone);
            }
        }

        /// <summary>True when the once-a-day maintenance pass has not yet run for the user's local today.</summary>
        public bool NeedsMaintenanceOn(DateOnly today) => MaintainedThrough != today;

        /// <summary>
        /// The per-user, once-a-local-day pass that keeps derived state honest: materialize the quest
        /// periods that have come due, refresh the statistics cache, expire goals, and recompute the
        /// "currently completed" counter.
        /// <para>
        /// This exists because the API is hosted with no always-on process — an app pool that shuts down
        /// after fifteen idle minutes cannot be relied on to run a timer. Making the work request-driven and
        /// idempotent removes the dependency on a scheduler entirely. It replaces the old
        /// <c>ResetQuests</c>, which had nothing left to reset once completion became derived.
        /// </para>
        /// <para>Requires <see cref="Quests"/> loaded with their occurrences, and <see cref="UserGoals"/>.</para>
        /// </summary>
        public int RunDailyMaintenance(DateTime nowUtc)
        {
            var today = LocalDateOn(nowUtc);

            if (!NeedsMaintenanceOn(today))
                return 0;

            int generated = 0;

            foreach (var quest in Quests)
            {
                generated += quest.GenerateMissingPeriodsOn(today);
                quest.RecalculateStatistics(today);
            }

            ExpireGoals(nowUtc);
            RecomputeCurrentlyCompletedQuests(today);

            MaintainedThrough = today;

            return generated;
        }

        /// <summary>
        /// Recomputes rather than adjusts: the counter is a cache of "how many of my quests are done right
        /// now", and deriving it from the periods is both simpler and self-healing.
        /// </summary>
        public void RecomputeCurrentlyCompletedQuests(DateOnly today) =>
            CurrentlyCompletedExistingQuests = Quests.Count(q => q.IsCompletedOn(today));

        public void AwardBadge(Badge badge, DateTime utcNow)
        {
            if (UserProfile_Badges.Any(upb => upb.BadgeId == badge.Id))
                return; // Badge already awarded
            UserProfile_Badges.Add(new UserProfile_Badge(this, badge, utcNow));

            AddDomainEvent(new BadgeAwardedEvent(Id, badge));
        }

        public void IncreaseFriendsCount() => FriendsCount++;

        public void DecreaseFriendsCount() => FriendsCount = Math.Max(FriendsCount - 1, 0);

        public void PurchaseItem(ShopItem shopItem, int userLevel, DateTime nowUtc)
        {
            if (userLevel < shopItem.LevelRequirement)
                throw new PurchaseItemException("Insufficient level to purchase this item.");

            if (Coins < shopItem.Price)
                throw new PurchaseItemException("Insufficient funds.");

            var existingItem = InventoryItems.FirstOrDefault(ii => ii.ShopItemId == shopItem.Id);

            if (shopItem.IsUnique)
            {
                if (existingItem is not null)
                    throw new PurchaseItemException("You already own this item.");

                Coins -= shopItem.Price;
                var newItem = UserInventory.Create(Id, shopItem.Id, 1, nowUtc);
                InventoryItems.Add(newItem);
            }
            else
            {
                Coins -= shopItem.Price;

                if (existingItem is not null)
                {
                    existingItem.IncreaseQuantity(1);
                }
                else
                {
                    var newItem = UserInventory.Create(Id, shopItem.Id, 1, nowUtc);
                    InventoryItems.Add(newItem);
                }
            }
        }

        public void GrandItem(ShopItem item, DateTime utcNow)
        {
            var existingItem = InventoryItems.FirstOrDefault(ii => ii.ShopItemId == item.Id);
            if (item.IsUnique)
            {
                if (existingItem is null)
                {
                    InventoryItems.Add(UserInventory.Create(Id, item.Id, 1, utcNow));
                }
            }
            else
            {
                if (existingItem is not null)
                    existingItem.IncreaseQuantity(1);
                else
                    InventoryItems.Add(UserInventory.Create(Id, item.Id, 1, utcNow));
            }
        }

        public void UseConsumableItem(UserInventory item, DateTime utcNow)
        {
            if (item.ShopItem.Category != ShopItemsCategoryEnum.Consumables)
                throw new InvalidArgumentException("Only consumable items can be used.");

            if (item.ShopItem.Payload is not ConsumablePayload payload)
            {
                throw new InvalidArgumentException($"Item {item.ShopItem.Name} does not have valid consumable configuration.");
            }

            item.ConsumeItem();

            var activeEffectValues = new ActiveEffectValues
            {
                FlatValue = payload.FlatValue,
                Multiplier = payload.Multiplier
            };

            var expiresAt = payload.DurationMinutes.HasValue
                ? utcNow.AddMinutes(payload.DurationMinutes.Value)
                : (DateTime?)null;

            var activeEffect = ActiveUserEffect.Create(
                Id,
                item.ShopItemId,
                payload.EffectType,
                expiresAt,
                payload.UsageCount,
                activeEffectValues);

            ActiveUserEffects.Add(activeEffect);
        }

        public void UploadAvatar(string newCloudinaryId)
        {
            UploadedAvatarUrl = newCloudinaryId;
            CurrentAvatarUrl = newCloudinaryId;

            UnequipActiveShopAvatarHelper();
        }

        public void EquipAvatar(UserInventory inventoryItem)
        {
            if (inventoryItem.ShopItem.Category != ShopItemsCategoryEnum.Avatars)
                throw new InvalidArgumentException("Wrong item category for avatar.");

            UnequipActiveShopAvatarHelper();

            inventoryItem.Equip();

            // Point to the Shop Item URL
            CurrentAvatarUrl = inventoryItem.ShopItem.ImageUrl;
        }

        // This method is called by the Handler when the user explicitly clicks "Unequip"
        public void UnequipAvatar(UserInventory inventoryItem)
        {
            if (inventoryItem.ShopItem.Category != ShopItemsCategoryEnum.Avatars)
                throw new InvalidArgumentException("Wrong item category for avatar.");

            inventoryItem.Unequip();

            // Logic: Restore the face beneath the mask
            CurrentAvatarUrl = UploadedAvatarUrl;
        }

        private void UnequipActiveShopAvatarHelper()
        {
            var activeAvatar = InventoryItems
                .FirstOrDefault(ii => ii.IsActive && ii.ShopItem.Category == ShopItemsCategoryEnum.Avatars);

            activeAvatar?.Unequip();
        }
    }
}