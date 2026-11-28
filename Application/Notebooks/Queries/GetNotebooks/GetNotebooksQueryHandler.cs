using Application.Notebooks.Common;
using Application.Notebooks.Dtos;
using Domain.Interfaces;
using MapsterMapper;
using MediatR;

namespace Application.Notebooks.Queries.GetNotebooks
{
    /// <summary>
    /// The grid (or search results): pinned first, then manual order, each card with counts and a short preview.
    /// Only the first <see cref="NotebookPreview.EntryCount"/> entry bodies per notebook are read, and long
    /// markdown is cut.
    /// </summary>
    public class GetNotebooksQueryHandler(IUnitOfWork unitOfWork, IMapper mapper)
        : IRequestHandler<GetNotebooksQuery, IEnumerable<NotebookSummaryDto>>
    {
        public async Task<IEnumerable<NotebookSummaryDto>> Handle(GetNotebooksQuery request, CancellationToken cancellationToken)
        {
            var terms = NotebookSearch.Terms(request.Search);

            // Unspecified archive filter: the main grid when browsing, everything when searching.
            var archived = request.Archived ?? (terms.Count > 0 ? null : false);

            var summaries = await unitOfWork.Notebooks
                .GetSummariesAsync(request.UserProfileId, archived, terms, NotebookPreview.EntryCount, cancellationToken)
                .ConfigureAwait(false);

            var cards = summaries.Select(mapper.Map<NotebookSummaryDto>).ToList();
            foreach (var entry in cards.SelectMany(c => c.Preview))
                entry.Body = NotebookPreview.Truncate(entry.Body);

            return cards;
        }
    }
}
