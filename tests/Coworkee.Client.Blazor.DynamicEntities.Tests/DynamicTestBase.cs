using System.Text.Json;
using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.DynamicEntities.Api;
using Coworkee.Client.Blazor.DynamicEntities.Runtime;
using Coworkee.Client.Blazor.Realtime;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Realtime;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Extensions;
using NSubstitute;

namespace Coworkee.Client.Blazor.DynamicEntities.Tests;

public abstract class DynamicTestBase : BunitContext
{
    static DynamicTestBase() => DefaultWaitTimeout = TimeSpan.FromSeconds(30);

    protected DynamicTestBase()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServicesWithExtensions();
        Auth = AddAuthorization();
        Auth.SetAuthorized("ada@acme.test");
        Services.AddSingleton(Api);
        Services.AddSingleton(Core);
        Services.AddSingleton<IRealtimeConnection>(Realtime);
        Services.AddScoped<RealtimeClient>();
        Services.AddScoped<Security.PermissionStore>();
        Services.AddSingleton(new CoworkeeClientOptions());
        Services.AddSingleton<Coworkee.Client.Blazor.Navigation.CoworkeePages>();
        Texts.GetTextsAsync(default!, default).ReturnsForAnyArgs(call => new Contracts.Localization.TextsDto(call.Arg<string>(), new Dictionary<string, string>()));
        Services.AddSingleton(Texts);
        Services.AddSingleton<Localization.CoworkeeLocalizer>();
        Services.AddSingleton<DynamicRowTypes>();
        Services.AddScoped<DynamicSchemaStore>();
        Services.AddScoped<DynamicEntitiesClient>();
        Services.AddScoped<DynamicEntities.Components.DynamicEditDialog>();
        Services.AddScoped<DynamicEntities.Components.ReferenceTitles>();
        Services.AddScoped<DynamicEntities.Components.DynamicRaise>();
        Services.AddScoped<INavigationContributor, Navigation.DynamicNavigation>();
        Services.AddScoped<Navigation.DynamicNavigationTargets>();
        Services.AddSingleton<Data.IODataClient>(OData);
        Services.AddSingleton(Transfer);
        // an AI answers unless a test says otherwise
        Assistant.GetStatusAsync(Arg.Any<CancellationToken>()).Returns(new Contracts.Ai.AiStatusDto(true));
        Services.AddSingleton(Assistant);
        // what the library's data table and its side sheets ask for
        var values = Substitute.For<Data.IClientValues>();
        values.GetAllAsync(Arg.Any<CancellationToken>()).Returns([]);
        Services.AddSingleton(values);
        Services.AddScoped<Data.ITableViewStore, Data.TableViews>();
        Services.AddScoped<Data.FileDownloader>();
        Services.AddSingleton<Dialogs.DialogOptionsContributor>();
        Services.AddScoped<Dialogs.CoworkeeDialogOptions>();
        Services.AddScoped<Layout.LayoutPreferences>();
        Services.AddScoped<Coworkee.Client.Blazor.Components.LayoutState>();
        Api.GetDescriptionsAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<DynamicSchemaDescriptionDto>>([.. Described]));
        Core.GetMyPermissionsAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyCollection<string>>([.. Granted]));
        Grant();
    }

    /// <summary>Makes <see cref="Granted"/> the policies of the signed-in user; call it again after changing them.</summary>
    protected void Grant() => Auth.SetPolicies([.. Granted.Select(Security.PermissionPolicy.For)]);

    protected Bunit.TestDoubles.BunitAuthorizationContext Auth { get; }

    protected IDynamicEntitiesApi Api { get; } = Substitute.For<IDynamicEntitiesApi>();

    protected ICoworkeeApi Core { get; } = Substitute.For<ICoworkeeApi>();

    protected Localization.ILocalizationApi Texts { get; } = Substitute.For<Localization.ILocalizationApi>();

    protected FakeRealtime Realtime { get; } = new();

    protected FakeOData OData { get; } = new();

    protected Data.IDataTransferApi Transfer { get; } = Substitute.For<Data.IDataTransferApi>();

    protected Ai.IAssistantApi Assistant { get; } = Substitute.For<Ai.IAssistantApi>();

    /// <summary>What the server describes; change it and signal <see cref="DynamicEntitiesTopics.Schemas"/>.</summary>
    protected List<DynamicSchemaDescriptionDto> Described { get; } = [Schemas.Move(), Schemas.CustomerSchema()];

    /// <summary>The permissions of the signed-in user.</summary>
    protected HashSet<string> Granted { get; } =
    [
        .. new[] { "Move", "Customer" }.SelectMany(key => new[]
        {
            DynamicEntitiesPermissions.View(key), DynamicEntitiesPermissions.Create(key), DynamicEntitiesPermissions.Edit(key), DynamicEntitiesPermissions.Delete(key),
        }),
    ];

    protected DynamicSchemaStore Store => Services.GetRequiredService<DynamicSchemaStore>();

    protected DynamicEntitiesClient Client => Services.GetRequiredService<DynamicEntitiesClient>();

    protected int DescriptionCalls => Api.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IDynamicEntitiesApi.GetDescriptionsAsync));

    /// <summary>Waits until <paramref name="done"/> holds: what a signal starts runs on its own.</summary>
    protected static async Task EventuallyAsync(Func<bool> done, string what)
    {
        for (var waited = 0; !done(); waited += 20)
        {
            waited.ShouldBeLessThan(5000, what);
            await Task.Delay(20, Xunit.TestContext.Current.CancellationToken);
        }
    }
}

public sealed class FakeRealtime : IRealtimeConnection
{
    private Action<RealtimeEnvelope>? _handler;

    public List<(string Method, string Topic)> Invocations { get; } = [];

    public event Func<Task>? Reconnected;

    public Task StartAsync() => Task.CompletedTask;

    public Task InvokeAsync(string method, string topic)
    {
        Invocations.Add((method, topic));
        return Task.CompletedTask;
    }

    public void OnEvent(Action<RealtimeEnvelope> handler) => _handler = handler;

    public Task ReconnectAsync() => Reconnected?.Invoke() ?? Task.CompletedTask;

    public void Push(string topic, object? payload = null) =>
        _handler?.Invoke(new RealtimeEnvelope(topic, RealtimeEventTypes.EntityChanged, JsonSerializer.SerializeToElement(payload ?? new { }, JsonSerializerOptions.Web)));

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>Answers the rows of a set from their JSON, as the server writes them, and keeps what was asked.</summary>
public sealed class FakeOData : Data.IODataClient
{
    public Dictionary<string, List<string>> Rows { get; } = new(StringComparer.Ordinal);

    public List<(string Set, Data.ODataQuery Query)> Queries { get; } = [];

    public Task<Contracts.Data.ODataPage<T>> QueryAsync<T>(string entitySet, Data.ODataQuery query, CancellationToken cancellationToken = default)
    {
        Queries.Add((entitySet, query));
        T[] rows = [.. Rows.GetValueOrDefault(entitySet, []).Select(json => JsonSerializer.Deserialize<T>(json, Contracts.CoworkeeJson.Web)!)];
        return Task.FromResult(new Contracts.Data.ODataPage<T>(rows, rows.Length, []));
    }
}
