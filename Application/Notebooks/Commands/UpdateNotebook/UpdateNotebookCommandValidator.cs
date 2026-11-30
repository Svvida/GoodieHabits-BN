using Domain.ValueObjects;
using FluentValidation;

namespace Application.Notebooks.Commands.UpdateNotebook
{
    public class UpdateNotebookCommandValidator : AbstractValidator<UpdateNotebookCommand>
    {
        public UpdateNotebookCommandValidator()
        {
            RuleFor(c => c.NotebookId)
                .GreaterThan(0).WithMessage("NotebookId must be greater than 0.");

            RuleFor(c => c.Title)
                .NotNull().WithMessage("Title must not be null (send an empty string for no title).")
                .MaximumLength(NotebookLimits.NotebookTitleMaxLength)
                .WithMessage("Title must not exceed {MaxLength} characters.");

            RuleFor(c => c.ColorHex)
                .Matches("^#[0-9A-Fa-f]{6}$").When(c => c.ColorHex is not null)
                .WithMessage("ColorHex must be a hex color code (e.g. #RRGGBB).");
        }
    }
}
