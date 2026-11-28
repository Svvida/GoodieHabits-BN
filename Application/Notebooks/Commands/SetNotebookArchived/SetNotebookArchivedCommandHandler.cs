using Application.Notebooks.Common;
using Application.Notebooks.Dtos;
using Domain.Interfaces;
using MapsterMapper;
using MediatR;

namespace Application.Notebooks.Commands.SetNotebookArchived
{
    /// <summary>
    /// Moves a notebook between the main grid and the archive (<c>GET ?archived=true</c>). Idempotent. The
    /// position is kept, so unarchiving puts it back where it was.
    /// </summary>
    public class SetNotebookArchivedCommandHandler(IUnitOfWork unitOfWork, IMapper mapper)
        : IRequestHandler<SetNotebookArchivedCommand, NotebookDto>
    {
        public async Task<NotebookDto> Handle(SetNotebookArchivedCommand request, CancellationToken cancellationToken)
        {
            var notebook = await NotebookLoader
                .LoadOwnedAsync(unitOfWork, request.NotebookId, request.UserProfileId, cancellationToken)
                .ConfigureAwait(false);

            notebook.SetArchived(request.IsArchived);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return mapper.Map<NotebookDto>(notebook);
        }
    }
}
