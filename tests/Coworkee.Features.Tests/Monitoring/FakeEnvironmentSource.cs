using Coworkee.Contracts.Monitoring;
using Coworkee.Features.Monitoring;

namespace Coworkee.Features.Tests;

/// <summary>A source with one resource <c>demo-api</c> (fake values only); <see cref="Fail"/> makes it throw like Azure without the role.</summary>
public sealed class FakeEnvironmentSource(EnvironmentSourceState state) : IEnvironmentSource
{
    public const string DbPassword = "fake-db-password";
    public const string MailPassword = "fake-mail-password";

    public bool Available { get; set; } = true;

    public bool Fail { get; set; }

    public string ResourceName { get; set; } = "demo-api";

    bool IEnvironmentSource.IsAvailable => Available;

    EnvironmentSourceState IEnvironmentSource.State => state;

    Task<IReadOnlyList<EnvironmentResource>> IEnvironmentSource.ListAsync(CancellationToken ct) => Fail
        ? throw new HttpRequestException("Forbidden", null, System.Net.HttpStatusCode.Forbidden)
        : Task.FromResult<IReadOnlyList<EnvironmentResource>>(
        [
            new EnvironmentResource(ResourceName, EnvironmentResourceKind.Project, "fakeacr.azurecr.io/demo-api:1",
            [
                new EnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Production"),
                new EnvironmentVariable("Mail__Smtp__Password", MailPassword),
                new EnvironmentVariable("ConnectionStrings__db", null, "connectionstrings--db"),
                new EnvironmentVariable("KV_SECRET", null, "kv", "https://fake.vault.azure.net/secrets/x"),
            ]),
        ]);

    Task<string?> IEnvironmentSource.ValueAsync(EnvironmentResource resource, EnvironmentVariable variable, CancellationToken ct) =>
        Task.FromResult(variable.SecretRef == "connectionstrings--db" ? $"Server=fake;Password={DbPassword}" : variable.Value);
}
