using Application.Notebooks.Common;
using Application.Notebooks.Queries.GetNotebookById;
using Application.Notebooks.Queries.GetNotebooks;
using Domain.Enums;
using Domain.Exceptions;
using Domain.Models;
using Domain.ValueObjects;
using FluentAssertions;

namespace Application.Tests.Notebooks
{
    public class NotebookQueryHandlerTests : TestBase<NotebookQueryHandlerTests>
    {
        private DateTime Now => _fixedTestInstant.ToDateTimeUtc();

        private async Task<int> CreateProfileAsync(string email = "user@test.com", string nickname = "user")
            => (await AddAccountAsync(email, "pass", nickname)).Profile.Id;

        private async Task<Notebook> AddAsync(Notebook notebook, params NotebookEntryDraft[] entries)
        {
            if (entries.Length > 0)
                notebook.ReplaceEntries(entries, Now);
            _context.Notebooks.Add(notebook);
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();
            return notebook;
        }

        private static NotebookEntryDraft Item(string title, bool isChecked = false)
            => new(NotebookEntryKindEnum.ChecklistItem, title, IsChecked: isChecked);

        [Fact]
        public async Task GetNotebooks_ShouldListPinnedFirstThenByPosition()
        {
            var profileId = await CreateProfileAsync();
            await AddAsync(Notebook.Create(profileId, "A", NotebookKindEnum.Note, position: 0));
            var pinned = Notebook.Create(profileId, "Pinned", NotebookKindEnum.Note, position: 2);
            pinned.SetPinned(true);
            await AddAsync(pinned);
            await AddAsync(Notebook.Create(profileId, "B", NotebookKindEnum.Note, position: 1));

            var result = await new GetNotebooksQueryHandler(_unitOfWork, _mapper)
                .Handle(new GetNotebooksQuery(profileId, Archived: false), CancellationToken.None);

            result.Select(n => n.Title).Should().Equal("Pinned", "A", "B");
        }

        [Fact]
        public async Task GetNotebooks_ShouldSeparateTheArchiveAndExcludeOtherUsers()
        {
            var profileId = await CreateProfileAsync("a@test.com", "aaa");
            var stranger = await CreateProfileAsync("b@test.com", "bbb");
            await AddAsync(Notebook.Create(profileId, "Aktywny", NotebookKindEnum.Note));
            var archived = Notebook.Create(profileId, "Archiwum", NotebookKindEnum.Note, position: 1);
            archived.SetArchived(true);
            await AddAsync(archived);
            await AddAsync(Notebook.Create(stranger, "Cudzy", NotebookKindEnum.Note));
            var handler = new GetNotebooksQueryHandler(_unitOfWork, _mapper);

            var main = await handler.Handle(new GetNotebooksQuery(profileId, Archived: false), CancellationToken.None);
            var archive = await handler.Handle(new GetNotebooksQuery(profileId, Archived: true), CancellationToken.None);

            main.Select(n => n.Title).Should().Equal("Aktywny");
            archive.Select(n => n.Title).Should().Equal("Archiwum");
        }

        [Fact]
        public async Task GetNotebooks_ShouldCountItemsAndPreviewFiveWithCheckedOnesLast()
        {
            var profileId = await CreateProfileAsync();
            await AddAsync(Notebook.Create(profileId, "Zakupy", NotebookKindEnum.Checklist),
                new NotebookEntryDraft(NotebookEntryKindEnum.Section, "Nabiał"),
                Item("Mleko", isChecked: true),
                Item("Ser"),
                Item("Jogurt"),
                new NotebookEntryDraft(NotebookEntryKindEnum.Section, "Pieczywo"),
                Item("Chleb"),
                Item("Bułki", isChecked: true));

            var card = (await new GetNotebooksQueryHandler(_unitOfWork, _mapper)
                .Handle(new GetNotebooksQuery(profileId, false), CancellationToken.None)).Single();

            card.EntryCount.Should().Be(7);
            card.UncheckedCount.Should().Be(3, "sections don't count, checked items don't count");
            card.CheckedCount.Should().Be(2);
            card.Preview.Should().HaveCount(NotebookPreview.EntryCount);
            card.Preview.Select(e => e.Title).Should().Equal("Nabiał", "Ser", "Jogurt", "Pieczywo", "Chleb");
        }

        [Fact]
        public async Task GetNotebooks_ShouldFillThePreviewWithCheckedItemsWhenFewAreLeft()
        {
            var profileId = await CreateProfileAsync();
            await AddAsync(Notebook.Create(profileId, "Zakupy", NotebookKindEnum.Checklist),
                Item("Mleko", isChecked: true),
                Item("Ser"),
                Item("Chleb", isChecked: true));

            var card = (await new GetNotebooksQueryHandler(_unitOfWork, _mapper)
                .Handle(new GetNotebooksQuery(profileId, false), CancellationToken.None)).Single();

            card.Preview.Select(e => e.Title).Should().Equal("Ser", "Mleko", "Chleb");
        }

        [Fact]
        public async Task GetNotebooks_ShouldCutLongMarkdownInThePreviewButNotInTheNotebook()
        {
            var profileId = await CreateProfileAsync();
            var markdown = new string('a', 1000);
            var notebook = await AddAsync(Notebook.Create(profileId, "Notatka", NotebookKindEnum.Note),
                new NotebookEntryDraft(NotebookEntryKindEnum.RichText, null, new RichTextBody(markdown)));

            var card = (await new GetNotebooksQueryHandler(_unitOfWork, _mapper)
                .Handle(new GetNotebooksQuery(profileId, false), CancellationToken.None)).Single();
            var full = await new GetNotebookByIdQueryHandler(_unitOfWork, _mapper)
                .Handle(new GetNotebookByIdQuery(notebook.Id, profileId), CancellationToken.None);

            card.Preview.Single().Body.Should().BeOfType<RichTextBody>()
                .Which.Markdown.Should().HaveLength(NotebookPreview.MarkdownLength);
            full.Entries.Single().Body.Should().BeOfType<RichTextBody>()
                .Which.Markdown.Should().HaveLength(1000);
        }

        [Fact]
        public void Truncate_ShouldNotSplitASurrogatePair()
        {
            // 299 ASCII chars, then an emoji straddling the cut.
            var markdown = new string('a', NotebookPreview.MarkdownLength - 1) + "😀" + "tail";

            var cut = (RichTextBody)NotebookPreview.Truncate(new RichTextBody(markdown))!;

            cut.Markdown.Should().Be(new string('a', NotebookPreview.MarkdownLength - 1));
        }

        [Fact]
        public async Task GetById_ShouldReturnEntriesInOrderWithTheirBodies()
        {
            var profileId = await CreateProfileAsync();
            var notebook = await AddAsync(Notebook.Create(profileId, "Pranie", NotebookKindEnum.Catalog),
                new NotebookEntryDraft(NotebookEntryKindEnum.Section, "Sypialnia"),
                new NotebookEntryDraft(NotebookEntryKindEnum.CatalogItem, "Pościel",
                    new CatalogItemBody([new CatalogField("Temperatura", "30 °C"), new CatalogField("Cykl", "delikatny")])),
                new NotebookEntryDraft(NotebookEntryKindEnum.CatalogItem, "Poszewki", Indent: 1));

            var result = await new GetNotebookByIdQueryHandler(_unitOfWork, _mapper)
                .Handle(new GetNotebookByIdQuery(notebook.Id, profileId), CancellationToken.None);

            result.Kind.Should().Be(NotebookKindEnum.Catalog);
            result.Entries.Select(e => e.Title).Should().Equal("Sypialnia", "Pościel", "Poszewki");
            result.Entries[1].Body.Should().BeOfType<CatalogItemBody>()
                .Which.Fields.Select(f => f.Value).Should().Equal("30 °C", "delikatny");
            result.Entries[2].Indent.Should().Be(1);
        }

        [Fact]
        public async Task GetById_ShouldTreatAnotherUsersNotebookAsNotFound()
        {
            var owner = await CreateProfileAsync("a@test.com", "aaa");
            var stranger = await CreateProfileAsync("b@test.com", "bbb");
            var notebook = await AddAsync(Notebook.Create(owner, "Moje", NotebookKindEnum.Note));

            var act = () => new GetNotebookByIdQueryHandler(_unitOfWork, _mapper)
                .Handle(new GetNotebookByIdQuery(notebook.Id, stranger), CancellationToken.None);

            await act.Should().ThrowAsync<NotFoundException>();
        }
    }
}
