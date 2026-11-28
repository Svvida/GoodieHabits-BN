using Application.Notebooks.Dtos;
using Domain.Exceptions;
using Domain.Interfaces;
using MapsterMapper;
using MediatR;

namespace Application.Notebooks.Queries.GetNotebookById
{
    /// <summary>The whole notebook — the editor, and a single-notebook widget.</summary>
    public class GetNotebookByIdQueryHandler(IUnitOfWork unitOfWork, IMapper mapper)
        : IRequestHandler<GetNotebookByIdQuery, NotebookDto>
    {
        public async Task<NotebookDto> Handle(GetNotebookByIdQuery request, CancellationToken cancellationToken)
        {
            var notebook = await unitOfWork.Notebooks
                .GetOwnedByIdAsync(request.NotebookId, request.UserProfileId, asNoTracking: true, cancellationToken)
                .ConfigureAwait(false)
                ?? throw new NotFoundException($"Notebook with ID {request.NotebookId} not found.");

            return mapper.Map<NotebookDto>(notebook);
        }
    }
}
