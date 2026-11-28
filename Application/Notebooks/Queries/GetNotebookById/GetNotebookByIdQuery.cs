using Application.Common.Interfaces;
using Application.Notebooks.Dtos;

namespace Application.Notebooks.Queries.GetNotebookById
{
    public record GetNotebookByIdQuery(int NotebookId, int UserProfileId) : IQuery<NotebookDto>;
}
