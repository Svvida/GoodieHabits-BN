using Application.Notebooks.Common;
using Application.Notebooks.Dtos;
using Domain.Interfaces;
using MapsterMapper;
using MediatR;
using NodaTime;

namespace Application.Notebooks.Commands.SetNotebookEntryChecked
{
    /// <summary>
    /// The tick. Idempotent — it carries the desired state, and re-checking keeps the original
    /// <c>CheckedAt</c> — so an offline queue can replay it safely.
    /// </summary>
    public class SetNotebookEntryCheckedCommandHandler(IUnitOfWork unitOfWork, IMapper mapper, IClock clock)
        : IRequestHandler<SetNotebookEntryCheckedCommand, NotebookDto>
    {
        public async Task<NotebookDto> Handle(SetNotebookEntryCheckedCommand request, CancellationToken cancellationToken)
        {
            var notebook = await NotebookLoader
                .LoadOwnedAsync(unitOfWork, request.NotebookId, request.UserProfileId, cancellationToken)
                .ConfigureAwait(false);

            notebook.SetEntryChecked(request.EntryId, request.IsChecked, clock.GetCurrentInstant().ToDateTimeUtc());
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return mapper.Map<NotebookDto>(notebook);
        }
    }
}
