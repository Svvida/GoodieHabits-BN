using Application.Notebooks.Common;
using Domain.Interfaces;
using MediatR;

namespace Application.Notebooks.Commands.DeleteNotebook
{
    /// <summary>
    /// Hard delete; the entries cascade. The other notebooks keep their positions — the gap is invisible
    /// because positions are never exposed, and the next create or reorder renumbers anyway.
    /// </summary>
    public class DeleteNotebookCommandHandler(IUnitOfWork unitOfWork)
        : IRequestHandler<DeleteNotebookCommand, Unit>
    {
        public async Task<Unit> Handle(DeleteNotebookCommand request, CancellationToken cancellationToken)
        {
            var notebook = await NotebookLoader
                .LoadOwnedAsync(unitOfWork, request.NotebookId, request.UserProfileId, cancellationToken)
                .ConfigureAwait(false);

            unitOfWork.Notebooks.Remove(notebook);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return Unit.Value;
        }
    }
}
