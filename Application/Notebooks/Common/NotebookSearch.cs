namespace Application.Notebooks.Common
{
    /// <summary>How a search string becomes terms: whitespace-separated words, each of which must match.</summary>
    public static class NotebookSearch
    {
        public const int MaxLength = 100;
        public const int MaxTerms = 10;

        /// <summary>The distinct words of <paramref name="search"/>; empty for a null or blank search.</summary>
        public static IReadOnlyList<string> Terms(string? search)
            => string.IsNullOrWhiteSpace(search)
                ? []
                : search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
    }
}
