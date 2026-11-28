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
        /// The grid: the user's archived or non-archived notebooks, pinned first, then by position, each with its
        /// counts and its first <paramref name="previewEntryCount"/> entries. Read-only.
        /// </summary>
        Task<List<NotebookSummary>> GetSummariesAsync(
            int userProfileId, bool archived, int previewEntryCount, CancellationToken cancellationToken = default);
    }
}
