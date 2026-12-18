using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Coworkee.Application.Messaging;
using Coworkee.BackgroundJobs;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Schemas;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>The schema administration as a client calls it.</summary>
internal static class SchemaApi
{
    public const string Root = "/api/v1/dynamic-schemas";

    /// <summary>As a client reads the answers: names in camel case, enums by name.</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A host whose jobs wait in <see cref="TestJobs"/> and which lets a test take names and act while a request reads them.</summary>
    public static Task<DynamicHost> StartAsync(DynamicApp app, SetupResultDto setup) => DynamicHost.StartAsync(app, setup, configure: builder =>
    {
        builder.Services.AddSingleton<TestJobs>();
        builder.Services.AddSingleton<IBackgroundJobs>(provider => provider.GetRequiredService<TestJobs>());
        builder.Services.AddSingleton<Names>();
        builder.Services.AddSingleton<IEntitySetNameReservation>(provider => provider.GetRequiredService<Names>());
        builder.Services.AddSingleton<AfterHandler>();
        builder.Services.AddScoped<IRequestMiddleware>(provider => provider.GetRequiredService<AfterHandler>());
    });

    /// <summary>Looks for the jobs nobody runs, as the host does when it starts and every few minutes.</summary>
    public static Task<int> SweepJobsAsync(this DynamicHost host) =>
        host.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<DynamicSchemaJobSweep>().Single().SweepAsync(Ct);

    public static string Token(uint? token) => token is null ? string.Empty : $"?concurrencyToken={token}";

    public static SchemaRequest Request(string key, string entitySet) => new(key, entitySet, new Dictionary<string, string> { ["en"] = key });

    public static StringContent Body(DynamicSchemaDefinition definition) => Body(DynamicDefinitionJson.Serialize(definition));

    public static StringContent Body(string json) => new(json, Encoding.UTF8, "application/json");

    public static Task<HttpResponseMessage> CreateAsync(this DynamicHost host, string key, string entitySet, HttpClient? client = null) =>
        (client ?? host.Admin).PostAsJsonAsync(Root, Request(key, entitySet), Json, Ct);

    public static Task<HttpResponseMessage> DraftAsync(this DynamicHost host, string key, DynamicSchemaDefinition draft, uint? token = null) =>
        host.Admin.PutAsync($"{Root}/{key}/draft{Token(token)}", Body(draft), Ct);

    public static Task<HttpResponseMessage> PublishDraftAsync(this DynamicHost host, string key, uint? token = null, params Guid[] convert) =>
        host.Admin.PostAsJsonAsync($"{Root}/{key}/publish{Token(token)}", new PublishSchemaRequest("a note", convert), Json, Ct);

    /// <summary>The next version of a schema through the commands (the first one creates it).</summary>
    public static async Task<DynamicSchemaVersionDto> PublishedAsync(this DynamicHost host, string key, string entitySet, DynamicSchemaDefinition definition, params Guid[] convert)
    {
        if ((await host.Admin.GetAsync($"{Root}/{key}", Ct)).StatusCode == HttpStatusCode.NotFound)
        {
            await OkAsync<DynamicSchemaDto>(await host.CreateAsync(key, entitySet));
        }

        await OkAsync<DynamicSchemaDto>(await host.DraftAsync(key, definition));
        return await OkAsync<DynamicSchemaVersionDto>(await host.PublishDraftAsync(key, null, convert));
    }

    public static async Task<DynamicSchemaDetailDto> SchemaAsync(this DynamicHost host, string key, HttpClient? client = null) =>
        await OkAsync<DynamicSchemaDetailDto>(await (client ?? host.Admin).GetAsync($"{Root}/{key}", Ct));

    public static async Task<T> OkAsync<T>(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        response.IsSuccessStatusCode.ShouldBeTrue($"{response.RequestMessage?.RequestUri}: {(int)response.StatusCode} {body}");
        return JsonSerializer.Deserialize<T>(body, Json)!;
    }

    /// <summary>The answer is the error with this status and this code.</summary>
    public static async Task RefusedAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        response.StatusCode.ShouldBe(status, body);
        JsonDocument.Parse(body).RootElement.GetProperty("code").GetString().ShouldBe(code, body);
    }

    public static Task<T> StoredAsync<T>(this DynamicApp app, string key, Func<DynamicSchema, IReadOnlyList<DynamicSchemaVersion>, T> read) => app.WithDbAsync(async db =>
    {
        var schema = await db.Set<DynamicSchema>().AsNoTracking().SingleAsync(s => s.Key == key, Ct);
        return read(schema, await db.Set<DynamicSchemaVersion>().AsNoTracking().Where(v => v.SchemaId == schema.Id).OrderBy(v => v.Number).ToListAsync(Ct));
    });

    /// <summary>Changes the stored rows past every rule, as a newer library (or a fault) would have left them.</summary>
    public static Task<int> ForceAsync(this DynamicApp app, string key, string? draft = null, (int Number, string Definition)? version = null) => app.WithDbAsync(async db =>
    {
        var id = await db.Set<DynamicSchema>().Where(s => s.Key == key).Select(s => s.Id).SingleAsync(Ct);
        return version is { } v
            ? await db.Set<DynamicSchemaVersion>().Where(x => x.SchemaId == id && x.Number == v.Number).ExecuteUpdateAsync(s => s.SetProperty(x => x.Definition, v.Definition), Ct)
            : await db.Set<DynamicSchema>().Where(s => s.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Draft, draft), Ct);
    });

    /// <summary>A definition as a library with a higher format wrote it.</summary>
    public static string Newer(DynamicSchemaDefinition definition) => DynamicDefinitionJson.Serialize(definition).Replace("\"format\":1", "\"format\":2", StringComparison.Ordinal);

    public static Task<long> GenerationAsync(this DynamicHost host) => host.Services.GetRequiredService<Coworkee.DynamicEntities.Runtime.DynamicSchemaCatalog>().GenerationAsync(Ct);

    /// <summary>Runs the queued jobs as the job server would, as the administrator who queued them.</summary>
    public static async Task RunJobsAsync(this DynamicHost host)
    {
        var jobs = host.Services.GetRequiredService<TestJobs>();
        while (jobs.Queued.TryDequeue(out var id))
        {
            await host.InScopeAsync(host.TenantId, async services =>
            {
                await ActivatorUtilities.CreateInstance<DynamicSchemaJobRunner>(services).ExecuteAsync(id, Ct);
                return 0;
            });
        }
    }
}

/// <summary>The jobs a host queued; a test runs them.</summary>
internal sealed class TestJobs : IBackgroundJobs
{
    public ConcurrentQueue<Guid> Queued { get; } = new();

    /// <summary>The queue is not there: every job it is given is refused with this.</summary>
    public Exception? Down { get; set; }

    public string Enqueue<TJob, TArgs>(TArgs args, string queue = "default")
        where TJob : IBackgroundJob<TArgs>
    {
        typeof(TJob).ShouldBe(typeof(DynamicSchemaJobRunner));
        if (Down is not null)
        {
            throw Down;
        }

        Queued.Enqueue((Guid)(object)args!);
        return Guid.NewGuid().ToString();
    }

    public string Schedule<TJob, TArgs>(TArgs args, TimeSpan delay, string queue = "default")
        where TJob : IBackgroundJob<TArgs> => Enqueue<TJob, TArgs>(args, queue);
}

/// <summary>Names another feature of the app reads as its own, and a place a test acts from while a request collects what its rules check.</summary>
internal sealed class Names : IEntitySetNameReservation
{
    public HashSet<string> Taken { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Called whenever a name is asked for.</summary>
    public Action? Asked { get; set; }

    public bool IsTaken(string name)
    {
        Asked?.Invoke();
        return Taken.Contains(name);
    }
}

/// <summary>Lets a test act after the handler of a command and before the pipeline saves what it changed.</summary>
internal sealed class AfterHandler : IRequestMiddleware
{
    /// <summary>Runs once, after the next command's handler.</summary>
    public Func<Task>? Then { get; set; }

    // inside the save of the pipeline
    public int Order => MiddlewareOrder.UnitOfWork + 1;

    public async Task<TResult> InvokeAsync<TRequest, TResult>(TRequest request, RequestHandlerDelegate<TResult> next, CancellationToken cancellationToken)
        where TRequest : IRequest<TResult>
    {
        var result = await next();
        if (request is ICommand<TResult> && Then is { } then)
        {
            Then = null;
            await then();
        }

        return result;
    }
}
