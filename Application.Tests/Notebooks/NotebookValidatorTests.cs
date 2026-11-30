using Application.Notebooks.Commands.AppendNotebookEntry;
using Application.Notebooks.Commands.CreateNotebook;
using Application.Notebooks.Commands.ReorderNotebooks;
using Application.Notebooks.Commands.ReplaceNotebookEntries;
using Application.Notebooks.Dtos;
using Domain.Enums;
using Domain.ValueObjects;
using FluentAssertions;

namespace Application.Tests.Notebooks
{
    /// <summary>
    /// Handlers are invoked directly in the other tests, so <c>ValidationBehavior</c> never runs there — the
    /// validators get their own tests.
    /// </summary>
    public class NotebookValidatorTests
    {
        private static NotebookEntryInput Item(string title, int indent = 0)
            => new(NotebookEntryKindEnum.ChecklistItem, title, Indent: indent);

        private static IEnumerable<string> CreateErrors(NotebookKindEnum kind, params NotebookEntryInput[] entries)
            => new CreateNotebookCommandValidator()
                .Validate(new CreateNotebookCommand("Tytuł", kind, null, entries, 1))
                .Errors.Select(e => e.ErrorMessage);

        private static IEnumerable<string> ReplaceErrors(params NotebookEntryInput[] entries)
            => new ReplaceNotebookEntriesCommandValidator()
                .Validate(new ReplaceNotebookEntriesCommand(1, entries, 1))
                .Errors.Select(e => e.ErrorMessage);

        [Fact]
        public void Create_ShouldAcceptAllThreeUseCases()
        {
            CreateErrors(NotebookKindEnum.Checklist, Item("Mąka"), Item("tortowa", indent: 1)).Should().BeEmpty();
            CreateErrors(NotebookKindEnum.Note, new NotebookEntryInput(NotebookEntryKindEnum.RichText, null, new RichTextBody("**hej**")))
                .Should().BeEmpty();
            CreateErrors(NotebookKindEnum.Catalog,
                new NotebookEntryInput(NotebookEntryKindEnum.CatalogItem, "Pościel", new CatalogItemBody([new CatalogField("Temperatura", "30 °C")])))
                .Should().BeEmpty();
        }

        [Fact]
        public void Create_ShouldRejectAnEntryKindTheNotebookKindDoesNotAllow()
            => CreateErrors(NotebookKindEnum.Note, Item("Mleko")).Should().Contain("A Note notebook cannot contain ChecklistItem entries.");

        [Fact]
        public void Create_ShouldAcceptAnEmptyTitle()
            => new CreateNotebookCommandValidator()
                .Validate(new CreateNotebookCommand(string.Empty, NotebookKindEnum.Note, null, [], 1))
                .IsValid.Should().BeTrue();

        [Fact]
        public void Create_ShouldRejectABadColour()
            => new CreateNotebookCommandValidator()
                .Validate(new CreateNotebookCommand("Tytuł", NotebookKindEnum.Note, "red", [], 1))
                .IsValid.Should().BeFalse();

        [Fact]
        public void Entries_ShouldRejectABodyOfTheWrongType()
            => ReplaceErrors(new NotebookEntryInput(NotebookEntryKindEnum.ChecklistItem, "Mleko", new RichTextBody("x")))
                .Should().Contain("A ChecklistItem entry cannot carry a RichText body.");

        [Fact]
        public void Entries_ShouldRequireATitleExceptOnText()
        {
            ReplaceErrors(new NotebookEntryInput(NotebookEntryKindEnum.ChecklistItem, " ")).Should().NotBeEmpty();
            ReplaceErrors(new NotebookEntryInput(NotebookEntryKindEnum.RichText, null, new RichTextBody(""))).Should().BeEmpty();
        }

        [Fact]
        public void Entries_ShouldRejectTextWithoutABodyAndASectionWithOne()
        {
            ReplaceErrors(new NotebookEntryInput(NotebookEntryKindEnum.RichText)).Should().Contain("A RichText entry needs a body.");
            ReplaceErrors(new NotebookEntryInput(NotebookEntryKindEnum.Section, "Nagłówek", new RichTextBody("x")))
                .Should().Contain("A Section entry has no body.");
        }

        [Fact]
        public void Entries_ShouldRejectIndentingTheFirstEntryOrANonItem()
        {
            ReplaceErrors(Item("Mleko", indent: 1)).Should().Contain("The first entry cannot be indented.");
            ReplaceErrors(Item("Mleko"), new NotebookEntryInput(NotebookEntryKindEnum.Section, "Nagłówek", Indent: 1))
                .Should().Contain("A Section entry cannot be indented.");
        }

        [Fact]
        public void Entries_ShouldRejectCheckingANonItem()
            => ReplaceErrors(new NotebookEntryInput(NotebookEntryKindEnum.Section, "Nagłówek", IsChecked: true))
                .Should().Contain("A Section entry cannot be checked.");

        [Fact]
        public void Entries_ShouldRejectADuplicateId()
            => ReplaceErrors(Item("A") with { Id = 5 }, Item("B") with { Id = 5 })
                .Should().Contain("An entry id cannot appear more than once.");

        [Fact]
        public void Entries_ShouldEnforceTheSizeCaps()
        {
            ReplaceErrors(new NotebookEntryInput(NotebookEntryKindEnum.RichText, null,
                new RichTextBody(new string('a', NotebookLimits.MarkdownMaxLength + 1)))).Should().NotBeEmpty();

            ReplaceErrors(new NotebookEntryInput(NotebookEntryKindEnum.CatalogItem, "X", new CatalogItemBody(
                Enumerable.Range(0, NotebookLimits.MaxCatalogFields + 1).Select(i => new CatalogField($"L{i}", "v")).ToList())))
                .Should().NotBeEmpty();

            ReplaceErrors(new NotebookEntryInput(NotebookEntryKindEnum.ChecklistItem, "X", new ChecklistItemBody(Unit: new string('u', NotebookLimits.UnitMaxLength + 1))))
                .Should().NotBeEmpty();

            ReplaceErrors(Enumerable.Range(0, NotebookLimits.MaxEntriesPerNotebook + 1).Select(i => Item($"I{i}")).ToArray())
                .Should().Contain($"A notebook cannot have more than {NotebookLimits.MaxEntriesPerNotebook} entries.");
        }

        [Fact]
        public void Entries_ShouldRejectACatalogFieldWithoutALabel()
            => ReplaceErrors(new NotebookEntryInput(NotebookEntryKindEnum.CatalogItem, "X", new CatalogItemBody([new CatalogField("", "30 °C")])))
                .Should().Contain("A catalog field needs a label.");

        [Fact]
        public void Append_ShouldRejectAnId()
            => new AppendNotebookEntryCommandValidator()
                .Validate(new AppendNotebookEntryCommand(1, Item("Mleko") with { Id = 3 }, 1))
                .Errors.Select(e => e.ErrorMessage).Should().Contain("A new entry cannot carry an id.");

        [Fact]
        public void Reorder_ShouldRejectDuplicates()
            => new ReorderNotebooksCommandValidator()
                .Validate(new ReorderNotebooksCommand([1, 2, 1], 1))
                .Errors.Select(e => e.ErrorMessage).Should().Contain("NotebookIds must not contain duplicates.");
    }
}
