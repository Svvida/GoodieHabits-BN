using System.Text.Json.Serialization;
using Domain.Enums;
using Domain.Exceptions;

namespace Domain.ValueObjects
{
    /// <summary>
    /// The client-rendered part of a <see cref="Domain.Models.NotebookEntry"/>, persisted as JSON — the
    /// <see cref="ShopItemPayload"/> pattern. Anything the server filters, sorts or searches on is a column on
    /// the entry instead (docs/notebooks-module-plan.md §2, "the schema boundary").
    /// <para>
    /// The entry's <c>Kind</c> column is authoritative; the <c>type</c> discriminator must agree with it, which
    /// the entity enforces. Bodies are immutable: a change replaces the body.
    /// </para>
    /// </summary>
    [JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
    [JsonDerivedType(typeof(RichTextBody), "RichText")]
    [JsonDerivedType(typeof(ChecklistItemBody), "ChecklistItem")]
    [JsonDerivedType(typeof(CatalogItemBody), "CatalogItem")]
    public abstract record NotebookEntryBody
    {
        /// <summary>The entry kind this body belongs to.</summary>
        [JsonIgnore]
        public abstract NotebookEntryKindEnum Kind { get; }

        /// <summary>
        /// Validates the body against <see cref="NotebookLimits"/> and returns a trimmed copy — or <c>null</c>
        /// when nothing is left worth storing, so an all-empty optional body never reaches the column.
        /// </summary>
        public abstract NotebookEntryBody? Normalize();

        /// <summary>The human-readable text in the body, for the entry's search column.</summary>
        public abstract IEnumerable<string> SearchableText();

        protected static string? TrimToNull(string? value)
            => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        protected static void ValidateLength(string? value, int max, string name)
        {
            if (value is not null && value.Length > max)
                throw new InvalidArgumentException($"{name} cannot exceed {max} characters.");
        }
    }

    /// <summary>Markdown text. ⚠️ The client renders it with raw HTML disabled — the server stores it verbatim.</summary>
    public sealed record RichTextBody(string Markdown) : NotebookEntryBody
    {
        [JsonIgnore] // Not inherited from the base declaration — STJ reads attributes on the override.
        public override NotebookEntryKindEnum Kind => NotebookEntryKindEnum.RichText;

        public override NotebookEntryBody? Normalize()
        {
            // Markdown is whitespace-sensitive, so only trailing whitespace goes. An empty note is legal.
            var markdown = (Markdown ?? string.Empty).TrimEnd();
            ValidateLength(markdown, NotebookLimits.MarkdownMaxLength, "Markdown");
            return this with { Markdown = markdown };
        }

        public override IEnumerable<string> SearchableText() => [Markdown];
    }

    /// <summary>Optional extras on a checklist item ("2 kg", "the organic one"). A plain item has no body.</summary>
    public sealed record ChecklistItemBody(decimal? Quantity = null, string? Unit = null, string? Note = null) : NotebookEntryBody
    {
        [JsonIgnore] // Not inherited from the base declaration — STJ reads attributes on the override.
        public override NotebookEntryKindEnum Kind => NotebookEntryKindEnum.ChecklistItem;

        public override NotebookEntryBody? Normalize()
        {
            if (Quantity is < 0m or > NotebookLimits.MaxQuantity)
                throw new InvalidArgumentException($"Quantity must be between 0 and {NotebookLimits.MaxQuantity}.");

            var unit = TrimToNull(Unit);
            var note = TrimToNull(Note);
            ValidateLength(unit, NotebookLimits.UnitMaxLength, "Unit");
            ValidateLength(note, NotebookLimits.ItemNoteMaxLength, "Note");

            return Quantity is null && unit is null && note is null
                ? null
                : this with { Unit = unit, Note = note };
        }

        public override IEnumerable<string> SearchableText() => Note is null ? [] : [Note];
    }

    /// <summary>
    /// An item described by label/value pairs — <c>Temperature / 30 °C</c>, <c>Cycle / delicate</c>. Field order
    /// is the list order. Labels are free text; user-defined templates (declared fields) are deferred.
    /// </summary>
    public sealed record CatalogItemBody(IReadOnlyList<CatalogField> Fields, string? Note = null) : NotebookEntryBody
    {
        [JsonIgnore] // Not inherited from the base declaration — STJ reads attributes on the override.
        public override NotebookEntryKindEnum Kind => NotebookEntryKindEnum.CatalogItem;

        public override NotebookEntryBody? Normalize()
        {
            var fields = (Fields ?? []).Select(f => f.Normalize()).ToList();
            if (fields.Count > NotebookLimits.MaxCatalogFields)
                throw new InvalidArgumentException($"A catalog item cannot have more than {NotebookLimits.MaxCatalogFields} fields.");

            var note = TrimToNull(Note);
            ValidateLength(note, NotebookLimits.ItemNoteMaxLength, "Note");

            return fields.Count == 0 && note is null
                ? null
                : this with { Fields = fields, Note = note };
        }

        public override IEnumerable<string> SearchableText()
        {
            foreach (var field in Fields ?? [])
            {
                yield return field.Label;
                yield return field.Value;
            }
            if (Note is not null)
                yield return Note;
        }
    }

    public sealed record CatalogField(string Label, string Value)
    {
        internal CatalogField Normalize()
        {
            var label = Label?.Trim();
            if (string.IsNullOrEmpty(label))
                throw new InvalidArgumentException("A catalog field needs a label.");
            if (label.Length > NotebookLimits.CatalogFieldLabelMaxLength)
                throw new InvalidArgumentException($"A catalog field label cannot exceed {NotebookLimits.CatalogFieldLabelMaxLength} characters.");

            // An empty value is legal — a field the user hasn't filled in yet.
            var value = Value?.Trim() ?? string.Empty;
            if (value.Length > NotebookLimits.CatalogFieldValueMaxLength)
                throw new InvalidArgumentException($"A catalog field value cannot exceed {NotebookLimits.CatalogFieldValueMaxLength} characters.");

            return new CatalogField(label, value);
        }
    }
}
