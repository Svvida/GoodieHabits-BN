using Domain.Enums;
using Domain.Interfaces.Repositories;
using Domain.Models;
using Domain.ValueObjects;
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

        public async Task<List<Notebook>> GetUserNotebooksAsync(int userProfileId, CancellationToken cancellationToken = default)
        {
            return await _context.Notebooks
                .Where(n => n.UserProfileId == userProfileId)
                .OrderBy(n => n.Position)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task<List<NotebookSummary>> GetSummariesAsync(
            int userProfileId, bool archived, int previewEntryCount, CancellationToken cancellationToken = default)
        {
            // One query: counts are aggregates and the preview is a per-notebook TOP n, so only those n bodies
            // leave the database — never the whole notebook.
            return await _context.Notebooks
                .AsNoTracking()
                .Where(n => n.UserProfileId == userProfileId && n.IsArchived == archived)
                .OrderByDescending(n => n.IsPinned)
                .ThenBy(n => n.Position)
                .ThenBy(n => n.Id)
                .Select(n => new NotebookSummary(
                    n.Id,
                    n.Title,
                    n.Kind,
                    n.ColorHex,
                    n.IsPinned,
                    n.IsArchived,
                    n.Position,
                    n.Entries.Count(),
                    n.Entries.Count(e => e.Kind == NotebookEntryKindEnum.ChecklistItem && !e.IsChecked),
                    n.Entries.OrderBy(e => e.Position).Take(previewEntryCount).ToList()))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
