namespace Domain.Enums
{
    /// <summary>
    /// What a notebook is — picks the client renderer and which entry kinds it accepts
    /// (<see cref="Domain.ValueObjects.NotebookKindRules"/>). Immutable after create. New kinds are appended.
    /// </summary>
    public enum NotebookKindEnum
    {
        /// <summary>Prose — typically one <c>RichText</c> entry.</summary>
        Note,

        /// <summary>A tickable list, e.g. shopping.</summary>
        Checklist,

        /// <summary>Items described by label/value fields, rendered as cards (e.g. how to wash each item).</summary>
        Catalog,
    }
}
