using Application.Notebooks.Common;
using FluentValidation;

namespace Application.Notebooks.Commands.AppendNotebookEntry
{
    public class AppendNotebookEntryCommandValidator : AbstractValidator<AppendNotebookEntryCommand>
    {
        public AppendNotebookEntryCommandValidator()
        {
            RuleFor(c => c.NotebookId)
                .GreaterThan(0).WithMessage("NotebookId must be greater than 0.");

            RuleFor(c => c.Entry)
                .NotNull().WithMessage("Entry is required.")
                .SetValidator(new NotebookEntryInputValidator());

            RuleFor(c => c.Entry.Id)
                .Null().When(c => c.Entry is not null)
                .WithMessage("A new entry cannot carry an id.");
        }
    }
}
