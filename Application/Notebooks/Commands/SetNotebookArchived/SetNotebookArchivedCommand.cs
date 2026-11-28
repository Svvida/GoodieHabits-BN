using Application.Common.Interfaces;
using Application.Notebooks.Dtos;

namespace Application.Notebooks.Commands.SetNotebookArchived
{
    public record SetNotebookArchivedCommand(int NotebookId, bool IsArchived, int UserProfileId) : ICommand<NotebookDto>;
}
