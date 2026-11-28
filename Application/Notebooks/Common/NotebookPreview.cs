using Domain.ValueObjects;

namespace Application.Notebooks.Common
{
    /// <summary>How much of a notebook its grid card carries. Presentation bounds, not storage limits.</summary>
    public static class NotebookPreview
    {
        public const int EntryCount = 5;
        public const int MarkdownLength = 300;

        /// <summary>RichText cut to <see cref="MarkdownLength"/>; every other body is already small and passes through.</summary>
        public static NotebookEntryBody? Truncate(NotebookEntryBody? body)
        {
            if (body is not RichTextBody { Markdown.Length: > MarkdownLength } richText)
                return body;

            // Never split a surrogate pair — half an emoji renders as garbage.
            var length = char.IsHighSurrogate(richText.Markdown[MarkdownLength - 1]) ? MarkdownLength - 1 : MarkdownLength;
            return richText with { Markdown = richText.Markdown[..length] };
        }
    }
}
