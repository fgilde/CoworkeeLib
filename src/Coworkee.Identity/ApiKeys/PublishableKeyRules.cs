using Coworkee.Application.Authorization;

namespace Coworkee.Identity.ApiKeys;

/// <summary>What a publishable key may carry: it sits in public pages, so it reads and never administers.</summary>
internal static class PublishableKeyRules
{
    public static bool Allows(PermissionDefinition definition, ApiKeyOptions options) =>
        options.PublishableScopes.Contains(definition.Name, StringComparer.Ordinal)
        || (definition.Name.EndsWith(".View", StringComparison.Ordinal) && !options.PublishableDeniedGroups.Contains(definition.Group, StringComparer.Ordinal));
}
