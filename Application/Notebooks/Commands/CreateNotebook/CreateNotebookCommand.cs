using Application.Common.Interfaces;
using Application.Notebooks.Dtos;
using Domain.Enums;

namespace Application.Notebooks.Commands.CreateNotebook
{
    public record CreateNotebookCommand(
        string Title,
        NotebookKindEnum Kind,
        string? ColorHex,
        IReadOnlyList<NotebookEntryInput> Entries,
        int UserProfileId) : ICommand<NotebookDto>;
}
