namespace Domain.Enums
{
    /// <summary>
    /// The shape of one entry — decides which <see cref="Domain.ValueObjects.NotebookEntryBody"/> it carries.
    /// New kinds are appended.
    /// </summary>
    public enum NotebookEntryKindEnum
    {
        /// <summary>Markdown text. Body: <c>RichTextBody</c> (required).</summary>
        RichText,

        /// <summary>A tickable item. Body: <c>ChecklistItemBody</c> (optional).</summary>
        ChecklistItem,

        /// <summary>An item with label/value fields. Body: <c>CatalogItemBody</c> (optional).</summary>
        CatalogItem,

        /// <summary>A heading that groups the entries after it. Title only, no body.</summary>
        Section,
    }
}
