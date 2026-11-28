using Domain.ValueObjects;
using FluentValidation;

namespace Application.Notebooks.Commands.ReorderNotebooks
{
    public class ReorderNotebooksCommandValidator : AbstractValidator<ReorderNotebooksCommand>
    {
        public ReorderNotebooksCommandValidator()
        {
            RuleFor(c => c.NotebookIds)
                .NotNull().WithMessage("NotebookIds must not be null.")
                .Must(ids => ids is null || ids.Count <= NotebookLimits.MaxNotebooksPerUser)
                .WithMessage($"NotebookIds cannot list more than {NotebookLimits.MaxNotebooksPerUser} notebooks.")
                .Must(ids => ids is null || ids.Distinct().Count() == ids.Count)
                .WithMessage("NotebookIds must not contain duplicates.");
        }
    }
}
