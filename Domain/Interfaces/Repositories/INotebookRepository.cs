using Domain.Interfaces.Domain.Interfaces;
using Domain.Models;
using Domain.ValueObjects;

namespace Domain.Interfaces.Repositories
{
    /// <summary>Notebooks with their entries — entries are only reached through their aggregate.</summary>
    public interface INotebookRepository : IBaseRepository<Notebook>
    {
        /// <summary>
        /// The notebook with its entries in position order, or null when it doesn't exist <em>or belongs to
        /// someone else</em> — callers turn both into the same 404.
        /// </summary>
        Task<Notebook?> GetOwnedByIdAsync(int id, int userProfileId, bool asNoTracking, CancellationToken cancellationToken = default);

        Task<int> CountByUserAsync(int userProfileId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Every notebook of the user, archived included, <em>tracked and without entries</em> — for the writes
        /// that touch the whole ordering (create shifts the others down, reorder rewrites every position).
        /// </summary>
        Task<List<Notebook>> GetUserNotebooksAsync(int userProfileId, CancellationToken cancellationToken = default);

        /// <summary>
        /// The grid: the user's notebooks, pinned first, then by position, each with its counts and up to
        /// <paramref name="previewEntryCount"/> entries (unchecked first, then by position). Read-only.
        /// </summary>
        /// <param name="archived">Only archived (true) or only non-archived (false) notebooks; null for both.</param>
        /// <param name="searchTerms">
        /// Each term must occur (as a substring, under the database collation) in the notebook's title or in any of
        /// its entries' <c>SearchText</c>. Empty for no search.
        /// </param>
        Task<List<NotebookSummary>> GetSummariesAsync(
            int userProfileId,
            bool? archived,
            IReadOnlyCollection<string> searchTerms,
            int previewEntryCount,
            CancellationToken cancellationToken = default);
    }
}
