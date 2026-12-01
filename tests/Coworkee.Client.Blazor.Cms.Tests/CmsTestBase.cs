using System.Text.Json;
using Bunit;
using Coworkee.Client.Blazor.Cms.Api;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Realtime;
using Coworkee.Contracts.Cms;
using Coworkee.Contracts.Realtime;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Extensions;
using NSubstitute;

namespace Coworkee.Client.Blazor.Cms.Tests;

public abstract class CmsTestBase : BunitContext
{
    static CmsTestBase() => DefaultWaitTimeout = TimeSpan.FromSeconds(10);

    protected CmsTestBase()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddMudServicesWithExtensions();
        Auth = AddAuthorization();
        Auth.SetAuthorized("ada@acme.test");
        Services.AddSingleton(Api);
        Services.AddSingleton(Connection);
        Services.AddScoped<RealtimeClient>();
        Services.AddScoped<Components.LayoutState>();
        Services.AddSingleton(new CmsOptions());
        Services.AddSingleton(new CoworkeeClientOptions());
        var texts = Substitute.For<Localization.ILocalizationApi>();
        texts.GetTextsAsync(default!, default).ReturnsForAnyArgs(call => new Contracts.Localization.TextsDto(call.Arg<string>(), new Dictionary<string, string>()));
        Services.AddSingleton(texts);
        Services.AddSingleton<Localization.CoworkeeLocalizer>();
        Services.AddScoped<CmsNavigationTargets>();
        Services.AddScoped<INavigationTargetProvider>(sp => sp.GetRequiredService<CmsNavigationTargets>());
        Services.AddScoped<IFooterContributor, CmsFooterContributor>();
        Connection.When(c => c.OnEvent(Arg.Any<Action<RealtimeEnvelope>>())).Do(call => _push = call.Arg<Action<RealtimeEnvelope>>());
        Api.GetVisiblePagesAsync(Arg.Any<CancellationToken>()).Returns([]);
    }

    private Action<RealtimeEnvelope>? _push;

    protected Bunit.TestDoubles.BunitAuthorizationContext Auth { get; }

    protected ICmsApi Api { get; } = Substitute.For<ICmsApi>();

    protected IRealtimeConnection Connection { get; } = Substitute.For<IRealtimeConnection>();

    protected static CmsVisiblePageDto Visible(string title, string slug, CmsAccess access = CmsAccess.SignedIn, bool inFooter = false, int footerOrder = 0) =>
        new(Guid.CreateVersion7(), slug, title, null, inFooter, footerOrder, access);

    /// <summary>Waits until the hub was asked to follow <paramref name="topic"/>.</summary>
    protected async Task SubscribedAsync(string topic)
    {
        for (var waited = 0; !Connection.ReceivedCalls().Any(c => c.GetArguments().Contains(topic)); waited += 50)
        {
            waited.ShouldBeLessThan(5000, $"{topic} is never subscribed");
            await Task.Delay(50, Xunit.TestContext.Current.CancellationToken);
        }
    }

    protected void Signal(string topic) =>
        _push!(new RealtimeEnvelope(topic, RealtimeEventTypes.EntityChanged, JsonSerializer.SerializeToElement(new { })));
}
