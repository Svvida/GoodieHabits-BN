using Application.Common.Interfaces;
using Application.Notebooks.Dtos;

namespace Application.Notebooks.Commands.SetNotebookEntryChecked
{
    public record SetNotebookEntryCheckedCommand(int NotebookId, int EntryId, bool IsChecked, int UserProfileId)
        : ICommand<NotebookDto>;
}
