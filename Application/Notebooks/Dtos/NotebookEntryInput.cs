using Domain.Enums;
using Domain.ValueObjects;

namespace Application.Notebooks.Dtos
{
    /// <summary>
    /// One entry as the client sends it. In a full replacement, <see cref="Id"/> set means "update that entry",
    /// absent means "create one". There is no position — the index in the array is the order.
    /// <para>
    /// <see cref="Body"/> is the domain body hierarchy itself; its <c>type</c> discriminator must agree with
    /// <see cref="Kind"/>.
    /// </para>
    /// </summary>
    public record NotebookEntryInput(
        NotebookEntryKindEnum Kind,
        string? Title = null,
        NotebookEntryBody? Body = null,
        bool IsChecked = false,
        int Indent = 0,
        int? Id = null)
    {
        public NotebookEntryDraft ToDraft() => new(Kind, Title, Body, IsChecked, Indent, Id);
    }
}
