using Domain.Exceptions;
using Domain.Interfaces;
using MediatR;

namespace Application.Notebooks.Commands.ReorderNotebooks
{
    /// <summary>
    /// Full replacement of the notebook ordering: the index in the list becomes the position.
    /// <para>
    /// The list must name exactly the user's notebooks. A partial list would leave the unlisted ones with
    /// positions that collide with the new ones, and a stale list (a notebook created or deleted since the
    /// client last loaded) means the client is reordering something it hasn't seen — both are a 400, and the
    /// client reloads.
    /// </para>
    /// </summary>
    public class ReorderNotebooksCommandHandler(IUnitOfWork unitOfWork)
        : IRequestHandler<ReorderNotebooksCommand, Unit>
    {
        public async Task<Unit> Handle(ReorderNotebooksCommand request, CancellationToken cancellationToken)
        {
            var notebooks = await unitOfWork.Notebooks
                .GetUserNotebooksAsync(request.UserProfileId, cancellationToken)
                .ConfigureAwait(false);

            var byId = notebooks.ToDictionary(n => n.Id);
            if (request.NotebookIds.Count != byId.Count || !request.NotebookIds.All(byId.ContainsKey))
                throw new InvalidArgumentException("NotebookIds must list each of your notebooks exactly once, archived ones included.");

            for (var i = 0; i < request.NotebookIds.Count; i++)
                byId[request.NotebookIds[i]].SetPosition(i);

            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return Unit.Value;
        }
    }
}
