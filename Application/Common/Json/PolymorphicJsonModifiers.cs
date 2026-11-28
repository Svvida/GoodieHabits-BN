using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Application.Common.Json
{
    /// <summary>
    /// System.Text.Json contract tweaks for <c>[JsonPolymorphic]</c> request types (notebook entry bodies).
    /// </summary>
    public static class PolymorphicJsonModifiers
    {
        /// <summary>
        /// Makes a missing <c>type</c> discriminator on an abstract polymorphic type a <see cref="JsonException"/>.
        /// <para>
        /// Without it STJ falls back to constructing the abstract base and throws <see cref="NotSupportedException"/>,
        /// which ASP.NET's input formatter doesn't catch — a client omitting <c>"type"</c> got a 500 instead of a
        /// 400 naming the field.
        /// </para>
        /// </summary>
        public static void RequireDiscriminatorOnAbstractTypes(JsonTypeInfo typeInfo)
        {
            if (typeInfo.Kind != JsonTypeInfoKind.Object || !typeInfo.Type.IsAbstract || typeInfo.PolymorphismOptions is not { } polymorphism)
                return;

            var discriminator = polymorphism.TypeDiscriminatorPropertyName;
            var known = string.Join(", ", polymorphism.DerivedTypes.Select(d => d.TypeDiscriminator));
            typeInfo.CreateObject = () => throw new JsonException(
                $"The \"{discriminator}\" property is required here ({known}).");
        }
    }
}
