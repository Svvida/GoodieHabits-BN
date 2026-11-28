using Application.Notebooks.Common;
using FluentValidation;

namespace Application.Notebooks.Queries.GetNotebooks
{
    public class GetNotebooksQueryValidator : AbstractValidator<GetNotebooksQuery>
    {
        public GetNotebooksQueryValidator()
        {
            RuleFor(q => q.Search)
                .MaximumLength(NotebookSearch.MaxLength).When(q => q.Search is not null)
                .WithMessage("Search must not exceed {MaxLength} characters.");

            // Each word is one more EXISTS over the entries; ten is plenty for anything a person types.
            RuleFor(q => q.Search)
                .Must(s => NotebookSearch.Terms(s).Count <= NotebookSearch.MaxTerms)
                .WithMessage($"Search can have at most {NotebookSearch.MaxTerms} words.");
        }
    }
}
