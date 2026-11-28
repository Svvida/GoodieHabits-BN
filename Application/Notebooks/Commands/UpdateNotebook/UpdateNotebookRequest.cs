namespace Application.Notebooks.Commands.UpdateNotebook
{
    /// <summary>Full replacement of the notebook's own fields. A null <see cref="ColorHex"/> resets to the default colour.</summary>
    public record UpdateNotebookRequest(string Title, string? ColorHex = null);
}
