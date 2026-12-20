using System.Reflection;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Core.Results;
using Coworkee.Identity.ApiKeys;
using Coworkee.Widgets.Server;

namespace Coworkee.ArchitectureTests;

/// <summary>Every request in a guarded assembly checks a permission or says why it does not.</summary>
public sealed class RequestPermissionTests
{
    /// <summary>The assemblies (optionally one namespace) the rule covers; new modules add themselves here.</summary>
    public static readonly IReadOnlyList<(Assembly Assembly, string? NamespacePrefix)> Guarded =
    [
        (typeof(CreateApiKey).Assembly, "Coworkee.Identity.ApiKeys"),
        (typeof(Coworkee.Identity.Users.Fields.UserField).Assembly, "Coworkee.Identity.Users.Fields"),
        (typeof(CoworkeeWidgetsServerModule).Assembly, null),
        (typeof(Coworkee.Features.Monitoring.GetEnvironment).Assembly, "Coworkee.Features.Monitoring"),
        (typeof(Coworkee.DynamicEntities.CoworkeeDynamicEntitiesModule).Assembly, null),
        (typeof(Coworkee.ExternalApis.CoworkeeExternalApisModule).Assembly, null),
    ];

    /// <summary>A permission, or the marker with a reason (an empty one says nothing).</summary>
    internal static bool IsGuarded(Type request) =>
        request.IsDefined(typeof(RequiresPermissionAttribute), false)
        || (request.GetCustomAttribute<NoPermissionRequiredAttribute>(false) is { } marker && !string.IsNullOrWhiteSpace(marker.Reason));

    private static IEnumerable<Type> Requests((Assembly Assembly, string? NamespacePrefix) guarded) =>
        guarded.Assembly.GetTypes()
            .Where(t => guarded.NamespacePrefix is null || t.Namespace?.StartsWith(guarded.NamespacePrefix, StringComparison.Ordinal) == true)
            .Where(IsRequest);

    private static bool IsRequest(Type t) =>
        !t.IsAbstract && !t.IsInterface && t.GetInterfaces().Any(i =>
            i.IsGenericType && (i.GetGenericTypeDefinition() == typeof(ICommand<>) || i.GetGenericTypeDefinition() == typeof(IQuery<>)));

    [Fact]
    public void Requests_have_a_permission_or_say_why_not()
    {
        var unguarded = Guarded
            .SelectMany(Requests)
            .Where(t => !IsGuarded(t))
            .Select(t => t.FullName)
            .ToList();

        unguarded.ShouldBeEmpty();
    }

    // a typo in an assembly or namespace would otherwise pass with nothing to check
    [Fact]
    public void Every_guarded_entry_has_requests()
    {
        Guarded.Where(g => !Requests(g).Any()).Select(g => $"{g.Assembly.GetName().Name} {g.NamespacePrefix}").ShouldBeEmpty();
    }

    [Fact]
    public void The_marker_counts_and_unmarked_requests_are_reported()
    {
        IsGuarded(typeof(MarkedQuery)).ShouldBeTrue();
        IsGuarded(typeof(UnmarkedQuery)).ShouldBeFalse();
        IsGuarded(typeof(EmptyReasonQuery)).ShouldBeFalse();
        IsGuarded(typeof(BlankReasonQuery)).ShouldBeFalse();
    }

    [NoPermissionRequired("x")]
    private sealed record MarkedQuery : IQuery<Result<int>>;

    [NoPermissionRequired("")]
    private sealed record EmptyReasonQuery : IQuery<Result<int>>;

    [NoPermissionRequired("  ")]
    private sealed record BlankReasonQuery : IQuery<Result<int>>;

    private sealed record UnmarkedQuery : IQuery<Result<int>>;
}
