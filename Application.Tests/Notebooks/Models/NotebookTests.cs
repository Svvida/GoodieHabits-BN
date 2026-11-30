using Domain.Enums;
using Domain.Exceptions;
using Domain.Models;
using Domain.ValueObjects;
using FluentAssertions;

namespace Application.Tests.Notebooks.Models
{
    public class NotebookTests
    {
        private static readonly DateTime Now = new(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);

        private static NotebookEntryDraft Item(string title, bool isChecked = false, int indent = 0, int? id = null, NotebookEntryBody? body = null)
            => new(NotebookEntryKindEnum.ChecklistItem, title, body, isChecked, indent, id);

        private static NotebookEntryDraft Text(string markdown)
            => new(NotebookEntryKindEnum.RichText, null, new RichTextBody(markdown));

        private static Notebook Checklist() => Notebook.Create(1, "Zakupy", NotebookKindEnum.Checklist);

        /// <summary>Gives entries ids, as the database would, so update-by-id paths can be exercised.</summary>
        private static void AssignIds(Notebook notebook)
        {
            var next = notebook.Entries.Select(e => e.Id).DefaultIfEmpty(0).Max() + 1;
            foreach (var entry in notebook.Entries.Where(e => e.Id == 0))
                entry.Id = next++;
        }

        private static List<NotebookEntry> Ordered(Notebook notebook) => notebook.Entries.OrderBy(e => e.Position).ToList();

        // ---- notebook metadata ----

        [Fact]
        public void Create_ShouldTrimTheTitleAndNormalizeTheColor()
        {
            var notebook = Notebook.Create(1, "  Zakupy  ", NotebookKindEnum.Checklist, "#ff00aa");

            notebook.Title.Should().Be("Zakupy");
            notebook.ColorHex.Should().Be("#FF00AA");
            notebook.IsPinned.Should().BeFalse();
            notebook.IsArchived.Should().BeFalse();
        }

        [Theory]
        [InlineData(0, "Zakupy", null)]
        [InlineData(1, "Zakupy", "red")]
        [InlineData(1, "Zakupy", "#GGGGGG")]
        public void Create_ShouldRejectInvalidInput(int userProfileId, string title, string? color)
        {
            var act = () => Notebook.Create(userProfileId, title, NotebookKindEnum.Checklist, color);

            act.Should().Throw<InvalidArgumentException>();
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(null)]
        public void Create_ShouldStoreAMissingTitleAsEmpty(string? title)
        {
            var notebook = Notebook.Create(1, title!, NotebookKindEnum.Note);

            notebook.Title.Should().BeEmpty();
        }

        [Fact]
        public void Create_ShouldRejectATitleOverTheLimit()
        {
            var act = () => Notebook.Create(1, new string('a', NotebookLimits.NotebookTitleMaxLength + 1), NotebookKindEnum.Note);

            act.Should().Throw<InvalidArgumentException>();
        }

        // ---- kind pairing ----

        [Theory]
        [InlineData(NotebookKindEnum.Note, NotebookEntryKindEnum.ChecklistItem)]
        [InlineData(NotebookKindEnum.Note, NotebookEntryKindEnum.CatalogItem)]
        [InlineData(NotebookKindEnum.Checklist, NotebookEntryKindEnum.CatalogItem)]
        [InlineData(NotebookKindEnum.Catalog, NotebookEntryKindEnum.ChecklistItem)]
        public void ReplaceEntries_ShouldRejectAnEntryKindTheNotebookDoesNotAccept(NotebookKindEnum notebookKind, NotebookEntryKindEnum entryKind)
        {
            var notebook = Notebook.Create(1, "N", notebookKind);

            var act = () => notebook.ReplaceEntries([new NotebookEntryDraft(entryKind, "x")], Now);

            act.Should().Throw<InvalidArgumentException>();
        }

        [Theory]
        [InlineData(NotebookKindEnum.Note)]
        [InlineData(NotebookKindEnum.Checklist)]
        [InlineData(NotebookKindEnum.Catalog)]
        public void ReplaceEntries_ShouldAcceptTextAndSectionsInEveryKind(NotebookKindEnum notebookKind)
        {
            var notebook = Notebook.Create(1, "N", notebookKind);

            notebook.ReplaceEntries([new NotebookEntryDraft(NotebookEntryKindEnum.Section, "Heading"), Text("prose")], Now);

            notebook.Entries.Should().HaveCount(2);
        }

        // ---- full replacement ----

        [Fact]
        public void ReplaceEntries_ShouldNumberPositionsFromZeroInListOrder()
        {
            var notebook = Checklist();

            notebook.ReplaceEntries([Item("Mleko"), Item("Chleb"), Item("Masło")], Now);

            Ordered(notebook).Select(e => e.Title).Should().Equal("Mleko", "Chleb", "Masło");
            Ordered(notebook).Select(e => e.Position).Should().Equal(0, 1, 2);
        }

        [Fact]
        public void ReplaceEntries_ShouldUpdateByIdCreateNewOnesAndRemoveTheMissing()
        {
            var notebook = Checklist();
            notebook.ReplaceEntries([Item("Mleko"), Item("Chleb"), Item("Masło")], Now);
            AssignIds(notebook);
            var (milk, bread) = (Ordered(notebook)[0], Ordered(notebook)[1]);

            // Reorder, rename one, drop "Masło", add "Jajka".
            notebook.ReplaceEntries([Item("Chleb razowy", id: bread.Id), Item("Jajka"), Item("Mleko", id: milk.Id)], Now);

            var entries = Ordered(notebook);
            entries.Select(e => e.Title).Should().Equal("Chleb razowy", "Jajka", "Mleko");
            entries[0].Should().BeSameAs(bread, "ids stay stable across an edit");
            entries[2].Should().BeSameAs(milk);
            entries.Select(e => e.Position).Should().Equal(0, 1, 2);
        }

        [Fact]
        public void ReplaceEntries_WithAnEmptyList_ShouldClearTheNotebook()
        {
            var notebook = Checklist();
            notebook.ReplaceEntries([Item("Mleko")], Now);

            notebook.ReplaceEntries([], Now);

            notebook.Entries.Should().BeEmpty();
        }

        [Fact]
        public void ReplaceEntries_ShouldThrowNotFound_ForAnIdFromElsewhere()
        {
            var notebook = Checklist();

            var act = () => notebook.ReplaceEntries([Item("Mleko", id: 999)], Now);

            act.Should().Throw<NotFoundException>();
        }

        [Fact]
        public void ReplaceEntries_ShouldRejectTheSameIdTwice()
        {
            var notebook = Checklist();
            notebook.ReplaceEntries([Item("Mleko")], Now);
            AssignIds(notebook);
            var id = notebook.Entries.Single().Id;

            var act = () => notebook.ReplaceEntries([Item("A", id: id), Item("B", id: id)], Now);

            act.Should().Throw<InvalidArgumentException>();
        }

        [Fact]
        public void ReplaceEntries_ShouldLeaveTheNotebookUntouched_WhenAnyDraftIsInvalid()
        {
            var notebook = Checklist();
            notebook.ReplaceEntries([Item("Mleko"), Item("Chleb")], Now);
            AssignIds(notebook);
            var milk = Ordered(notebook)[0];

            var act = () => notebook.ReplaceEntries([Item("Mleko 2%", id: milk.Id), Item("   ")], Now);

            act.Should().Throw<InvalidArgumentException>();
            Ordered(notebook).Select(e => e.Title).Should().Equal("Mleko", "Chleb");
        }

        [Fact]
        public void ReplaceEntries_ShouldRejectMoreEntriesThanTheCap()
        {
            var notebook = Checklist();
            var drafts = Enumerable.Range(0, NotebookLimits.MaxEntriesPerNotebook + 1).Select(i => Item($"#{i}")).ToList();

            var act = () => notebook.ReplaceEntries(drafts, Now);

            act.Should().Throw<InvalidArgumentException>();
        }

        // ---- indentation ----

        [Fact]
        public void ReplaceEntries_ShouldAcceptIndentedItemsUnderAnItem()
        {
            var notebook = Checklist();

            notebook.ReplaceEntries([Item("Nabiał"), Item("Mleko", indent: 1), Item("Ser", indent: 1)], Now);

            Ordered(notebook).Select(e => e.Indent).Should().Equal(0, 1, 1);
        }

        [Fact]
        public void ReplaceEntries_ShouldRejectAnIndentedFirstEntry()
        {
            var act = () => Checklist().ReplaceEntries([Item("Mleko", indent: 1)], Now);

            act.Should().Throw<InvalidArgumentException>();
        }

        [Fact]
        public void ReplaceEntries_ShouldRejectAnIndentedItemUnderASection()
        {
            var drafts = new[] { new NotebookEntryDraft(NotebookEntryKindEnum.Section, "Nabiał"), Item("Mleko", indent: 1) };

            var act = () => Checklist().ReplaceEntries(drafts, Now);

            act.Should().Throw<InvalidArgumentException>();
        }

        [Fact]
        public void ReplaceEntries_ShouldRejectAnIndentDeeperThanOneLevel()
        {
            var act = () => Checklist().ReplaceEntries([Item("Nabiał"), Item("Mleko", indent: 2)], Now);

            act.Should().Throw<InvalidArgumentException>();
        }

        [Fact]
        public void ReplaceEntries_ShouldRejectAnIndentedSection()
        {
            var drafts = new[] { Item("Nabiał"), new NotebookEntryDraft(NotebookEntryKindEnum.Section, "Heading", Indent: 1) };

            var act = () => Checklist().ReplaceEntries(drafts, Now);

            act.Should().Throw<InvalidArgumentException>();
        }

        // ---- per-entry rules ----

        [Fact]
        public void ReplaceEntries_ShouldRequireATitleOnItemsButNotOnText()
        {
            var notebook = Checklist();
            notebook.ReplaceEntries([Text("just prose")], Now);
            notebook.Entries.Single().Title.Should().BeNull();

            var act = () => notebook.ReplaceEntries([Item("  ")], Now);
            act.Should().Throw<InvalidArgumentException>();
        }

        [Fact]
        public void ReplaceEntries_ShouldRequireABodyOnText()
        {
            var act = () => Checklist().ReplaceEntries([new NotebookEntryDraft(NotebookEntryKindEnum.RichText, null)], Now);

            act.Should().Throw<InvalidArgumentException>();
        }

        [Fact]
        public void ReplaceEntries_ShouldRejectABodyThatDoesNotMatchTheKind()
        {
            var act = () => Checklist().ReplaceEntries([Item("Mleko", body: new RichTextBody("x"))], Now);

            act.Should().Throw<InvalidArgumentException>();
        }

        [Fact]
        public void ReplaceEntries_ShouldRejectABodyOnASection()
        {
            var draft = new NotebookEntryDraft(NotebookEntryKindEnum.Section, "Heading", new RichTextBody("x"));

            var act = () => Checklist().ReplaceEntries([draft], Now);

            act.Should().Throw<InvalidArgumentException>();
        }

        [Fact]
        public void ReplaceEntries_ShouldRejectACheckedEntryThatIsNotAnItem()
        {
            var draft = new NotebookEntryDraft(NotebookEntryKindEnum.RichText, null, new RichTextBody("x"), IsChecked: true);

            var act = () => Checklist().ReplaceEntries([draft], Now);

            act.Should().Throw<InvalidArgumentException>();
        }

        [Fact]
        public void ReplaceEntries_ShouldDropAnAllEmptyItemBody()
        {
            var notebook = Checklist();

            notebook.ReplaceEntries([Item("Mleko", body: new ChecklistItemBody(Unit: "  ", Note: ""))], Now);

            notebook.Entries.Single().Body.Should().BeNull();
        }

        [Fact]
        public void ReplaceEntries_ShouldRejectMarkdownOverTheLimit()
        {
            var act = () => Checklist().ReplaceEntries([Text(new string('a', NotebookLimits.MarkdownMaxLength + 1))], Now);

            act.Should().Throw<InvalidArgumentException>();
        }

        [Fact]
        public void ReplaceEntries_ShouldRejectACatalogFieldWithoutALabel()
        {
            var notebook = Notebook.Create(1, "Pranie", NotebookKindEnum.Catalog);
            var body = new CatalogItemBody([new CatalogField(" ", "30 °C")]);

            var act = () => notebook.ReplaceEntries([new NotebookEntryDraft(NotebookEntryKindEnum.CatalogItem, "Pościel", body)], Now);

            act.Should().Throw<InvalidArgumentException>();
        }

        [Fact]
        public void ReplaceEntries_ShouldRejectTooManyCatalogFields()
        {
            var notebook = Notebook.Create(1, "Pranie", NotebookKindEnum.Catalog);
            var fields = Enumerable.Range(0, NotebookLimits.MaxCatalogFields + 1).Select(i => new CatalogField($"L{i}", "v")).ToList();

            var act = () => notebook.ReplaceEntries([new NotebookEntryDraft(NotebookEntryKindEnum.CatalogItem, "Pościel", new CatalogItemBody(fields))], Now);

            act.Should().Throw<InvalidArgumentException>();
        }

        [Fact]
        public void ReplaceEntries_ShouldRejectANegativeQuantity()
        {
            var act = () => Checklist().ReplaceEntries([Item("Mleko", body: new ChecklistItemBody(Quantity: -1m))], Now);

            act.Should().Throw<InvalidArgumentException>();
        }

        // ---- search text ----

        [Fact]
        public void SearchText_ShouldHoldTheTitleAndTheBodysHumanTextButNotItsKeys()
        {
            var notebook = Notebook.Create(1, "Pranie", NotebookKindEnum.Catalog);
            var body = new CatalogItemBody([new CatalogField("Temperatura", "30 °C"), new CatalogField("Cykl", "delikatny")], "bez wybielacza");

            notebook.ReplaceEntries([new NotebookEntryDraft(NotebookEntryKindEnum.CatalogItem, "Pościel", body)], Now);

            var searchText = notebook.Entries.Single().SearchText;
            searchText.Should().Contain("Pościel").And.Contain("Temperatura").And.Contain("30 °C")
                .And.Contain("delikatny").And.Contain("bez wybielacza");
            searchText.Should().NotContain("Label").And.NotContain("type");
        }

        // ---- checking ----

        [Fact]
        public void SetEntryChecked_ShouldStampCheckedAtAndClearItOnUncheck()
        {
            var notebook = Checklist();
            notebook.ReplaceEntries([Item("Mleko")], Now);
            AssignIds(notebook);
            var id = notebook.Entries.Single().Id;

            var entry = notebook.SetEntryChecked(id, true, Now);
            entry.IsChecked.Should().BeTrue();
            entry.CheckedAt.Should().Be(Now);

            notebook.SetEntryChecked(id, false, Now.AddMinutes(1));
            entry.IsChecked.Should().BeFalse();
            entry.CheckedAt.Should().BeNull();
        }

        [Fact]
        public void SetEntryChecked_ShouldBeIdempotent_KeepingTheFirstCheckedAt()
        {
            var notebook = Checklist();
            notebook.ReplaceEntries([Item("Mleko")], Now);
            AssignIds(notebook);
            var id = notebook.Entries.Single().Id;

            notebook.SetEntryChecked(id, true, Now);
            var entry = notebook.SetEntryChecked(id, true, Now.AddHours(1));

            entry.CheckedAt.Should().Be(Now);
        }

        [Fact]
        public void SetEntryChecked_ShouldRejectAnEntryThatIsNotAnItem()
        {
            var notebook = Checklist();
            notebook.ReplaceEntries([Text("prose")], Now);
            AssignIds(notebook);

            var act = () => notebook.SetEntryChecked(notebook.Entries.Single().Id, true, Now);

            act.Should().Throw<InvalidArgumentException>();
        }

        [Fact]
        public void SetEntryChecked_ShouldThrowNotFound_ForAnUnknownEntry()
        {
            var act = () => Checklist().SetEntryChecked(42, true, Now);

            act.Should().Throw<NotFoundException>();
        }

        // ---- append ----

        [Fact]
        public void AppendEntry_ShouldAddAtTheEnd()
        {
            var notebook = Checklist();
            notebook.ReplaceEntries([Item("Mleko"), Item("Chleb")], Now);

            var entry = notebook.AppendEntry(Item("Jajka"), Now);

            entry.Position.Should().Be(2);
            Ordered(notebook).Select(e => e.Title).Should().Equal("Mleko", "Chleb", "Jajka");
        }

        [Fact]
        public void AppendEntry_ShouldEnforceTheSequenceRules()
        {
            var notebook = Checklist();
            notebook.ReplaceEntries([new NotebookEntryDraft(NotebookEntryKindEnum.Section, "Nabiał")], Now);

            var act = () => notebook.AppendEntry(Item("Mleko", indent: 1), Now);

            act.Should().Throw<InvalidArgumentException>();
        }

        [Fact]
        public void AppendEntry_ShouldRejectADraftWithAnId()
        {
            var act = () => Checklist().AppendEntry(Item("Mleko", id: 5), Now);

            act.Should().Throw<InvalidArgumentException>();
        }
    }
}
