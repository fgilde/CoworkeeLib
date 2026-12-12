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

    /// <summary>A job of the same name next to the app, with a secret of its own and one that is gone from the app (listSecrets has no value).</summary>
    public bool WithJob { get; set; }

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
            .. WithJob
                ? new[]
                {
                    new EnvironmentResource(ResourceName, EnvironmentResourceKind.Job, null,
                    [
                        new EnvironmentVariable("ConnectionStrings__db", null, "job-db"),
                        new EnvironmentVariable("GONE_SECRET", null, "gone"),
                    ]),
                }
                : [],
        ]);

    Task<string?> IEnvironmentSource.ValueAsync(EnvironmentResource resource, EnvironmentVariable variable, CancellationToken ct) =>
        Task.FromResult(variable.SecretRef switch
        {
            "connectionstrings--db" => $"Server=fake;Password={DbPassword}",
            "job-db" => "Server=fake-job",
            "gone" => null,
            _ => variable.Value,
        });
}
