using Application.Common.Interfaces;
using Application.Notebooks.Dtos;

namespace Application.Notebooks.Commands.AppendNotebookEntry
{
    public record AppendNotebookEntryCommand(int NotebookId, NotebookEntryInput Entry, int UserProfileId)
        : ICommand<NotebookDto>;
}
