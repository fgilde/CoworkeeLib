namespace Coworkee.Cli.Spec;

public sealed record AppEndpoint(string Name, string Url)
{
    /// <summary>The addresses of a deployment record, the Aspire dashboard first under <paramref name="dashboard"/>.</summary>
    public static IReadOnlyList<AppEndpoint> Of(IReadOnlyDictionary<string, string> urls, string dashboard) =>
    [
        .. urls.OrderBy(u => u.Key != Deployments.DashboardKey)
            .Select(u => new AppEndpoint(u.Key == Deployments.DashboardKey ? dashboard : u.Key, u.Value)),
    ];
}
