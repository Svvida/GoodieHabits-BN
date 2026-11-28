using Application.Common.Interfaces;
using Application.Notebooks.Dtos;

namespace Application.Notebooks.Queries.GetNotebooks
{
    /// <summary><paramref name="Archived"/> picks the main grid (false) or the archive (true), Keep-style.</summary>
    public record GetNotebooksQuery(int UserProfileId, bool Archived) : IQuery<IEnumerable<NotebookSummaryDto>>;
}
