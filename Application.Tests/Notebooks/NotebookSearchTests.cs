using Application.Notebooks.Common;
using Application.Notebooks.Queries.GetNotebooks;
using Domain.Enums;
using Domain.Models;
using Domain.ValueObjects;
using FluentAssertions;

namespace Application.Tests.Notebooks
{
    /// <summary>
    /// <c>GET /notebooks?search=</c>. InMemory's <c>Contains</c> is ordinal (case-sensitive) where SQL Server's
    /// collation is not, so these tests match case exactly; case and diacritics are a property of the database.
    /// </summary>
    public class NotebookSearchTests : TestBase<NotebookSearchTests>
    {
        private DateTime Now => _fixedTestInstant.ToDateTimeUtc();
        private int _profileId;
        private Notebook _shopping = null!, _wash = null!, _note = null!, _archived = null!;

        private async Task SeedAsync()
        {
            _profileId = (await AddAccountAsync("a@test.com", "pass", "aaa")).Profile.Id;
            var stranger = (await AddAccountAsync("b@test.com", "pass", "bbb")).Profile.Id;

            _shopping = Add(Notebook.Create(_profileId, "Zakupy", NotebookKindEnum.Checklist, position: 0),
                new NotebookEntryDraft(NotebookEntryKindEnum.ChecklistItem, "Mleko"),
                new NotebookEntryDraft(NotebookEntryKindEnum.ChecklistItem, "Mąka", new ChecklistItemBody(2m, "kg", "tortowa")));

            _wash = Add(Notebook.Create(_profileId, "Pranie", NotebookKindEnum.Catalog, position: 1),
                new NotebookEntryDraft(NotebookEntryKindEnum.CatalogItem, "Pościel",
                    new CatalogItemBody([new CatalogField("Temperatura", "30 °C"), new CatalogField("Cykl", "delikatny")])));

            _note = Add(Notebook.Create(_profileId, "Przepis", NotebookKindEnum.Note, position: 2),
                new NotebookEntryDraft(NotebookEntryKindEnum.RichText, null, new RichTextBody("Ciasto: mąka, jajka, **mleko**")));

            _archived = Notebook.Create(_profileId, "Stare zakupy", NotebookKindEnum.Checklist, position: 3);
            _archived.ReplaceEntries([new NotebookEntryDraft(NotebookEntryKindEnum.ChecklistItem, "Mleko")], Now);
            _archived.SetArchived(true);
            _context.Notebooks.Add(_archived);

            Add(Notebook.Create(stranger, "Cudze zakupy", NotebookKindEnum.Checklist),
                new NotebookEntryDraft(NotebookEntryKindEnum.ChecklistItem, "Mleko"));

            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();
        }

        private Notebook Add(Notebook notebook, params NotebookEntryDraft[] entries)
        {
            notebook.ReplaceEntries(entries, Now);
            _context.Notebooks.Add(notebook);
            return notebook;
        }

        private async Task<List<int>> SearchAsync(string? search, bool? archived = null)
            => (await new GetNotebooksQueryHandler(_unitOfWork, _mapper)
                    .Handle(new GetNotebooksQuery(_profileId, archived, search), CancellationToken.None))
                .Select(n => n.Id).ToList();

        [Fact]
        public async Task Search_ShouldMatchTitles()
        {
            await SeedAsync();
            (await SearchAsync("Pranie")).Should().Equal(_wash.Id);
        }

        [Fact]
        public async Task Search_ShouldMatchEntryTitlesNotesMarkdownAndCatalogFields()
        {
            await SeedAsync();

            (await SearchAsync("tortowa")).Should().Equal(_shopping.Id);           // checklist item note
            (await SearchAsync("jajka")).Should().Equal(_note.Id);                 // markdown
            (await SearchAsync("30 °C")).Should().Equal(_wash.Id);                 // catalog value (two words)
            (await SearchAsync("delikatny")).Should().Equal(_wash.Id);
            (await SearchAsync("Temperatura")).Should().Equal(_wash.Id);           // catalog label
        }

        [Fact]
        public async Task Search_ShouldRequireEveryWordSomewhereInTheNotebook()
        {
            await SeedAsync();

            // "Pościel" is an entry, "Pranie" the title — different places, same notebook.
            (await SearchAsync("Pranie Pościel")).Should().Equal(_wash.Id);
            (await SearchAsync("Pranie Mleko")).Should().BeEmpty();
        }

        [Fact]
        public async Task Search_ShouldCoverTheArchiveUnlessToldOtherwise()
        {
            await SeedAsync();

            (await SearchAsync("Mleko")).Should().Equal(_shopping.Id, _archived.Id);
            (await SearchAsync("Mleko", archived: false)).Should().Equal(_shopping.Id);
            (await SearchAsync("Mleko", archived: true)).Should().Equal(_archived.Id);
        }

        [Fact]
        public async Task NoSearch_ShouldStillDefaultToTheMainGrid()
        {
            await SeedAsync();

            (await SearchAsync(null)).Should().Equal(_shopping.Id, _wash.Id, _note.Id);
            (await SearchAsync("   ")).Should().Equal(_shopping.Id, _wash.Id, _note.Id);
        }

        [Fact]
        public async Task Search_ShouldNotMatchJsonKeyNamesOrDiscriminators()
        {
            await SeedAsync();

            // These occur in the stored JSON bodies, not in anything a user wrote.
            (await SearchAsync("markdown")).Should().BeEmpty();
            (await SearchAsync("RichText")).Should().BeEmpty();
            (await SearchAsync("quantity")).Should().BeEmpty();
        }

        [Fact]
        public async Task Search_ShouldNeverReturnAnotherUsersNotebooks()
        {
            await SeedAsync();
            (await SearchAsync("Cudze")).Should().BeEmpty();
        }

        [Fact]
        public async Task Search_ShouldReturnTheSameCardShapeAsTheGrid()
        {
            await SeedAsync();

            var card = (await new GetNotebooksQueryHandler(_unitOfWork, _mapper)
                .Handle(new GetNotebooksQuery(_profileId, null, "tortowa"), CancellationToken.None)).Single();

            card.EntryCount.Should().Be(2);
            card.UncheckedCount.Should().Be(2);
            card.Preview.Select(e => e.Title).Should().Equal("Mleko", "Mąka");
        }

        [Theory]
        [InlineData(null, 0)]
        [InlineData("  ", 0)]
        [InlineData(" mleko  chleb\tmleko ", 2)]
        [InlineData("Mleko mleko", 1)]
        public void Terms_ShouldSplitOnWhitespaceAndDropDuplicates(string? search, int count)
            => NotebookSearch.Terms(search).Should().HaveCount(count);

        [Fact]
        public void Validator_ShouldCapLengthAndWordCount()
        {
            var validator = new GetNotebooksQueryValidator();

            validator.Validate(new GetNotebooksQuery(1, null, "mleko chleb")).IsValid.Should().BeTrue();
            validator.Validate(new GetNotebooksQuery(1, null, new string('a', NotebookSearch.MaxLength + 1))).IsValid.Should().BeFalse();
            validator.Validate(new GetNotebooksQuery(1, null, string.Join(' ', Enumerable.Range(0, NotebookSearch.MaxTerms + 1).Select(i => $"w{i}"))))
                .IsValid.Should().BeFalse();
        }
    }
}
