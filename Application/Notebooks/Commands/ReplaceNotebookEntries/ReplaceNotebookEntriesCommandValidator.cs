using Application.Notebooks.Common;
using FluentValidation;

namespace Application.Notebooks.Commands.ReplaceNotebookEntries
{
    /// <summary>The notebook's kind isn't known here, so kind pairing is left to the aggregate.</summary>
    public class ReplaceNotebookEntriesCommandValidator : AbstractValidator<ReplaceNotebookEntriesCommand>
    {
        public ReplaceNotebookEntriesCommandValidator()
        {
            RuleFor(c => c.NotebookId)
                .GreaterThan(0).WithMessage("NotebookId must be greater than 0.");

            RuleFor(c => c.Entries).ValidEntryList();

            RuleForEach(c => c.Entries).SetValidator(new NotebookEntryInputValidator());
        }
    }
}
