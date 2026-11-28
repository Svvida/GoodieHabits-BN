using Application.Common.Interfaces;
using Application.Notebooks.Dtos;

namespace Application.Notebooks.Commands.SetNotebookPinned
{
    public record SetNotebookPinnedCommand(int NotebookId, bool IsPinned, int UserProfileId) : ICommand<NotebookDto>;
}
