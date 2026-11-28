using Application.Notebooks.Common;
using Application.Notebooks.Dtos;
using Domain.Interfaces;
using MapsterMapper;
using MediatR;

namespace Application.Notebooks.Commands.SetNotebookPinned
{
    /// <summary>Idempotent: carries the desired state, so a replayed request is harmless.</summary>
    public class SetNotebookPinnedCommandHandler(IUnitOfWork unitOfWork, IMapper mapper)
        : IRequestHandler<SetNotebookPinnedCommand, NotebookDto>
    {
        public async Task<NotebookDto> Handle(SetNotebookPinnedCommand request, CancellationToken cancellationToken)
        {
            var notebook = await NotebookLoader
                .LoadOwnedAsync(unitOfWork, request.NotebookId, request.UserProfileId, cancellationToken)
                .ConfigureAwait(false);

            notebook.SetPinned(request.IsPinned);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return mapper.Map<NotebookDto>(notebook);
        }
    }
}
