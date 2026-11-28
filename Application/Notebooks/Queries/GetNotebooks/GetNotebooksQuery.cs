using Application.Common.Interfaces;
using Application.Notebooks.Dtos;

namespace Application.Notebooks.Queries.GetNotebooks
{
    /// <summary>
    /// The grid, or search results in the same shape.
    /// <para>
    /// <paramref name="Archived"/> picks the main grid (false) or the archive (true), Keep-style. Left null it means
    /// "the main grid" — unless <paramref name="Search"/> is set, in which case it means "both", because a search
    /// should find a note wherever it was filed (each card carries <c>IsArchived</c> for grouping).
    /// </para>
    /// </summary>
    public record GetNotebooksQuery(int UserProfileId, bool? Archived = null, string? Search = null)
        : IQuery<IEnumerable<NotebookSummaryDto>>;
}
