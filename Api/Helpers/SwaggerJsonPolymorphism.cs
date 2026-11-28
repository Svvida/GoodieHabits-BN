using System.Reflection;
using System.Text.Json.Serialization;

namespace Api.Helpers
{
    /// <summary>
    /// Swagger polymorphism that follows System.Text.Json's, not C# inheritance: a type is polymorphic in the
    /// docs exactly when it is on the wire — when it carries <c>[JsonDerivedType]</c>. Plain inheritance such as
    /// <c>WorkoutSessionDto : WorkoutSessionSummaryDto</c> stays a plain schema.
    /// </summary>
    internal static class SwaggerJsonPolymorphism
    {
        public static IEnumerable<Type> SubTypes(Type type)
            => DerivedTypeAttributes(type).Select(a => a.DerivedType).Distinct();

        /// <summary>
        /// The discriminator property, but only when every subtype has exactly one value. <c>BaseUserProfileDto</c>
        /// maps one subtype under three values; a mapping naming just one of them would mislead.
        /// </summary>
        public static string? DiscriminatorName(Type type)
        {
            var polymorphic = type.GetCustomAttribute<JsonPolymorphicAttribute>(inherit: false);
            var attributes = DerivedTypeAttributes(type).ToList();
            if (polymorphic is null || attributes.Count == 0)
                return null;

            return attributes.GroupBy(a => a.DerivedType).All(g => g.Count() == 1)
                ? polymorphic.TypeDiscriminatorPropertyName ?? "$type"
                : null;
        }

        public static string? DiscriminatorValue(Type subType)
        {
            if (subType.BaseType is not { } baseType || DiscriminatorName(baseType) is null)
                return null;

            return DerivedTypeAttributes(baseType)
                .SingleOrDefault(a => a.DerivedType == subType)?.TypeDiscriminator?.ToString();
        }

        private static IEnumerable<JsonDerivedTypeAttribute> DerivedTypeAttributes(Type type)
            => type.GetCustomAttributes<JsonDerivedTypeAttribute>(inherit: false);
    }
}
