using Domain.Enums;

namespace Application.Notebooks.Dtos
{
    /// <summary>
    /// A whole notebook — what every notebook write returns, so the client repaints from one response.
    /// <see cref="Entries"/> are in order; there is no position field, the array index is the order.
    /// </summary>
    public class NotebookDto
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public NotebookKindEnum Kind { get; set; }
        public string? ColorHex { get; set; }
        public bool IsPinned { get; set; }
        public bool IsArchived { get; set; }
        public List<NotebookEntryDto> Entries { get; set; } = [];
    }
}
