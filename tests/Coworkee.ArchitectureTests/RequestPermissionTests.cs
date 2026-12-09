using System.Reflection;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Core.Results;
using Coworkee.Identity.ApiKeys;

namespace Coworkee.ArchitectureTests;

/// <summary>Every request in a guarded assembly checks a permission or says why it does not.</summary>
public sealed class RequestPermissionTests
{
    /// <summary>The assemblies (optionally one namespace) the rule covers; new modules add themselves here.</summary>
    public static readonly IReadOnlyList<(Assembly Assembly, string? NamespacePrefix)> Guarded =
    [
        (typeof(CreateApiKey).Assembly, "Coworkee.Identity.ApiKeys"),
    ];

    internal static bool IsGuarded(Type request) =>
        request.IsDefined(typeof(RequiresPermissionAttribute), false) || request.IsDefined(typeof(NoPermissionRequiredAttribute), false);

    private static bool IsRequest(Type t) =>
        !t.IsAbstract && !t.IsInterface && t.GetInterfaces().Any(i =>
            i.IsGenericType && (i.GetGenericTypeDefinition() == typeof(ICommand<>) || i.GetGenericTypeDefinition() == typeof(IQuery<>)));

    [Fact]
    public void Requests_have_a_permission_or_say_why_not()
    {
        var unguarded = Guarded
            .SelectMany(g => g.Assembly.GetTypes().Where(t => g.NamespacePrefix is null || t.Namespace?.StartsWith(g.NamespacePrefix, StringComparison.Ordinal) == true))
            .Where(IsRequest)
            .Where(t => !IsGuarded(t))
            .Select(t => t.FullName)
            .ToList();

        unguarded.ShouldBeEmpty();
    }

    [Fact]
    public void The_marker_counts_and_unmarked_requests_are_reported()
    {
        IsGuarded(typeof(MarkedQuery)).ShouldBeTrue();
        IsGuarded(typeof(UnmarkedQuery)).ShouldBeFalse();
    }

    [NoPermissionRequired("x")]
    private sealed record MarkedQuery : IQuery<Result<int>>;

    private sealed record UnmarkedQuery : IQuery<Result<int>>;
}
