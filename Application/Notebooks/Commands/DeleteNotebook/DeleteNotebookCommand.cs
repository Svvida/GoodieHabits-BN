using Application.Common.Interfaces;

namespace Application.Notebooks.Commands.DeleteNotebook
{
    public record DeleteNotebookCommand(int NotebookId, int UserProfileId) : ICommand;
}
