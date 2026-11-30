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
            int userProfileId,
            bool? archived,
            IReadOnlyCollection<string> searchTerms,
            int previewEntryCount,
            CancellationToken cancellationToken = default)
        {
            var query = _context.Notebooks
                .AsNoTracking()
                .Where(n => n.UserProfileId == userProfileId);

            if (archived is { } isArchived)
                query = query.Where(n => n.IsArchived == isArchived);

            // Every term must match somewhere in the notebook — "pościel 30" finds the wash catalog even though
            // the words sit in the title and in an entry. LIKE over SearchText, never the JSON body (which would
            // match key names). The column collation decides case/accent sensitivity; EF escapes LIKE wildcards.
            foreach (var term in searchTerms)
                query = query.Where(n => n.Title.Contains(term) || n.Entries.Any(e => e.SearchText.Contains(term)));

            // One query: counts are aggregates and the preview is a per-notebook TOP n, so only those n bodies
            // leave the database — never the whole notebook.
            return await query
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
                    n.Entries.Count(e => e.IsChecked),
                    // Ticked items last, so a list with its done items on top doesn't preview as finished.
                    n.Entries.OrderBy(e => e.IsChecked).ThenBy(e => e.Position).Take(previewEntryCount).ToList()))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
