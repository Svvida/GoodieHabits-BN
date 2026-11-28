using Domain.Common;
using Domain.Enums;
using Domain.Exceptions;
using Domain.ValueObjects;

namespace Domain.Models
{
    /// <summary>
    /// A titled container of ordered <see cref="NotebookEntry"/> rows — a note, a checklist or a catalog
    /// (docs/notebooks-module-plan.md). The aggregate root: every entry change goes through it, so the rules
    /// that span entries (kind pairing, indentation, order, the cap) are enforced in one place.
    /// <para>
    /// The <see cref="Entries"/> collection must be loaded before any entry method is called.
    /// </para>
    /// </summary>
    public class Notebook : EntityBase
    {
        public int Id { get; set; }
        public int UserProfileId { get; private set; }
        public string Title { get; private set; } = null!;

        /// <summary>Picks the renderer and the allowed entry kinds. Immutable after create.</summary>
        public NotebookKindEnum Kind { get; private set; }

        /// <summary><c>#RRGGBB</c>, or null for the default.</summary>
        public string? ColorHex { get; private set; }

        public bool IsPinned { get; private set; }
        public bool IsArchived { get; private set; }

        /// <summary>0-based manual order among the user's notebooks. Pinned-first is a display rule, not stored.</summary>
        public int Position { get; private set; }

        public UserProfile UserProfile { get; set; } = null!;
        public ICollection<NotebookEntry> Entries { get; private set; } = [];

        protected Notebook() { }

        private Notebook(int userProfileId, string title, NotebookKindEnum kind, string? colorHex, int position)
        {
            if (userProfileId <= 0)
                throw new InvalidArgumentException("UserProfileId must be greater than zero.");
            if (!Enum.IsDefined(kind))
                throw new InvalidArgumentException($"Unknown notebook kind '{kind}'.");

            UserProfileId = userProfileId;
            Kind = kind;
            Rename(title);
            SetColor(colorHex);
            SetPosition(position);
        }

        public static Notebook Create(int userProfileId, string title, NotebookKindEnum kind, string? colorHex = null, int position = 0)
            => new(userProfileId, title, kind, colorHex, position);

        public void Rename(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
                throw new InvalidArgumentException("Notebook title cannot be null or whitespace.");
            if (title.Trim().Length > NotebookLimits.NotebookTitleMaxLength)
                throw new InvalidArgumentException($"Notebook title cannot exceed {NotebookLimits.NotebookTitleMaxLength} characters.");

            Title = title.Trim();
        }

        public void SetColor(string? colorHex)
        {
            if (colorHex is not null && !IsHexColor(colorHex))
                throw new InvalidArgumentException("Color must be a hex color code (e.g. #RRGGBB).");

            ColorHex = colorHex?.ToUpperInvariant();
        }

        public void SetPinned(bool isPinned) => IsPinned = isPinned;

        public void SetArchived(bool isArchived) => IsArchived = isArchived;

        public void SetPosition(int position)
        {
            if (position < 0)
                throw new InvalidArgumentException("Position cannot be negative.");
            Position = position;
        }

        /// <summary>
        /// Replaces the whole entry list with <paramref name="drafts"/>, in order. Drafts with an id update that
        /// entry in place (ids stay stable for the widget and the tick endpoint), drafts without one are created,
        /// and existing entries absent from the list are removed. An empty list clears the notebook.
        /// <para>
        /// All-or-nothing: every draft is validated before anything changes, so a bad entry leaves the
        /// notebook as it was.
        /// </para>
        /// </summary>
        /// <exception cref="NotFoundException">A draft's id is not an entry of this notebook.</exception>
        public void ReplaceEntries(IReadOnlyList<NotebookEntryDraft> drafts, DateTime nowUtc)
        {
            ArgumentNullException.ThrowIfNull(drafts);

            ValidateSequence(drafts);

            var existing = Entries.ToDictionary(e => e.Id);
            var seenIds = new HashSet<int>();
            foreach (var draft in drafts)
            {
                if (draft.Id is not { } id)
                    continue;
                if (!existing.ContainsKey(id))
                    throw new NotFoundException($"Entry {id} does not exist in this notebook.");
                if (!seenIds.Add(id))
                    throw new InvalidArgumentException($"Entry {id} appears more than once.");
            }

            // Validate every draft against a throwaway entry first, so a failure can't leave half the list applied.
            for (var i = 0; i < drafts.Count; i++)
                NotebookEntry.Create(drafts[i], i, nowUtc);

            foreach (var removed in existing.Values.Where(e => !seenIds.Contains(e.Id)))
                Entries.Remove(removed);

            for (var i = 0; i < drafts.Count; i++)
            {
                var draft = drafts[i];
                if (draft.Id is { } id)
                    existing[id].Apply(draft, i, nowUtc);
                else
                    Entries.Add(NotebookEntry.Create(draft, i, nowUtc));
            }
        }

        /// <summary>Adds one entry at the end — quick capture from the widget.</summary>
        public NotebookEntry AppendEntry(NotebookEntryDraft draft, DateTime nowUtc)
        {
            ArgumentNullException.ThrowIfNull(draft);
            if (draft.Id is not null)
                throw new InvalidArgumentException("A new entry cannot carry an id.");

            var ordered = Entries.OrderBy(e => e.Position).ToList();
            var sequence = ordered
                .Select(e => new NotebookEntryDraft(e.Kind, e.Title, e.Body, e.IsChecked, e.Indent, e.Id))
                .Append(draft)
                .ToList();
            ValidateSequence(sequence);

            var entry = NotebookEntry.Create(draft, ordered.Count, nowUtc);
            Entries.Add(entry);
            return entry;
        }

        /// <summary>Idempotent tick — carries intent, so replaying it is harmless.</summary>
        /// <exception cref="NotFoundException">The entry is not in this notebook.</exception>
        public NotebookEntry SetEntryChecked(int entryId, bool isChecked, DateTime nowUtc)
        {
            var entry = Entries.FirstOrDefault(e => e.Id == entryId)
                ?? throw new NotFoundException($"Entry {entryId} does not exist in this notebook.");

            entry.SetChecked(isChecked, nowUtc);
            return entry;
        }

        /// <summary>The rules that span entries: the cap, kind pairing, and what an indented item may follow.</summary>
        private void ValidateSequence(IReadOnlyList<NotebookEntryDraft> drafts)
        {
            if (drafts.Count > NotebookLimits.MaxEntriesPerNotebook)
                throw new InvalidArgumentException($"A notebook cannot have more than {NotebookLimits.MaxEntriesPerNotebook} entries.");

            for (var i = 0; i < drafts.Count; i++)
            {
                var draft = drafts[i];
                if (!NotebookKindRules.Allows(Kind, draft.Kind))
                    throw new InvalidArgumentException($"A {Kind} notebook cannot contain {draft.Kind} entries.");

                // An indented item sits under the item above it, so there must be one — not a heading or text.
                if (draft.Indent > 0 && (i == 0 || !NotebookKindRules.IsIndentable(drafts[i - 1].Kind)))
                    throw new InvalidArgumentException("An indented entry must follow another item.");
            }
        }

        private static bool IsHexColor(string value)
            => value.Length == 7 && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit);
    }
}
