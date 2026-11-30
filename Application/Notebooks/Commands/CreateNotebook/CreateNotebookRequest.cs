using Application.Notebooks.Dtos;
using Domain.Enums;

namespace Application.Notebooks.Commands.CreateNotebook
{
    /// <summary>
    /// <see cref="Entries"/> is optional quick capture — a note or a list created with its content in one call.
    /// <see cref="Kind"/> is fixed for the notebook's life; it defaults to <c>Note</c>. <see cref="Title"/> is
    /// optional — a quick note has none.
    /// </summary>
    public record CreateNotebookRequest(
        string? Title = null,
        NotebookKindEnum Kind = NotebookKindEnum.Note,
        string? ColorHex = null,
        IReadOnlyList<NotebookEntryInput>? Entries = null);
}
