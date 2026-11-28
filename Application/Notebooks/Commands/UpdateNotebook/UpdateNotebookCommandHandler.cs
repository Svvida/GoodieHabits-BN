using Application.Notebooks.Common;
using Application.Notebooks.Dtos;
using Domain.Interfaces;
using MapsterMapper;
using MediatR;

namespace Application.Notebooks.Commands.UpdateNotebook
{
    /// <summary>Title and colour. Kind is immutable; entries have their own endpoint.</summary>
    public class UpdateNotebookCommandHandler(IUnitOfWork unitOfWork, IMapper mapper)
        : IRequestHandler<UpdateNotebookCommand, NotebookDto>
    {
        public async Task<NotebookDto> Handle(UpdateNotebookCommand request, CancellationToken cancellationToken)
        {
            var notebook = await NotebookLoader
                .LoadOwnedAsync(unitOfWork, request.NotebookId, request.UserProfileId, cancellationToken)
                .ConfigureAwait(false);

            notebook.Rename(request.Title);
            notebook.SetColor(request.ColorHex);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return mapper.Map<NotebookDto>(notebook);
        }
    }
}
