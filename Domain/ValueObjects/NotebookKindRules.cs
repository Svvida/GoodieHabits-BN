using Domain.Enums;

namespace Domain.ValueObjects
{
    /// <summary>
    /// Which entry kinds each notebook kind accepts — the one place this table lives; the entity guards and
    /// the validators both read it. <c>RichText</c> and <c>Section</c> are allowed everywhere so a list can
    /// carry a prose note or a heading.
    /// </summary>
    public static class NotebookKindRules
    {
        public static bool Allows(NotebookKindEnum notebookKind, NotebookEntryKindEnum entryKind) => entryKind switch
        {
            NotebookEntryKindEnum.RichText or NotebookEntryKindEnum.Section => true,
            NotebookEntryKindEnum.ChecklistItem => notebookKind == NotebookKindEnum.Checklist,
            NotebookEntryKindEnum.CatalogItem => notebookKind == NotebookKindEnum.Catalog,
            _ => false,
        };

        /// <summary>Only checklist items can be ticked.</summary>
        public static bool IsCheckable(NotebookEntryKindEnum entryKind) => entryKind == NotebookEntryKindEnum.ChecklistItem;

        /// <summary>Only items can be indented; text and headings always sit at the top level.</summary>
        public static bool IsIndentable(NotebookEntryKindEnum entryKind)
            => entryKind is NotebookEntryKindEnum.ChecklistItem or NotebookEntryKindEnum.CatalogItem;

        /// <summary>A title is optional on text (the body is the content) and required on everything else.</summary>
        public static bool RequiresTitle(NotebookEntryKindEnum entryKind) => entryKind != NotebookEntryKindEnum.RichText;
    }
}
