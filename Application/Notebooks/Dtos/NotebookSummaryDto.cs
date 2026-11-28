using Domain.Enums;

namespace Application.Notebooks.Dtos
{
    /// <summary>
    /// One card of the notebook grid, Keep-style. The same shape feeds a "pinned notes" widget, so there is
    /// no dedicated widget endpoint.
    /// </summary>
    public class NotebookSummaryDto
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public NotebookKindEnum Kind { get; set; }
        public string? ColorHex { get; set; }
        public bool IsPinned { get; set; }
        public bool IsArchived { get; set; }
        public int EntryCount { get; set; }

        /// <summary>Unchecked checklist items; 0 for notes and catalogs.</summary>
        public int UncheckedCount { get; set; }

        /// <summary>
        /// The first <see cref="Common.NotebookPreview.EntryCount"/> entries, in order. RichText markdown is cut
        /// to <see cref="Common.NotebookPreview.MarkdownLength"/> characters — open the notebook for the rest.
        /// </summary>
        public List<NotebookEntryDto> Preview { get; set; } = [];
    }
}
