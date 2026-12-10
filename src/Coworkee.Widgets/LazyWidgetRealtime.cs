using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Components.WebAssembly.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Widgets;

/// <summary>
/// The loader's realtime as the widgets app registers it. The SignalR assemblies are lazy (<c>BlazorWebAssemblyLazyLoad</c> in
/// <c>build/Coworkee.Widgets.targets</c>), so a page whose visitor never signs in does not download them (about 145 KB brotli). The first
/// subscription of a signed-in user loads them and hands over to <see cref="LoaderWidgetRealtime"/>, which only this class creates: no code
/// touches a SignalR type before the load.
/// </summary>
internal sealed class LazyWidgetRealtime(IWidgetSession session, Func<Task> load, Func<IWidgetRealtime> create) : IWidgetRealtime, IAsyncDisposable
{
    /// <summary>
    /// The assemblies SignalR needs and the widgets library does not use before it; the targets file marks the same ones lazy (a test compares
    /// them) unless the app sets <c>CoworkeeWidgetsLazySignalR=false</c>.
    /// </summary>
    internal static readonly string[] Assemblies =
    [
        "Microsoft.AspNetCore.SignalR.Client.wasm", "Microsoft.AspNetCore.SignalR.Client.Core.wasm", "Microsoft.AspNetCore.SignalR.Common.wasm",
        "Microsoft.AspNetCore.SignalR.Protocols.Json.wasm", "Microsoft.AspNetCore.Http.Connections.Client.wasm", "Microsoft.AspNetCore.Http.Connections.Common.wasm",
        "Microsoft.AspNetCore.Connections.Abstractions.wasm", "Microsoft.Extensions.Features.wasm", "System.Threading.Channels.wasm",
        "System.Net.WebSockets.Client.wasm", "System.Net.WebSockets.wasm", "System.Net.ServerSentEvents.wasm",
    ];

    private readonly SemaphoreSlim _gate = new(1, 1);
    private IWidgetRealtime? _realtime;

    public static LazyWidgetRealtime Create(IServiceProvider services)
    {
        var session = services.GetRequiredService<IWidgetSession>();
        return new LazyWidgetRealtime(session, () => LoadAsync(services), () => CreateLoaderRealtime(session, services.GetRequiredService<WidgetConfig>()));
    }

    public async Task<IAsyncDisposable?> SubscribeAsync(string topic, Func<Task> changed)
    {
        if (!session.IsSignedIn) return null;
        var realtime = await RealtimeAsync();
        return realtime is null ? null : await realtime.SubscribeAsync(topic, changed);
    }

    private async Task<IWidgetRealtime?> RealtimeAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (_realtime is null)
            {
                try
                {
                    await load();
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // not marked lazy (CoworkeeWidgetsLazySignalR=false, or no build/ targets): loaded at start; when they are missing instead,
                    // creating the realtime fails below
                }

                _realtime = create();
            }

            return _realtime;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null; // not there (offline): the widget works without realtime, the next subscription tries again
        }
        finally
        {
            _gate.Release();
        }
    }

    private static async Task LoadAsync(IServiceProvider services)
    {
        if (services.GetService<LazyAssemblyLoader>() is { } loader) await loader.LoadAssembliesAsync(Assemblies);
    }

    // compiled only when called, after the load: it names LoaderWidgetRealtime and with it HubConnection
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static IWidgetRealtime CreateLoaderRealtime(IWidgetSession session, WidgetConfig config) => new LoaderWidgetRealtime(session, config);

    public async ValueTask DisposeAsync()
    {
        if (_realtime is IAsyncDisposable realtime) await realtime.DisposeAsync();
        _gate.Dispose();
    }
}
