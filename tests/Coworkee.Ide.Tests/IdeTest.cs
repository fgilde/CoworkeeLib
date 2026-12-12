using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;

namespace Coworkee.Ide.Tests;

/// <summary>A page of the UI with fakes: the backend over a temp app, the launcher that records commands, the channel into <see cref="Protocol"/>.</summary>
public abstract class IdeTest : BunitContext
{
    static IdeTest()
    {
        DefaultWaitTimeout = TimeSpan.FromSeconds(10);
    }

    protected IdeTest()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Backend = new FakeBackend(App.Path);
        Channel = new IdeChannel(Protocol, new IdeTheme(true));
        Runner = new OperationRunner(Launcher.Launcher, Backend, Channel);
        Services.AddMudServices();
        Services.AddSingleton(new IdeOptions(App.Path, null, new IdeTheme(true), "en"));
        Services.AddSingleton<IIdeBackend>(Backend);
        Services.AddSingleton(Channel);
        Services.AddSingleton(new IdeLocalizer(new IdeOptions(App.Path, null, new IdeTheme(true), "en")));
        Services.AddSingleton(Launcher.Launcher);
        Services.AddSingleton(Runner);
        AppRunner = new AppRunner(Launcher.Launcher, Backend);
        Services.AddSingleton(AppRunner);
    }

    internal TempApp App { get; } = new();

    internal FakeBackend Backend { get; }

    internal FakeLauncher Launcher { get; } = new();

    internal StringWriter Protocol { get; } = new();

    internal IdeChannel Channel { get; }

    internal OperationRunner Runner { get; }

    internal AppRunner AppRunner { get; }

    protected static CancellationToken Ct => Xunit.TestContext.Current.CancellationToken;

    /// <summary>The protocol lines the host sent.</summary>
    protected IReadOnlyList<string> Sent => [.. Protocol.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r'))];

    /// <summary>Renders <typeparamref name="T"/> with the popover, dialog and snackbar providers next to it (selects, dialogs).</summary>
    protected IRenderedComponent<IComponent> RenderPage<T>(IReadOnlyDictionary<string, object?>? parameters = null)
        where T : IComponent => Render(builder =>
        {
            builder.OpenComponent<MudPopoverProvider>(0);
            builder.CloseComponent();
            builder.OpenComponent<MudDialogProvider>(1);
            builder.CloseComponent();
            builder.OpenComponent<MudSnackbarProvider>(2);
            builder.CloseComponent();
            builder.OpenComponent<T>(3);
            foreach (var (name, value) in parameters ?? new Dictionary<string, object?>())
            {
                builder.AddComponentParameter(4, name, value);
            }

            builder.CloseComponent();
        });

    /// <summary>Opens <paramref name="uri"/> first (query parameters of the page).</summary>
    protected void NavigateTo(string uri) => Services.GetRequiredService<NavigationManager>().NavigateTo(uri);

    protected override async ValueTask DisposeAsyncCore()
    {
        await base.DisposeAsyncCore();
        App.Dispose();
    }
}
