using Domain.Enums;
using Domain.ValueObjects;

namespace Application.Notebooks.Dtos
{
    public class NotebookEntryDto
    {
        /// <summary>Stable across edits — the tick endpoint and the widget address an entry by it.</summary>
        public int Id { get; set; }
        public NotebookEntryKindEnum Kind { get; set; }
        public string? Title { get; set; }

        /// <summary>0, or 1 for an item that sits under the item above it.</summary>
        public int Indent { get; set; }

        public bool IsChecked { get; set; }
        public DateTime? CheckedAt { get; set; }

        /// <summary>
        /// The kind-specific content, serialized with a <c>type</c> discriminator (<c>RichText</c>,
        /// <c>ChecklistItem</c>, <c>CatalogItem</c>); null for a section or a plain item.
        /// </summary>
        public NotebookEntryBody? Body { get; set; }
    }
}
