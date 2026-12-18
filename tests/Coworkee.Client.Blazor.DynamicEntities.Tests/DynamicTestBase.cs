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
    static DynamicTestBase() => DefaultWaitTimeout = TimeSpan.FromSeconds(10);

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
        Texts.GetTextsAsync(default!, default).ReturnsForAnyArgs(call => new Contracts.Localization.TextsDto(call.Arg<string>(), new Dictionary<string, string>()));
        Services.AddSingleton(Texts);
        Services.AddSingleton<Localization.CoworkeeLocalizer>();
        Services.AddSingleton<DynamicRowTypes>();
        Services.AddScoped<DynamicSchemaStore>();
        Services.AddScoped<DynamicEntitiesClient>();
        Api.GetDescriptionsAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<DynamicSchemaDescriptionDto>>([.. Described]));
        Core.GetMyPermissionsAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyCollection<string>>([.. Granted]));
    }

    protected Bunit.TestDoubles.BunitAuthorizationContext Auth { get; }

    protected IDynamicEntitiesApi Api { get; } = Substitute.For<IDynamicEntitiesApi>();

    protected ICoworkeeApi Core { get; } = Substitute.For<ICoworkeeApi>();

    protected Localization.ILocalizationApi Texts { get; } = Substitute.For<Localization.ILocalizationApi>();

    protected FakeRealtime Realtime { get; } = new();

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

    public void Push(string topic) => _handler?.Invoke(new RealtimeEnvelope(topic, RealtimeEventTypes.EntityChanged, JsonSerializer.SerializeToElement(new { })));

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
