namespace Application.Notebooks.Commands.ReorderNotebooks
{
    /// <summary>
    /// Every one of the user's notebook ids — archived included — in the new order. Pinned-first is a display
    /// rule applied on read, so pinned notebooks are ordered here like any other.
    /// </summary>
    public record ReorderNotebooksRequest(IReadOnlyList<int> NotebookIds);
}
