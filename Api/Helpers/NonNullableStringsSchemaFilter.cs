using Application.Notebooks.Commands.UpdateNotebook;
using Application.Notebooks.Dtos;
using Domain.ValueObjects;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Api.Helpers
{
    /// <summary>
    /// Swashbuckle documents every string as nullable, which misleads client type generators. This drops the
    /// nullability from the listed notebook strings: the server never returns them as null.
    /// <para>
    /// Listed per property on purpose — switching on <c>SupportNonNullableReferenceTypes</c> would rewrite every
    /// module's contract at once.
    /// </para>
    /// </summary>
    public class NonNullableStringsSchemaFilter : ISchemaFilter
    {
        private static readonly Dictionary<Type, string[]> NonNullable = new()
        {
            [typeof(NotebookDto)] = ["title"],
            [typeof(NotebookSummaryDto)] = ["title"],
            [typeof(UpdateNotebookRequest)] = ["title"],
            [typeof(RichTextBody)] = ["markdown"],
            [typeof(CatalogField)] = ["label", "value"],
        };

        public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
        {
            if (schema is not OpenApiSchema target || !NonNullable.TryGetValue(context.Type, out var names))
                return;

            // A polymorphic subtype keeps its own properties under allOf, next to the reference to its base.
            var parts = new[] { target }.Concat(target.AllOf?.OfType<OpenApiSchema>() ?? []);
            foreach (var part in parts)
            {
                foreach (var name in names)
                {
                    if (part.Properties?.TryGetValue(name, out var property) == true && property is OpenApiSchema value)
                        value.Type &= ~JsonSchemaType.Null;
                }
            }
        }
    }
}
