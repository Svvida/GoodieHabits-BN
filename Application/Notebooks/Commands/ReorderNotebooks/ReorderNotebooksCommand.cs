using Application.Common.Interfaces;

namespace Application.Notebooks.Commands.ReorderNotebooks
{
    public record ReorderNotebooksCommand(IReadOnlyList<int> NotebookIds, int UserProfileId) : ICommand;
}
