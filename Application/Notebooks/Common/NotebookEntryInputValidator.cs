using Application.Notebooks.Dtos;
using Domain.Enums;
using Domain.ValueObjects;
using FluentValidation;

namespace Application.Notebooks.Common
{
    /// <summary>
    /// Early 400s for one entry, from the same <see cref="NotebookLimits"/> and <see cref="NotebookKindRules"/>
    /// the entity guards use. The entity stays the authority; this only makes the errors per-field.
    /// <para>
    /// Rules that need the notebook — its kind, or what the entry above is — are left to the aggregate unless
    /// the command carries what they need (create knows the kind; see <see cref="NotebookEntryListRules"/>).
    /// </para>
    /// </summary>
    public class NotebookEntryInputValidator : AbstractValidator<NotebookEntryInput>
    {
        public NotebookEntryInputValidator()
        {
            RuleFor(e => e.Kind)
                .IsInEnum().WithMessage("Kind is not a known entry kind.");

            RuleFor(e => e.Id)
                .GreaterThan(0).When(e => e.Id.HasValue)
                .WithMessage("Id must be greater than 0.");

            RuleFor(e => e.Title)
                .NotEmpty().When(e => NotebookKindRules.RequiresTitle(e.Kind))
                .WithMessage(e => $"A {e.Kind} entry needs a title.");

            RuleFor(e => e.Title)
                .MaximumLength(NotebookLimits.EntryTitleMaxLength).When(e => e.Title is not null)
                .WithMessage("Title must not exceed {MaxLength} characters.");

            RuleFor(e => e.Indent)
                .InclusiveBetween(0, NotebookLimits.MaxIndent)
                .WithMessage($"Indent must be between 0 and {NotebookLimits.MaxIndent}.");

            RuleFor(e => e.Indent)
                .Equal(0).When(e => !NotebookKindRules.IsIndentable(e.Kind))
                .WithMessage(e => $"A {e.Kind} entry cannot be indented.");

            RuleFor(e => e.IsChecked)
                .Equal(false).When(e => !NotebookKindRules.IsCheckable(e.Kind))
                .WithMessage(e => $"A {e.Kind} entry cannot be checked.");

            RuleFor(e => e.Body)
                .NotNull().When(e => e.Kind == NotebookEntryKindEnum.RichText)
                .WithMessage("A RichText entry needs a body.");

            RuleFor(e => e.Body)
                .Null().When(e => e.Kind == NotebookEntryKindEnum.Section)
                .WithMessage("A Section entry has no body.");

            RuleFor(e => e.Body)
                .Must((e, body) => body is null || body.Kind == e.Kind)
                .WithMessage(e => $"A {e.Kind} entry cannot carry a {e.Body?.Kind} body.");

            RuleFor(e => e.Body!)
                .SetInheritanceValidator(v =>
                {
                    v.Add(new RichTextBodyValidator());
                    v.Add(new ChecklistItemBodyValidator());
                    v.Add(new CatalogItemBodyValidator());
                })
                .When(e => e.Body is not null);
        }

        private sealed class RichTextBodyValidator : AbstractValidator<RichTextBody>
        {
            public RichTextBodyValidator()
            {
                RuleFor(b => b.Markdown)
                    .MaximumLength(NotebookLimits.MarkdownMaxLength)
                    .WithMessage("Markdown must not exceed {MaxLength} characters.");
            }
        }

        private sealed class ChecklistItemBodyValidator : AbstractValidator<ChecklistItemBody>
        {
            public ChecklistItemBodyValidator()
            {
                RuleFor(b => b.Quantity)
                    .InclusiveBetween(0m, NotebookLimits.MaxQuantity).When(b => b.Quantity.HasValue)
                    .WithMessage($"Quantity must be between 0 and {NotebookLimits.MaxQuantity}.");

                RuleFor(b => b.Unit)
                    .MaximumLength(NotebookLimits.UnitMaxLength).When(b => b.Unit is not null)
                    .WithMessage("Unit must not exceed {MaxLength} characters.");

                RuleFor(b => b.Note)
                    .MaximumLength(NotebookLimits.ItemNoteMaxLength).When(b => b.Note is not null)
                    .WithMessage("Note must not exceed {MaxLength} characters.");
            }
        }

        private sealed class CatalogItemBodyValidator : AbstractValidator<CatalogItemBody>
        {
            public CatalogItemBodyValidator()
            {
                RuleFor(b => b.Fields)
                    .Must(f => f is null || f.Count <= NotebookLimits.MaxCatalogFields)
                    .WithMessage($"A catalog item cannot have more than {NotebookLimits.MaxCatalogFields} fields.");

                RuleForEach(b => b.Fields).ChildRules(field =>
                {
                    field.RuleFor(f => f.Label)
                        .NotEmpty().WithMessage("A catalog field needs a label.")
                        .MaximumLength(NotebookLimits.CatalogFieldLabelMaxLength)
                        .WithMessage("A catalog field label must not exceed {MaxLength} characters.");

                    field.RuleFor(f => f.Value)
                        .MaximumLength(NotebookLimits.CatalogFieldValueMaxLength).When(f => f.Value is not null)
                        .WithMessage("A catalog field value must not exceed {MaxLength} characters.");
                });

                RuleFor(b => b.Note)
                    .MaximumLength(NotebookLimits.ItemNoteMaxLength).When(b => b.Note is not null)
                    .WithMessage("Note must not exceed {MaxLength} characters.");
            }
        }
    }
}
