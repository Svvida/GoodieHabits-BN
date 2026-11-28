namespace Domain.ValueObjects
{
    /// <summary>
    /// Bounds shared by the notebook entity guards and the FluentValidation rules, so they can never drift
    /// apart — the <see cref="WorkoutLimits"/> pattern. They exist to protect a quota-capped shared database
    /// from a notes app's natural failure mode (pasted base64 images, runaway lists); they are generous for
    /// any real note.
    /// </summary>
    public static class NotebookLimits
    {
        public const int MaxNotebooksPerUser = 200;
        public const int MaxEntriesPerNotebook = 500;

        public const int NotebookTitleMaxLength = 100;
        public const int EntryTitleMaxLength = 200;

        /// <summary>Indentation is one level, Keep-style: an item can sit under the item above it.</summary>
        public const int MaxIndent = 1;

        public const int MarkdownMaxLength = 20_000;
        public const int ItemNoteMaxLength = 500;
        public const int UnitMaxLength = 20;
        public const decimal MaxQuantity = 1_000_000m;

        public const int MaxCatalogFields = 30;
        public const int CatalogFieldLabelMaxLength = 60;
        public const int CatalogFieldValueMaxLength = 500;
    }
}
