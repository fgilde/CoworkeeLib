using System.Diagnostics;
using System.Security.Cryptography;
using Coworkee.Ide.Components;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MudBlazor.Services;

namespace Coworkee.Ide;

/// <summary>The web host of <c>coworkee ide</c>: Blazor Server on 127.0.0.1 behind the token, for one solution and one IDE.</summary>
public static class IdeHost
{
    public static WebApplication Build(IdeOptions options, IIdeBackend backend, IdeChannel channel, string token, ProcessLauncher? launcher = null)
    {
        // content root = the tool's folder, never the solution: the static files come with the tool
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory, EnvironmentName = Environments.Production });

        // a build output (not a packed tool) finds the static files through the runtime manifest next to the entry assembly
        if (File.Exists(Manifest(builder.Environment.ApplicationName, "runtime")))
        {
            builder.WebHost.UseStaticWebAssets();
        }

        builder.WebHost.UseUrls("http://127.0.0.1:0");

        // stdout carries only protocol lines
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(console => console.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);

        builder.Services.AddSingleton(options);
        builder.Services.AddSingleton(backend);
        builder.Services.AddSingleton(channel);
        builder.Services.AddSingleton(new IdeLocalizer(options));
        builder.Services.AddSingleton(launcher ?? ProcessLaunchers.Default);
        builder.Services.AddSingleton<OperationRunner>();
        builder.Services.AddSingleton<AppRunner>();
        builder.Services.AddSingleton<AssistantSession>();
        builder.Services.AddRazorComponents().AddInteractiveServerComponents();
        builder.Services.AddMudServices();

        var app = builder.Build();
        // the app and an operation end when stopping starts, not when the container is disposed: a shell that kills a slow host leaves no coworkee run behind
        var (runner, operations, assistant) = (app.Services.GetRequiredService<AppRunner>(), app.Services.GetRequiredService<OperationRunner>(), app.Services.GetRequiredService<AssistantSession>());
        app.Lifetime.ApplicationStopping.Register(() =>
        {
            runner.Stop();
            operations.Cancel();
            assistant.Cancel();
        });
        app.UseMiddleware<IdeTokenMiddleware>(token);
        app.UseAntiforgery();
        if (File.Exists(Manifest(builder.Environment.ApplicationName, "endpoints")))
        {
            // blazor.web.js and MudBlazor's css/js; absent only in hosts without static files (tests)
            app.MapStaticAssets();
        }

        app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
        return app;
    }

    private static string Manifest(string application, string kind) => Path.Combine(AppContext.BaseDirectory, $"{application}.staticwebassets.{kind}.json");

    /// <summary>
    /// Starts the host, writes the url line and runs until stdin ends, the IDE process exits or <paramref name="cancellationToken"/> fires.
    /// </summary>
    public static async Task<int> RunAsync(IdeOptions options, IIdeBackend backend, TextReader input, TextWriter protocol, CancellationToken cancellationToken)
    {
        using var held = IdeLock.Acquire(options.Solution, options.Parent);
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var channel = new IdeChannel(protocol, options.Theme);
        await using var app = Build(options, backend, channel, token);
        await app.StartAsync(cancellationToken);
        channel.Send(IdeMessages.Url($"{app.Urls.First()}/?token={token}"));

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _ = SendVersionAsync(backend, channel, stop.Token);
        var reading = Task.Run(() => channel.ReadAsync(input, stop.Token), CancellationToken.None);
        await Task.WhenAny(reading, ParentExitAsync(options.Parent, stop.Token), Task.Delay(Timeout.Infinite, stop.Token));
        await stop.CancelAsync();
        await app.StopAsync(CancellationToken.None);
        return 0;
    }

    /// <summary>The status bar's "Coworkee 0.1.56 (0.1.57 available)", once after the start; the newest version comes from nuget.org.</summary>
    private static async Task SendVersionAsync(IIdeBackend backend, IdeChannel channel, CancellationToken cancellationToken)
    {
        try
        {
            channel.Send(IdeMessages.Version(backend.CoworkeeVersion(), await backend.LatestCoworkeeVersionAsync(cancellationToken)));
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static async Task ParentExitAsync(int? parent, CancellationToken cancellationToken)
    {
        if (parent is not { } pid)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken).ContinueWith(_ => { }, TaskScheduler.Default);
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        do
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                if (process.HasExited)
                {
                    return;
                }
            }
            catch (ArgumentException)
            {
                return;
            }
        }
        while (await timer.WaitForNextTickAsync(cancellationToken).AsTask().ContinueWith(t => t is { IsCompletedSuccessfully: true, Result: true }, TaskScheduler.Default));
    }
}
