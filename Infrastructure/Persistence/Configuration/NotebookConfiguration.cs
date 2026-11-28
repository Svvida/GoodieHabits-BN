using Domain.Models;
using Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configuration
{
    internal class NotebookConfiguration : IEntityTypeConfiguration<Notebook>
    {
        public void Configure(EntityTypeBuilder<Notebook> builder)
        {
            builder.ToTable("Notebooks");
            builder.HasKey(n => n.Id);

            builder.HasIndex(n => new { n.UserProfileId, n.Position });

            builder.Property(n => n.Title)
                .HasMaxLength(NotebookLimits.NotebookTitleMaxLength)
                .IsRequired();

            builder.Property(n => n.Kind)
                .IsRequired();

            builder.Property(n => n.ColorHex)
                .HasMaxLength(7);

            builder.Property(n => n.IsPinned)
                .HasDefaultValue(false)
                .IsRequired();

            builder.Property(n => n.IsArchived)
                .HasDefaultValue(false)
                .IsRequired();

            builder.Property(n => n.Position)
                .IsRequired();

            // Cascade: this is the only path from UserProfile to notebooks and on to entries, so — unlike the
            // finance and workouts tables — there is no multiple-cascade-path problem to design around.
            builder.HasOne(n => n.UserProfile)
                .WithMany(u => u.Notebooks)
                .HasForeignKey(n => n.UserProfileId)
                .OnDelete(DeleteBehavior.Cascade);

            // The notebook owns its entries — ReplaceEntries removing one from the collection deletes it.
            builder.HasMany(n => n.Entries)
                .WithOne(e => e.Notebook)
                .HasForeignKey(e => e.NotebookId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}
