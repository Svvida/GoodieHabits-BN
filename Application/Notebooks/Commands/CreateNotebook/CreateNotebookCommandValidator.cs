using Application.Notebooks.Common;
using Domain.ValueObjects;
using FluentValidation;

namespace Application.Notebooks.Commands.CreateNotebook
{
    public class CreateNotebookCommandValidator : AbstractValidator<CreateNotebookCommand>
    {
        public CreateNotebookCommandValidator()
        {
            RuleFor(c => c.Title)
                .NotEmpty().WithMessage("Title is required.")
                .MaximumLength(NotebookLimits.NotebookTitleMaxLength)
                .WithMessage("Title must not exceed {MaxLength} characters.");

            RuleFor(c => c.Kind)
                .IsInEnum().WithMessage("Kind is not a known notebook kind.");

            RuleFor(c => c.ColorHex)
                .Matches("^#[0-9A-Fa-f]{6}$").When(c => c.ColorHex is not null)
                .WithMessage("ColorHex must be a hex color code (e.g. #RRGGBB).");

            RuleFor(c => c.Entries).ValidEntryList();

            RuleForEach(c => c.Entries)
                .SetValidator(new NotebookEntryInputValidator())
                .Must((c, e) => NotebookKindRules.Allows(c.Kind, e.Kind))
                .WithMessage((c, e) => $"A {c.Kind} notebook cannot contain {e.Kind} entries.");
        }
    }
}
