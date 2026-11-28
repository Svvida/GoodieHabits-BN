using Domain.Interfaces.Domain.Interfaces;
using Domain.Models;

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
    }
}
