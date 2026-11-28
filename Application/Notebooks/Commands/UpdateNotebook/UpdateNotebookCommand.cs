using Application.Common.Interfaces;
using Application.Notebooks.Dtos;

namespace Application.Notebooks.Commands.UpdateNotebook
{
    public record UpdateNotebookCommand(int NotebookId, string Title, string? ColorHex, int UserProfileId)
        : ICommand<NotebookDto>;
}
