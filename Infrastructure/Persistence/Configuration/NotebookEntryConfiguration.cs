using System.Text.Json;
using System.Text.Json.Serialization;
using Domain.Models;
using Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Infrastructure.Persistence.Configuration
{
    internal class NotebookEntryConfiguration : IEntityTypeConfiguration<NotebookEntry>
    {
        private static readonly JsonSerializerOptions _jsonOptions = new()
        {
            // Respects the [JsonPolymorphic] attributes on NotebookEntryBody; nulls are left out to keep rows small.
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };

        public void Configure(EntityTypeBuilder<NotebookEntry> builder)
        {
            builder.ToTable("NotebookEntries");
            builder.HasKey(e => e.Id);

            builder.HasIndex(e => new { e.NotebookId, e.Position });

            builder.Property(e => e.Position)
                .IsRequired();

            builder.Property(e => e.Indent)
                .HasDefaultValue(0)
                .IsRequired();

            builder.Property(e => e.Kind)
                .IsRequired();

            builder.Property(e => e.Title)
                .HasMaxLength(NotebookLimits.EntryTitleMaxLength);

            builder.Property(e => e.IsChecked)
                .HasDefaultValue(false)
                .IsRequired();

            builder.Property(e => e.CheckedAt)
                .IsRequired(false);

            builder.Property(e => e.SearchText)
                .HasColumnType("nvarchar(max)")
                .IsRequired();

            // Serialized against the base type so the "type" discriminator is written. The comparer compares the
            // JSON, so a replaced body with the same content is not an update and a changed one always is.
            builder.Property(e => e.Body)
                .HasColumnType("nvarchar(max)")
                .IsRequired(false)
                .HasConversion(
                    v => Serialize(v),
                    v => Deserialize(v),
                    new ValueComparer<NotebookEntryBody?>(
                        (a, b) => Serialize(a) == Serialize(b),
                        v => Serialize(v).GetHashCode(),
                        v => Deserialize(Serialize(v))));
        }

        private static string Serialize(NotebookEntryBody? body)
            => body is null ? string.Empty : JsonSerializer.Serialize(body, typeof(NotebookEntryBody), _jsonOptions);

        private static NotebookEntryBody? Deserialize(string json)
            => string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<NotebookEntryBody>(json, _jsonOptions);
    }
}
