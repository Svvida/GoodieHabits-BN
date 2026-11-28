using Application.Notebooks.Commands.AppendNotebookEntry;
using Application.Notebooks.Commands.CreateNotebook;
using Application.Notebooks.Commands.DeleteNotebook;
using Application.Notebooks.Commands.ReorderNotebooks;
using Application.Notebooks.Commands.ReplaceNotebookEntries;
using Application.Notebooks.Commands.SetNotebookArchived;
using Application.Notebooks.Commands.SetNotebookEntryChecked;
using Application.Notebooks.Commands.SetNotebookPinned;
using Application.Notebooks.Commands.UpdateNotebook;
using Application.Notebooks.Dtos;
using Domain.Enums;
using Domain.Exceptions;
using Domain.Models;
using Domain.ValueObjects;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace Application.Tests.Notebooks
{
    /// <summary>
    /// The notebook writes. Each test clears the change tracker before asserting on the database, so it sees
    /// what was saved rather than what is still in memory.
    /// </summary>
    public class NotebookCommandHandlerTests : TestBase<NotebookCommandHandlerTests>
    {
        private DateTime Now => _fixedTestInstant.ToDateTimeUtc();

        private async Task<int> CreateProfileAsync(string email = "user@test.com", string nickname = "user")
            => (await AddAccountAsync(email, "pass", nickname)).Profile.Id;

        private async Task<Notebook> AddNotebookAsync(
            int userProfileId, string title, NotebookKindEnum kind = NotebookKindEnum.Checklist, int position = 0,
            params NotebookEntryDraft[] entries)
        {
            var notebook = Notebook.Create(userProfileId, title, kind, position: position);
            if (entries.Length > 0)
                notebook.ReplaceEntries(entries, Now);
            _context.Notebooks.Add(notebook);
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();
            return notebook;
        }

        private static NotebookEntryDraft Item(string title, bool isChecked = false, int indent = 0)
            => new(NotebookEntryKindEnum.ChecklistItem, title, IsChecked: isChecked, Indent: indent);

        // ---- Create ---------------------------------------------------------------------------------------

        [Fact]
        public async Task Create_ShouldPutTheNewNotebookAtTheTopAndShiftTheOthersDown()
        {
            var profileId = await CreateProfileAsync();
            var first = await AddNotebookAsync(profileId, "Zakupy", position: 0);
            var second = await AddNotebookAsync(profileId, "Pranie", position: 1);
            var archived = Notebook.Create(profileId, "Stare", NotebookKindEnum.Note, position: 2);
            archived.SetArchived(true);
            _context.Notebooks.Add(archived);
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();

            var handler = new CreateNotebookCommandHandler(_unitOfWork, _mapper, _clockMock.Object);
            var result = await handler.Handle(
                new CreateNotebookCommand("Nowy", NotebookKindEnum.Note, null, [], profileId), CancellationToken.None);

            _context.ChangeTracker.Clear();
            var positions = await _context.Notebooks.ToDictionaryAsync(n => n.Id, n => n.Position);
            positions[result.Id].Should().Be(0);
            positions[first.Id].Should().Be(1);
            positions[second.Id].Should().Be(2);
            positions[archived.Id].Should().Be(3, "archived notebooks keep their place in the ordering too");
        }

        [Fact]
        public async Task Create_ShouldApplyTheInitialEntriesAndReturnThemWithIds()
        {
            var profileId = await CreateProfileAsync();
            var handler = new CreateNotebookCommandHandler(_unitOfWork, _mapper, _clockMock.Object);

            var result = await handler.Handle(new CreateNotebookCommand(
                "Zakupy", NotebookKindEnum.Checklist, "#ff0000",
                [
                    new NotebookEntryInput(NotebookEntryKindEnum.ChecklistItem, "Mleko"),
                    new NotebookEntryInput(NotebookEntryKindEnum.ChecklistItem, "Mąka", new ChecklistItemBody(2m, "kg")),
                    new NotebookEntryInput(NotebookEntryKindEnum.ChecklistItem, "tortowa", Indent: 1),
                ],
                profileId), CancellationToken.None);

            result.Kind.Should().Be(NotebookKindEnum.Checklist);
            result.ColorHex.Should().Be("#FF0000");
            result.Entries.Select(e => e.Title).Should().Equal("Mleko", "Mąka", "tortowa");
            result.Entries.Should().OnlyContain(e => e.Id > 0);
            result.Entries[1].Body.Should().Be(new ChecklistItemBody(2m, "kg"));
            result.Entries[2].Indent.Should().Be(1);
        }

        [Fact]
        public async Task Create_ShouldRejectPastTheNotebookCap()
        {
            var profileId = await CreateProfileAsync();
            _context.Notebooks.AddRange(Enumerable.Range(0, NotebookLimits.MaxNotebooksPerUser)
                .Select(i => Notebook.Create(profileId, $"N{i}", NotebookKindEnum.Note, position: i)));
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();

            var handler = new CreateNotebookCommandHandler(_unitOfWork, _mapper, _clockMock.Object);
            var act = () => handler.Handle(
                new CreateNotebookCommand("Jeszcze jeden", NotebookKindEnum.Note, null, [], profileId), CancellationToken.None);

            await act.Should().ThrowAsync<ConflictException>();
        }

        [Fact]
        public async Task Create_ShouldNotCountAnotherUsersNotebooksTowardTheCapOrShiftThem()
        {
            var owner = await CreateProfileAsync("a@test.com", "aaa");
            var other = await CreateProfileAsync("b@test.com", "bbb");
            var theirs = await AddNotebookAsync(other, "Cudze", position: 0);

            var handler = new CreateNotebookCommandHandler(_unitOfWork, _mapper, _clockMock.Object);
            await handler.Handle(new CreateNotebookCommand("Moje", NotebookKindEnum.Note, null, [], owner), CancellationToken.None);

            _context.ChangeTracker.Clear();
            (await _context.Notebooks.SingleAsync(n => n.Id == theirs.Id)).Position.Should().Be(0);
        }

        // ---- Update / delete / pin / archive --------------------------------------------------------------

        [Fact]
        public async Task Update_ShouldRenameAndRecolourButKeepTheEntries()
        {
            var profileId = await CreateProfileAsync();
            var notebook = await AddNotebookAsync(profileId, "Zakupy", entries: Item("Mleko"));

            var handler = new UpdateNotebookCommandHandler(_unitOfWork, _mapper);
            var result = await handler.Handle(
                new UpdateNotebookCommand(notebook.Id, "Biedronka", "#00aa00", profileId), CancellationToken.None);

            result.Title.Should().Be("Biedronka");
            result.ColorHex.Should().Be("#00AA00");
            result.Entries.Should().ContainSingle(e => e.Title == "Mleko");
        }

        [Fact]
        public async Task Update_ShouldResetTheColourWhenNull()
        {
            var profileId = await CreateProfileAsync();
            var notebook = Notebook.Create(profileId, "Zakupy", NotebookKindEnum.Checklist, "#FF0000");
            _context.Notebooks.Add(notebook);
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();

            var handler = new UpdateNotebookCommandHandler(_unitOfWork, _mapper);
            var result = await handler.Handle(new UpdateNotebookCommand(notebook.Id, "Zakupy", null, profileId), CancellationToken.None);

            result.ColorHex.Should().BeNull();
        }

        [Fact]
        public async Task EveryWrite_ShouldTreatAnotherUsersNotebookAsNotFound()
        {
            var owner = await CreateProfileAsync("a@test.com", "aaa");
            var stranger = await CreateProfileAsync("b@test.com", "bbb");
            var notebook = await AddNotebookAsync(owner, "Zakupy", entries: Item("Mleko"));
            var entryId = (await _context.NotebookEntries.SingleAsync()).Id;
            _context.ChangeTracker.Clear();

            Func<Task>[] writes =
            [
                () => new UpdateNotebookCommandHandler(_unitOfWork, _mapper)
                    .Handle(new UpdateNotebookCommand(notebook.Id, "X", null, stranger), CancellationToken.None),
                () => new DeleteNotebookCommandHandler(_unitOfWork)
                    .Handle(new DeleteNotebookCommand(notebook.Id, stranger), CancellationToken.None),
                () => new SetNotebookPinnedCommandHandler(_unitOfWork, _mapper)
                    .Handle(new SetNotebookPinnedCommand(notebook.Id, true, stranger), CancellationToken.None),
                () => new SetNotebookArchivedCommandHandler(_unitOfWork, _mapper)
                    .Handle(new SetNotebookArchivedCommand(notebook.Id, true, stranger), CancellationToken.None),
                () => new ReplaceNotebookEntriesCommandHandler(_unitOfWork, _mapper, _clockMock.Object)
                    .Handle(new ReplaceNotebookEntriesCommand(notebook.Id, [], stranger), CancellationToken.None),
                () => new AppendNotebookEntryCommandHandler(_unitOfWork, _mapper, _clockMock.Object)
                    .Handle(new AppendNotebookEntryCommand(notebook.Id, new NotebookEntryInput(NotebookEntryKindEnum.ChecklistItem, "X"), stranger), CancellationToken.None),
                () => new SetNotebookEntryCheckedCommandHandler(_unitOfWork, _mapper, _clockMock.Object)
                    .Handle(new SetNotebookEntryCheckedCommand(notebook.Id, entryId, true, stranger), CancellationToken.None),
            ];

            foreach (var write in writes)
                await write.Should().ThrowAsync<NotFoundException>();

            _context.ChangeTracker.Clear();
            var untouched = await _context.Notebooks.Include(n => n.Entries).SingleAsync();
            untouched.Title.Should().Be("Zakupy");
            untouched.IsPinned.Should().BeFalse();
            untouched.IsArchived.Should().BeFalse();
            untouched.Entries.Should().ContainSingle(e => !e.IsChecked);
        }

        [Fact]
        public async Task Delete_ShouldRemoveTheNotebookAndItsEntries()
        {
            var profileId = await CreateProfileAsync();
            var notebook = await AddNotebookAsync(profileId, "Zakupy", entries: [Item("Mleko"), Item("Chleb")]);

            await new DeleteNotebookCommandHandler(_unitOfWork)
                .Handle(new DeleteNotebookCommand(notebook.Id, profileId), CancellationToken.None);

            _context.ChangeTracker.Clear();
            (await _context.Notebooks.AnyAsync()).Should().BeFalse();
            (await _context.NotebookEntries.AnyAsync()).Should().BeFalse();
        }

        [Fact]
        public async Task PinAndArchive_ShouldBeIdempotent()
        {
            var profileId = await CreateProfileAsync();
            var notebook = await AddNotebookAsync(profileId, "Zakupy");
            var pin = new SetNotebookPinnedCommandHandler(_unitOfWork, _mapper);
            var archive = new SetNotebookArchivedCommandHandler(_unitOfWork, _mapper);

            await pin.Handle(new SetNotebookPinnedCommand(notebook.Id, true, profileId), CancellationToken.None);
            var pinned = await pin.Handle(new SetNotebookPinnedCommand(notebook.Id, true, profileId), CancellationToken.None);
            await archive.Handle(new SetNotebookArchivedCommand(notebook.Id, true, profileId), CancellationToken.None);
            var archived = await archive.Handle(new SetNotebookArchivedCommand(notebook.Id, true, profileId), CancellationToken.None);

            pinned.IsPinned.Should().BeTrue();
            archived.IsArchived.Should().BeTrue();
            archived.IsPinned.Should().BeTrue();
        }

        // ---- Reorder --------------------------------------------------------------------------------------

        [Fact]
        public async Task Reorder_ShouldMakeTheIndexThePosition()
        {
            var profileId = await CreateProfileAsync();
            var a = await AddNotebookAsync(profileId, "A", position: 0);
            var b = await AddNotebookAsync(profileId, "B", position: 1);
            var c = await AddNotebookAsync(profileId, "C", position: 2);

            await new ReorderNotebooksCommandHandler(_unitOfWork)
                .Handle(new ReorderNotebooksCommand([c.Id, a.Id, b.Id], profileId), CancellationToken.None);

            _context.ChangeTracker.Clear();
            var positions = await _context.Notebooks.ToDictionaryAsync(n => n.Id, n => n.Position);
            positions[c.Id].Should().Be(0);
            positions[a.Id].Should().Be(1);
            positions[b.Id].Should().Be(2);
        }

        [Fact]
        public async Task Reorder_ShouldRejectAListThatIsNotExactlyTheUsersNotebooks()
        {
            var profileId = await CreateProfileAsync("a@test.com", "aaa");
            var stranger = await CreateProfileAsync("b@test.com", "bbb");
            var a = await AddNotebookAsync(profileId, "A", position: 0);
            var b = await AddNotebookAsync(profileId, "B", position: 1);
            var theirs = await AddNotebookAsync(stranger, "Cudze");
            var handler = new ReorderNotebooksCommandHandler(_unitOfWork);

            int[][] badLists = [[a.Id], [a.Id, b.Id, theirs.Id], [a.Id, theirs.Id], []];
            foreach (var ids in badLists)
            {
                var act = () => handler.Handle(new ReorderNotebooksCommand(ids, profileId), CancellationToken.None);
                await act.Should().ThrowAsync<InvalidArgumentException>();
            }

            _context.ChangeTracker.Clear();
            (await _context.Notebooks.SingleAsync(n => n.Id == a.Id)).Position.Should().Be(0);
            (await _context.Notebooks.SingleAsync(n => n.Id == b.Id)).Position.Should().Be(1);
        }

        // ---- Entries --------------------------------------------------------------------------------------

        [Fact]
        public async Task ReplaceEntries_ShouldUpdateCreateDeleteAndReorderKeepingIds()
        {
            var profileId = await CreateProfileAsync();
            var notebook = await AddNotebookAsync(profileId, "Zakupy", entries: [Item("Mleko"), Item("Chleb"), Item("Masło")]);
            var ids = (await _context.NotebookEntries.OrderBy(e => e.Position).ToListAsync()).Select(e => e.Id).ToList();
            _context.ChangeTracker.Clear();

            var handler = new ReplaceNotebookEntriesCommandHandler(_unitOfWork, _mapper, _clockMock.Object);
            var result = await handler.Handle(new ReplaceNotebookEntriesCommand(notebook.Id,
            [
                new NotebookEntryInput(NotebookEntryKindEnum.ChecklistItem, "Masło extra", Id: ids[2]),
                new NotebookEntryInput(NotebookEntryKindEnum.ChecklistItem, "Jajka"),
                new NotebookEntryInput(NotebookEntryKindEnum.ChecklistItem, "Mleko", IsChecked: true, Id: ids[0]),
            ], profileId), CancellationToken.None);

            result.Entries.Select(e => e.Title).Should().Equal("Masło extra", "Jajka", "Mleko");
            result.Entries[0].Id.Should().Be(ids[2]);
            result.Entries[2].Id.Should().Be(ids[0]);
            result.Entries[1].Id.Should().BeGreaterThan(0).And.NotBe(ids[1]);
            result.Entries[2].CheckedAt.Should().Be(Now);

            _context.ChangeTracker.Clear();
            var saved = await _context.NotebookEntries.OrderBy(e => e.Position).ToListAsync();
            saved.Select(e => e.Title).Should().Equal("Masło extra", "Jajka", "Mleko");
            saved.Select(e => e.Position).Should().Equal(0, 1, 2);
            saved.Should().NotContain(e => e.Id == ids[1], "Chleb was left out of the list");
        }

        [Fact]
        public async Task ReplaceEntries_ShouldRejectAnIdFromAnotherNotebookAndChangeNothing()
        {
            var profileId = await CreateProfileAsync();
            var notebook = await AddNotebookAsync(profileId, "Zakupy", entries: Item("Mleko"));
            var other = await AddNotebookAsync(profileId, "Inne", entries: Item("Cudze"));
            var foreignId = (await _context.NotebookEntries.SingleAsync(e => e.NotebookId == other.Id)).Id;
            _context.ChangeTracker.Clear();

            var handler = new ReplaceNotebookEntriesCommandHandler(_unitOfWork, _mapper, _clockMock.Object);
            var act = () => handler.Handle(new ReplaceNotebookEntriesCommand(notebook.Id,
                [new NotebookEntryInput(NotebookEntryKindEnum.ChecklistItem, "Przejęte", Id: foreignId)], profileId),
                CancellationToken.None);

            await act.Should().ThrowAsync<NotFoundException>();
            _context.ChangeTracker.Clear();
            (await _context.NotebookEntries.Where(e => e.NotebookId == notebook.Id).Select(e => e.Title).ToListAsync())
                .Should().Equal("Mleko");
            (await _context.NotebookEntries.SingleAsync(e => e.Id == foreignId)).Title.Should().Be("Cudze");
        }

        [Fact]
        public async Task ReplaceEntries_ShouldRejectAnEntryKindTheNotebookKindDoesNotAllow()
        {
            var profileId = await CreateProfileAsync();
            var notebook = await AddNotebookAsync(profileId, "Notatka", NotebookKindEnum.Note);

            var handler = new ReplaceNotebookEntriesCommandHandler(_unitOfWork, _mapper, _clockMock.Object);
            var act = () => handler.Handle(new ReplaceNotebookEntriesCommand(notebook.Id,
                [new NotebookEntryInput(NotebookEntryKindEnum.ChecklistItem, "Mleko")], profileId), CancellationToken.None);

            await act.Should().ThrowAsync<InvalidArgumentException>();
        }

        [Fact]
        public async Task ReplaceEntries_WithAnEmptyListShouldClearTheNotebook()
        {
            var profileId = await CreateProfileAsync();
            var notebook = await AddNotebookAsync(profileId, "Zakupy", entries: [Item("Mleko"), Item("Chleb")]);

            var result = await new ReplaceNotebookEntriesCommandHandler(_unitOfWork, _mapper, _clockMock.Object)
                .Handle(new ReplaceNotebookEntriesCommand(notebook.Id, [], profileId), CancellationToken.None);

            result.Entries.Should().BeEmpty();
            _context.ChangeTracker.Clear();
            (await _context.NotebookEntries.AnyAsync()).Should().BeFalse();
        }

        [Fact]
        public async Task Append_ShouldAddAtTheEndAndReturnTheWholeNotebook()
        {
            var profileId = await CreateProfileAsync();
            var notebook = await AddNotebookAsync(profileId, "Zakupy", entries: [Item("Mleko"), Item("Chleb")]);

            var result = await new AppendNotebookEntryCommandHandler(_unitOfWork, _mapper, _clockMock.Object)
                .Handle(new AppendNotebookEntryCommand(notebook.Id,
                    new NotebookEntryInput(NotebookEntryKindEnum.ChecklistItem, "Jajka", new ChecklistItemBody(10m, "szt")), profileId),
                    CancellationToken.None);

            result.Entries.Select(e => e.Title).Should().Equal("Mleko", "Chleb", "Jajka");
            result.Entries[2].Id.Should().BeGreaterThan(0);
            result.Entries[2].Body.Should().Be(new ChecklistItemBody(10m, "szt"));
        }

        [Fact]
        public async Task Tick_ShouldBeIdempotentAndKeepTheFirstCheckedAt()
        {
            var profileId = await CreateProfileAsync();
            var notebook = await AddNotebookAsync(profileId, "Zakupy", entries: [Item("Mleko"), Item("Chleb")]);
            var entryId = (await _context.NotebookEntries.SingleAsync(e => e.Title == "Chleb")).Id;
            _context.ChangeTracker.Clear();
            var handler = new SetNotebookEntryCheckedCommandHandler(_unitOfWork, _mapper, _clockMock.Object);

            await handler.Handle(new SetNotebookEntryCheckedCommand(notebook.Id, entryId, true, profileId), CancellationToken.None);
            _context.ChangeTracker.Clear();
            _clockMock.Setup(c => c.GetCurrentInstant()).Returns(_fixedTestInstant.Plus(NodaTime.Duration.FromHours(1)));
            var result = await handler.Handle(new SetNotebookEntryCheckedCommand(notebook.Id, entryId, true, profileId), CancellationToken.None);

            var ticked = result.Entries.Single(e => e.Id == entryId);
            ticked.IsChecked.Should().BeTrue();
            ticked.CheckedAt.Should().Be(Now);
            result.Entries.Select(e => e.Title).Should().Equal("Mleko", "Chleb");

            var unticked = await handler.Handle(new SetNotebookEntryCheckedCommand(notebook.Id, entryId, false, profileId), CancellationToken.None);
            unticked.Entries.Single(e => e.Id == entryId).CheckedAt.Should().BeNull();
        }

        [Fact]
        public async Task Tick_ShouldRejectAnEntryOfAnotherNotebook()
        {
            var profileId = await CreateProfileAsync();
            var notebook = await AddNotebookAsync(profileId, "Zakupy", entries: Item("Mleko"));
            var other = await AddNotebookAsync(profileId, "Inne", entries: Item("Cudze"));
            var foreignId = (await _context.NotebookEntries.SingleAsync(e => e.NotebookId == other.Id)).Id;
            _context.ChangeTracker.Clear();

            var act = () => new SetNotebookEntryCheckedCommandHandler(_unitOfWork, _mapper, _clockMock.Object)
                .Handle(new SetNotebookEntryCheckedCommand(notebook.Id, foreignId, true, profileId), CancellationToken.None);

            await act.Should().ThrowAsync<NotFoundException>();
        }
    }
}
