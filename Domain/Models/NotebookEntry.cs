using Domain.Common;
using Domain.Enums;
using Domain.Exceptions;
using Domain.ValueObjects;

namespace Domain.Models
{
    /// <summary>
    /// One row of a <see cref="Notebook"/>: a relational spine the server queries on (<see cref="Position"/>,
    /// <see cref="Indent"/>, <see cref="IsChecked"/>, <see cref="SearchText"/>) plus a JSON <see cref="Body"/>
    /// only the client renders.
    /// <para>
    /// Created and changed only through the aggregate (<c>Notebook.ReplaceEntries</c>, <c>AppendEntry</c>,
    /// <c>SetEntryChecked</c>), which owns the rules that span entries: kind pairing, indentation, order and
    /// the per-notebook cap. This type owns the rules about a single entry.
    /// </para>
    /// </summary>
    public class NotebookEntry : EntityBase
    {
        public int Id { get; set; }
        public int NotebookId { get; private set; }

        /// <summary>0-based and contiguous within the notebook. Maintained by the aggregate.</summary>
        public int Position { get; private set; }

        /// <summary>0 or 1 — an indented item sits under the item above it (Keep-style sub-items).</summary>
        public int Indent { get; private set; }

        public NotebookEntryKindEnum Kind { get; private set; }
        public string? Title { get; private set; }

        /// <summary>Only ever true for a <see cref="NotebookEntryKindEnum.ChecklistItem"/>.</summary>
        public bool IsChecked { get; private set; }

        /// <summary>UTC instant of the tick that checked it; null while unchecked.</summary>
        public DateTime? CheckedAt { get; private set; }

        public NotebookEntryBody? Body { get; private set; }

        /// <summary>
        /// Title plus the body's human text, recomputed on every change. Search runs <c>LIKE</c> over this
        /// rather than the JSON, which would also match key names like <c>"note"</c>.
        /// </summary>
        public string SearchText { get; private set; } = string.Empty;

        public Notebook Notebook { get; set; } = null!;

        protected NotebookEntry() { }

        internal static NotebookEntry Create(NotebookEntryDraft draft, int position, DateTime nowUtc)
        {
            var entry = new NotebookEntry();
            entry.Apply(draft, position, nowUtc);
            return entry;
        }

        /// <summary>Brings the entry to the draft's state. Kind may change along with the body.</summary>
        internal void Apply(NotebookEntryDraft draft, int position, DateTime nowUtc)
        {
            ArgumentNullException.ThrowIfNull(draft);

            if (!Enum.IsDefined(draft.Kind))
                throw new InvalidArgumentException($"Unknown entry kind '{draft.Kind}'.");
            if (draft.Indent < 0 || draft.Indent > NotebookLimits.MaxIndent)
                throw new InvalidArgumentException($"Indent must be between 0 and {NotebookLimits.MaxIndent}.");
            if (draft.Indent > 0 && !NotebookKindRules.IsIndentable(draft.Kind))
                throw new InvalidArgumentException($"A {draft.Kind} entry cannot be indented.");
            if (draft.IsChecked && !NotebookKindRules.IsCheckable(draft.Kind))
                throw new InvalidArgumentException($"A {draft.Kind} entry cannot be checked.");

            var title = string.IsNullOrWhiteSpace(draft.Title) ? null : draft.Title.Trim();
            if (title is null && NotebookKindRules.RequiresTitle(draft.Kind))
                throw new InvalidArgumentException($"A {draft.Kind} entry needs a title.");
            if (title is not null && title.Length > NotebookLimits.EntryTitleMaxLength)
                throw new InvalidArgumentException($"Entry title cannot exceed {NotebookLimits.EntryTitleMaxLength} characters.");

            if (position < 0)
                throw new InvalidArgumentException("Position cannot be negative.");
            var body = NormalizeBody(draft.Kind, draft.Body);

            // Everything is validated above, so the entry is never left half-updated.
            Kind = draft.Kind;
            Title = title;
            Body = body;
            Indent = draft.Indent;
            SetPosition(position);
            SetChecked(draft.IsChecked, nowUtc);
            SearchText = BuildSearchText(Title, Body);
        }

        /// <summary>Idempotent: re-checking keeps the original <see cref="CheckedAt"/>.</summary>
        internal void SetChecked(bool isChecked, DateTime nowUtc)
        {
            if (isChecked && !NotebookKindRules.IsCheckable(Kind))
                throw new InvalidArgumentException($"A {Kind} entry cannot be checked.");
            if (isChecked == IsChecked)
                return;

            IsChecked = isChecked;
            CheckedAt = isChecked ? nowUtc : null;
        }

        internal void SetPosition(int position)
        {
            if (position < 0)
                throw new InvalidArgumentException("Position cannot be negative.");
            Position = position;
        }

        private static NotebookEntryBody? NormalizeBody(NotebookEntryKindEnum kind, NotebookEntryBody? body)
        {
            if (body is not null && body.Kind != kind)
                throw new InvalidArgumentException($"A {kind} entry cannot carry a {body.Kind} body.");

            return kind switch
            {
                // Text is the content, so the body is required; an empty string is a legal empty note.
                NotebookEntryKindEnum.RichText => (body ?? throw new InvalidArgumentException("A RichText entry needs a body.")).Normalize(),
                NotebookEntryKindEnum.Section => body is null ? null : throw new InvalidArgumentException("A Section entry has no body."),
                _ => body?.Normalize(),
            };
        }

        private static string BuildSearchText(string? title, NotebookEntryBody? body)
        {
            IEnumerable<string> parts = title is null ? [] : [title];
            if (body is not null)
                parts = parts.Concat(body.SearchableText());

            return string.Join('\n', parts.Where(p => !string.IsNullOrWhiteSpace(p)));
        }
    }
}
