using Application.Notebooks.Dtos;
using Domain.Enums;
using Domain.ValueObjects;

namespace Application.Notebooks.Commands.AppendNotebookEntry
{
    /// <summary>One new entry, added at the end — quick add from the widget. A new entry has no id.</summary>
    public record AppendNotebookEntryRequest(
        NotebookEntryKindEnum Kind,
        string? Title = null,
        NotebookEntryBody? Body = null,
        bool IsChecked = false,
        int Indent = 0)
    {
        public NotebookEntryInput ToInput() => new(Kind, Title, Body, IsChecked, Indent);
    }
}
