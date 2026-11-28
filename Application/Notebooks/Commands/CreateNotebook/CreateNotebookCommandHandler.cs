using Application.Notebooks.Dtos;
using Domain.Exceptions;
using Domain.Interfaces;
using Domain.Models;
using Domain.ValueObjects;
using MapsterMapper;
using MediatR;
using NodaTime;

namespace Application.Notebooks.Commands.CreateNotebook
{
    /// <summary>
    /// Creates a notebook <b>at the top</b> of the user's grid (Keep behaviour): it takes position 0 and every
    /// other notebook, archived included, moves down one — in the same unit of work.
    /// </summary>
    public class CreateNotebookCommandHandler(IUnitOfWork unitOfWork, IMapper mapper, IClock clock)
        : IRequestHandler<CreateNotebookCommand, NotebookDto>
    {
        public async Task<NotebookDto> Handle(CreateNotebookCommand request, CancellationToken cancellationToken)
        {
            var existing = await unitOfWork.Notebooks
                .GetUserNotebooksAsync(request.UserProfileId, cancellationToken)
                .ConfigureAwait(false);

            if (existing.Count >= NotebookLimits.MaxNotebooksPerUser)
                throw new ConflictException($"You cannot have more than {NotebookLimits.MaxNotebooksPerUser} notebooks.");

            var notebook = Notebook.Create(request.UserProfileId, request.Title, request.Kind, request.ColorHex, position: 0);
            if (request.Entries.Count > 0)
            {
                notebook.ReplaceEntries(
                    request.Entries.Select(e => e.ToDraft()).ToList(),
                    clock.GetCurrentInstant().ToDateTimeUtc());
            }

            foreach (var other in existing)
                other.SetPosition(other.Position + 1);

            await unitOfWork.Notebooks.AddAsync(notebook, cancellationToken).ConfigureAwait(false);
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return mapper.Map<NotebookDto>(notebook);
        }
    }
}
