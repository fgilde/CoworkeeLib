using System.Diagnostics;
using Coworkee.Contracts.Configuration;
using Hangfire;
using Hangfire.PostgreSql;
using Hangfire.PostgreSql.Factories;
using Hangfire.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Coworkee.BackgroundJobs.Tests;

/// <summary>A process without the job server (<c>RunServer</c> false) on a database whose job schema the server's process has not created yet.</summary>
public sealed class RecurringJobSchedulerTests(JobsApp app)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_the_schema_the_start_does_not_wait_and_the_jobs_follow_once_it_exists()
    {
        if (app.Provider != DatabaseProviders.Postgres) Assert.Skip("Hangfire.PostgreSql's lock retries are what made the start wait.");
        var database = $"jobs_{Guid.NewGuid():N}";
        await using (var admin = new NpgsqlConnection(app.ConnectionString))
        {
            await admin.OpenAsync(Ct);
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin);
            await create.ExecuteNonQueryAsync(Ct);
        }

        var connectionString = new NpgsqlConnectionStringBuilder(app.ConnectionString) { Database = database }.ConnectionString;
        // as CoworkeeBackgroundJobsModule configures a process without the server, without Hangfire's global configuration (the fixture's app uses it)
        var options = new PostgreSqlStorageOptions { SchemaName = "hangfire", PrepareSchemaIfNecessary = false };
        var storage = new PostgreSqlStorage(new NpgsqlConnectionFactory(connectionString, options), options);
        var services = new ServiceCollection().AddLogging().AddSingleton<JobStorage>(storage).AddSingleton<IRecurringJobManager>(new RecurringJobManager(storage));
        services.AddRecurringJob<TickJob>("tests-late", "0 0 1 1 *");
        await using var provider = services.BuildServiceProvider();
        var scheduler = new RecurringJobScheduler(provider, provider.GetRequiredService<ILogger<RecurringJobScheduler>>());

        var start = Stopwatch.StartNew();
        await scheduler.StartAsync(Ct);
        // AddOrUpdate waited 15 s per attempt for a lock in the missing table, then threw a lock timeout
        start.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));

        try
        {
            // the server's process starts and creates the schema: the next retry schedules
            await using (var connection = new NpgsqlConnection(connectionString))
            {
                await connection.OpenAsync(Ct);
                PostgreSqlObjectsInstaller.Install(connection);
            }

            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (!Scheduled(storage))
            {
                DateTime.UtcNow.ShouldBeLessThan(deadline, "the retry did not schedule the job");
                await Task.Delay(200, Ct);
            }
        }
        finally
        {
            await scheduler.StopAsync(Ct);
        }
    }

    private static bool Scheduled(JobStorage storage)
    {
        try
        {
            using var connection = storage.GetConnection();
            return connection.GetRecurringJobs().Any(j => j.Id == "tests-late" && j.Cron == "0 0 1 1 *");
        }
        catch (PostgresException)
        {
            return false;
        }
    }
}
