using Application.Notebooks.Dtos;
using Domain.ValueObjects;
using FluentValidation;

namespace Application.Notebooks.Common
{
    /// <summary>
    /// The list-level rules shared by create (initial entries) and full replacement. Per-entry rules are added
    /// separately with <c>RuleForEach(...).SetValidator(new NotebookEntryInputValidator())</c>.
    /// </summary>
    public static class NotebookEntryListRules
    {
        public static IRuleBuilderOptions<T, IReadOnlyList<NotebookEntryInput>> ValidEntryList<T>(
            this IRuleBuilder<T, IReadOnlyList<NotebookEntryInput>> rule)
        {
            return rule
                .NotNull().WithMessage("Entries must not be null (send an empty array to clear the notebook).")
                .Must(e => e is null || e.Count <= NotebookLimits.MaxEntriesPerNotebook)
                .WithMessage($"A notebook cannot have more than {NotebookLimits.MaxEntriesPerNotebook} entries.")
                .Must(e => e is null || e.Count == 0 || e[0].Indent == 0)
                .WithMessage("The first entry cannot be indented.")
                .Must(e => e is null || e.Where(x => x.Id.HasValue).GroupBy(x => x.Id).All(g => g.Count() == 1))
                .WithMessage("An entry id cannot appear more than once.");
        }
    }
}
