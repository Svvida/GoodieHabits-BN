using Application.Notebooks.Common;
using Application.Notebooks.Dtos;
using Domain.Interfaces;
using MapsterMapper;
using MediatR;
using NodaTime;

namespace Application.Notebooks.Commands.ReplaceNotebookEntries
{
    /// <summary>
    /// The editor's save: add, edit, delete, indent and reorder in one idempotent call. All-or-nothing — the
    /// aggregate validates every entry before changing any, and an id that isn't an entry of this notebook is
    /// a 404, never silently created.
    /// </summary>
    public class ReplaceNotebookEntriesCommandHandler(IUnitOfWork unitOfWork, IMapper mapper, IClock clock)
        : IRequestHandler<ReplaceNotebookEntriesCommand, NotebookDto>
    {
        public async Task<NotebookDto> Handle(ReplaceNotebookEntriesCommand request, CancellationToken cancellationToken)
        {
            var notebook = await NotebookLoader
                .LoadOwnedAsync(unitOfWork, request.NotebookId, request.UserProfileId, cancellationToken)
                .ConfigureAwait(false);

            notebook.ReplaceEntries(
                request.Entries.Select(e => e.ToDraft()).ToList(),
                clock.GetCurrentInstant().ToDateTimeUtc());

            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return mapper.Map<NotebookDto>(notebook);
        }
    }
}
