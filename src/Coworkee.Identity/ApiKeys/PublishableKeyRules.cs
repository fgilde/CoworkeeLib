using Coworkee.Application.Authorization;

namespace Coworkee.Identity.ApiKeys;

/// <summary>What a publishable key may carry: it sits in public pages, so it reads and never administers.</summary>
internal static class PublishableKeyRules
{
    public static bool Allows(PermissionDefinition definition, ApiKeyOptions options) =>
        options.PublishableScopes.Contains(definition.Name, StringComparer.Ordinal)
        || (definition.Name.EndsWith(".View", StringComparison.Ordinal) && !options.PublishableDeniedGroups.Contains(definition.Group, StringComparer.Ordinal));

    /// <summary>
    /// The names among <paramref name="scopes"/> and everything they imply that a publishable key may not carry: the permission checker grants the
    /// expansion, so a view permission implying an administrative one is refused with it. Unknown names are refused too.
    /// </summary>
    public static IReadOnlyList<string> Refused(IEnumerable<string> scopes, IPermissionDefinitionManager definitions, ApiKeyOptions options)
    {
        var names = scopes.ToList();
        return [.. names.Concat(definitions.Expand(names)).Distinct(StringComparer.Ordinal)
            .Where(n => !definitions.All.Any(d => d.Name == n && Allows(d, options)))
            .Order(StringComparer.Ordinal)];
    }
}
