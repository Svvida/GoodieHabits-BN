using Domain.Enums;
using Domain.Models;

namespace Domain.ValueObjects
{
    /// <summary>
    /// One card of the notebook grid: metadata, counts and the first few entries — loaded by a projection so
    /// listing notebooks never pulls every entry body (docs/notebooks-module-plan.md §4, "the list returns
    /// previews"). <paramref name="PreviewEntries"/> are detached, in position order.
    /// </summary>
    public sealed record NotebookSummary(
        int Id,
        string Title,
        NotebookKindEnum Kind,
        string? ColorHex,
        bool IsPinned,
        bool IsArchived,
        int Position,
        int EntryCount,
        int UncheckedCount,
        IReadOnlyList<NotebookEntry> PreviewEntries);
}
