using Application.Common.Interfaces;
using Application.Quests.Dtos;

namespace Application.Quests.Queries.GetQuests
{
    /// <summary>All of a user's quests, optionally narrowed to one schedule unit.</summary>
    /// <param name="Unit">"None", "Day", "Week", "Month" or "Year".</param>
    public record GetQuestsQuery(int UserProfileId, string? Unit = null) : IQuery<IEnumerable<QuestDetailsDto>>;
}
