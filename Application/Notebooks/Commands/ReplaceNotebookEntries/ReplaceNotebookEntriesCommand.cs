using Application.Common.Interfaces;
using Application.Notebooks.Dtos;

namespace Application.Notebooks.Commands.ReplaceNotebookEntries
{
    public record ReplaceNotebookEntriesCommand(
        int NotebookId,
        IReadOnlyList<NotebookEntryInput> Entries,
        int UserProfileId) : ICommand<NotebookDto>;
}
