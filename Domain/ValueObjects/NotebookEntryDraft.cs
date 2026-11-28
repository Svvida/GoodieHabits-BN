using Domain.Enums;

namespace Domain.ValueObjects
{
    /// <summary>
    /// The desired state of one entry, as the client sends it. <see cref="Id"/> set means "update this existing
    /// entry"; null means "create one". Position is deliberately absent — the index in the list is the order.
    /// </summary>
    public sealed record NotebookEntryDraft(
        NotebookEntryKindEnum Kind,
        string? Title,
        NotebookEntryBody? Body = null,
        bool IsChecked = false,
        int Indent = 0,
        int? Id = null);
}
