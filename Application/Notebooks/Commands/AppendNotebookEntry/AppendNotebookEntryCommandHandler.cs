using Application.Notebooks.Common;
using Application.Notebooks.Dtos;
using Domain.Interfaces;
using MapsterMapper;
using MediatR;
using NodaTime;

namespace Application.Notebooks.Commands.AppendNotebookEntry
{
    /// <summary>
    /// Adds one entry at the end. Not idempotent: a retry after a lost response adds the item twice — accepted
    /// (rare, visible, one tap to delete; docs/notebooks-module-plan.md §2, "Offline is the client's job").
    /// </summary>
    public class AppendNotebookEntryCommandHandler(IUnitOfWork unitOfWork, IMapper mapper, IClock clock)
        : IRequestHandler<AppendNotebookEntryCommand, NotebookDto>
    {
        public async Task<NotebookDto> Handle(AppendNotebookEntryCommand request, CancellationToken cancellationToken)
        {
            var notebook = await NotebookLoader
                .LoadOwnedAsync(unitOfWork, request.NotebookId, request.UserProfileId, cancellationToken)
                .ConfigureAwait(false);

            notebook.AppendEntry(request.Entry.ToDraft(), clock.GetCurrentInstant().ToDateTimeUtc());
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return mapper.Map<NotebookDto>(notebook);
        }
    }
}
