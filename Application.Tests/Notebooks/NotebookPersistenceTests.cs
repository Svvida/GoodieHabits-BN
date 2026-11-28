using Domain.Enums;
using Domain.Models;
using Domain.ValueObjects;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace Application.Tests.Notebooks
{
    /// <summary>
    /// What InMemory can prove about the mapping: the body converter round-trips every body type, and the
    /// aggregate's full replacement persists as updates, inserts and deletes.
    /// </summary>
    public class NotebookPersistenceTests : TestBase<NotebookPersistenceTests>
    {
        private static readonly DateTime Now = new(2026, 11, 28, 12, 0, 0, DateTimeKind.Utc);

        private async Task<int> SaveAsync(Notebook notebook)
        {
            _context.Notebooks.Add(notebook);
            await _context.SaveChangesAsync();
            _context.ChangeTracker.Clear();
            return notebook.Id;
        }

        private Task<Notebook?> ReloadAsync(int id, int userProfileId)
        {
            _context.ChangeTracker.Clear();
            return _unitOfWork.Notebooks.GetOwnedByIdAsync(id, userProfileId, asNoTracking: false);
        }

        [Fact]
        public async Task Bodies_ShouldRoundTripThroughTheJsonColumn()
        {
            var account = await AddAccountAsync("a@example.com", "hash", "nick");
            var profileId = account.Profile.Id;
            var notebook = Notebook.Create(profileId, "Pranie", NotebookKindEnum.Catalog);
            notebook.ReplaceEntries(
            [
                new NotebookEntryDraft(NotebookEntryKindEnum.Section, "Sypialnia"),
                new NotebookEntryDraft(NotebookEntryKindEnum.CatalogItem, "Pościel",
                    new CatalogItemBody([new CatalogField("Temperatura", "30 °C"), new CatalogField("Cykl", "delikatny")], "bez wybielacza")),
                new NotebookEntryDraft(NotebookEntryKindEnum.RichText, null, new RichTextBody("**Uwaga:** suszyć na płasko")),
            ], Now);
            var id = await SaveAsync(notebook);

            var loaded = await ReloadAsync(id, profileId);

            var entries = loaded!.Entries.OrderBy(e => e.Position).ToList();
            entries[0].Body.Should().BeNull();
            var catalog = entries[1].Body.Should().BeOfType<CatalogItemBody>().Subject;
            catalog.Fields.Should().Equal(new CatalogField("Temperatura", "30 °C"), new CatalogField("Cykl", "delikatny"));
            catalog.Note.Should().Be("bez wybielacza");
            entries[2].Body.Should().Be(new RichTextBody("**Uwaga:** suszyć na płasko"));
        }

        [Fact]
        public async Task ChecklistItemBody_ShouldRoundTrip()
        {
            var account = await AddAccountAsync("a@example.com", "hash", "nick");
            var notebook = Notebook.Create(account.Profile.Id, "Zakupy", NotebookKindEnum.Checklist);
            notebook.ReplaceEntries([new NotebookEntryDraft(NotebookEntryKindEnum.ChecklistItem, "Mąka", new ChecklistItemBody(2.5m, "kg", "tortowa"))], Now);
            var id = await SaveAsync(notebook);

            var loaded = await ReloadAsync(id, account.Profile.Id);

            loaded!.Entries.Single().Body.Should().Be(new ChecklistItemBody(2.5m, "kg", "tortowa"));
        }

        [Fact]
        public async Task ReplaceEntries_ShouldPersistUpdatesInsertsAndDeletes()
        {
            var account = await AddAccountAsync("a@example.com", "hash", "nick");
            var profileId = account.Profile.Id;
            var notebook = Notebook.Create(profileId, "Zakupy", NotebookKindEnum.Checklist);
            notebook.ReplaceEntries(
            [
                new NotebookEntryDraft(NotebookEntryKindEnum.ChecklistItem, "Mleko"),
                new NotebookEntryDraft(NotebookEntryKindEnum.ChecklistItem, "Chleb"),
            ], Now);
            var id = await SaveAsync(notebook);

            var tracked = await ReloadAsync(id, profileId);
            var bread = tracked!.Entries.Single(e => e.Title == "Chleb");
            tracked.ReplaceEntries(
            [
                new NotebookEntryDraft(NotebookEntryKindEnum.ChecklistItem, "Chleb razowy", IsChecked: true, Id: bread.Id),
                new NotebookEntryDraft(NotebookEntryKindEnum.ChecklistItem, "Jajka"),
            ], Now);
            await _context.SaveChangesAsync();

            var loaded = await ReloadAsync(id, profileId);
            var entries = loaded!.Entries.OrderBy(e => e.Position).ToList();
            entries.Select(e => e.Title).Should().Equal("Chleb razowy", "Jajka");
            entries[0].Id.Should().Be(bread.Id);
            entries[0].IsChecked.Should().BeTrue();
            (await _context.NotebookEntries.CountAsync(e => e.NotebookId == id)).Should().Be(2, "the dropped entry is deleted, not orphaned");
        }

        [Fact]
        public async Task GetOwnedByIdAsync_ShouldNotReturnAnotherUsersNotebook()
        {
            var owner = await AddAccountAsync("a@example.com", "hash", "nick");
            var other = await AddAccountAsync("b@example.com", "hash", "other");
            var id = await SaveAsync(Notebook.Create(owner.Profile.Id, "Zakupy", NotebookKindEnum.Checklist));

            var loaded = await _unitOfWork.Notebooks.GetOwnedByIdAsync(id, other.Profile.Id, asNoTracking: true);

            loaded.Should().BeNull();
        }
    }
}
