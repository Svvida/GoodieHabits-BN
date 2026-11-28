using Application.Notebooks.Dtos;

namespace Application.Notebooks.Commands.ReplaceNotebookEntries
{
    /// <summary>
    /// The notebook's whole entry list, in order. Entries with an <c>id</c> are updated in place, entries
    /// without one are created, and existing entries left out are <b>deleted</b> — so an empty array clears
    /// the notebook. Always send the full list.
    /// </summary>
    public record ReplaceNotebookEntriesRequest(IReadOnlyList<NotebookEntryInput> Entries);
}
