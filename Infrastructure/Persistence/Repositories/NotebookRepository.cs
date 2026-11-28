using Domain.Interfaces.Repositories;
using Domain.Models;
using Infrastructure.Persistence.Repositories.Common;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence.Repositories
{
    public class NotebookRepository(AppDbContext context)
        : BaseRepository<Notebook>(context), INotebookRepository
    {
        public async Task<Notebook?> GetOwnedByIdAsync(
            int id, int userProfileId, bool asNoTracking, CancellationToken cancellationToken = default)
        {
            var query = _context.Notebooks
                .Include(n => n.Entries.OrderBy(e => e.Position))
                .Where(n => n.Id == id && n.UserProfileId == userProfileId);

            if (asNoTracking)
                query = query.AsNoTracking();

            return await query.FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<int> CountByUserAsync(int userProfileId, CancellationToken cancellationToken = default)
        {
            return await _context.Notebooks
                .CountAsync(n => n.UserProfileId == userProfileId, cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
