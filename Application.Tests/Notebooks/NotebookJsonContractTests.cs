using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Application.Common.Json;
using Application.Notebooks.Commands.ReplaceNotebookEntries;
using Application.Notebooks.Dtos;
using Domain.Enums;
using Domain.ValueObjects;
using FluentAssertions;

namespace Application.Tests.Notebooks
{
    /// <summary>
    /// The wire format of entry bodies: the <c>type</c> discriminator, string enums, and key order not
    /// mattering. The options mirror <c>Api/Program.cs</c> (the test project doesn't reference Api).
    /// </summary>
    public class NotebookJsonContractTests
    {
        private static readonly JsonSerializerOptions ApiOptions = new(JsonSerializerDefaults.Web)
        {
            AllowOutOfOrderMetadataProperties = true,
            Converters = { new JsonStringEnumConverter() },
            TypeInfoResolver = new DefaultJsonTypeInfoResolver()
                .WithAddedModifier(PolymorphicJsonModifiers.RequireDiscriminatorOnAbstractTypes),
        };

        [Fact]
        public void Request_ShouldParseBodiesWhateverTheKeyOrder()
        {
            const string json = """
                {
                  "entries": [
                    { "kind": "RichText", "body": { "markdown": "**hej**", "type": "RichText" } },
                    { "kind": "ChecklistItem", "title": "Mąka", "id": 7, "body": { "quantity": 2.5, "type": "ChecklistItem", "unit": "kg" } },
                    { "kind": "CatalogItem", "title": "Pościel", "indent": 1,
                      "body": { "type": "CatalogItem", "fields": [ { "label": "Temperatura", "value": "30 °C" } ] } },
                    { "kind": "Section", "title": "Nagłówek" }
                  ]
                }
                """;

            var request = JsonSerializer.Deserialize<ReplaceNotebookEntriesRequest>(json, ApiOptions)!;

            request.Entries.Should().HaveCount(4);
            request.Entries[0].Body.Should().Be(new RichTextBody("**hej**"));
            request.Entries[1].Should().Be(new NotebookEntryInput(
                NotebookEntryKindEnum.ChecklistItem, "Mąka", new ChecklistItemBody(2.5m, "kg"), Id: 7));
            request.Entries[2].Body.Should().BeOfType<CatalogItemBody>().Which.Fields.Single().Label.Should().Be("Temperatura");
            request.Entries[2].Indent.Should().Be(1);
            request.Entries[3].Body.Should().BeNull();
        }

        [Fact]
        public void Response_ShouldWriteTheDiscriminatorOnTheBody()
        {
            var dto = new NotebookEntryDto { Id = 1, Kind = NotebookEntryKindEnum.ChecklistItem, Title = "Mąka", Body = new ChecklistItemBody(2m, "kg") };

            var json = JsonSerializer.Serialize(dto, ApiOptions);

            json.Should().Contain("\"kind\":\"ChecklistItem\"").And.Contain("\"body\":{\"type\":\"ChecklistItem\"");
        }

        // The body's Kind is derived from its type — on the wire (and in the stored column) "type" says it once.
        [Fact]
        public void Body_ShouldNotRepeatTheKindNextToTheDiscriminator()
        {
            NotebookEntryBody[] bodies = [new RichTextBody("x"), new ChecklistItemBody(1m), new CatalogItemBody([])];

            foreach (var body in bodies)
                JsonSerializer.Serialize(body, ApiOptions).Should().NotContain("\"kind\"");
        }

        // ASP.NET's input formatter turns a JsonException into a 400 naming the field; anything else is a 500.
        [Theory]
        [InlineData("""{ "markdown": "x" }""")]
        [InlineData("""{ "type": "Freeform", "markdown": "x" }""")]
        public void Request_ShouldRejectAMissingOrUnknownDiscriminatorAsAJsonError(string body)
        {
            var json = $$"""{ "entries": [ { "kind": "RichText", "body": {{body}} } ] }""";

            var act = () => JsonSerializer.Deserialize<ReplaceNotebookEntriesRequest>(json, ApiOptions);

            act.Should().Throw<JsonException>().Which.Path.Should().Be("$.entries[0].body");
        }
    }
}
