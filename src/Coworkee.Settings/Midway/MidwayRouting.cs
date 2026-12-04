using System.Net;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Settings;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Coworkee.Settings.Midway;

/// <summary>
/// Sends the outgoing calls of the <see cref="System.Net.Http.IHttpClientFactory"/> clients through Midway's forward proxy while the setting
/// <see cref="MidwaySettings.RouteOutgoingRequests"/> is on, switched at runtime: the clients get a proxy that asks this class on every request. Calls inside
/// the system (loopback, host names without a dot, <c>*.internal</c>, <c>*.local</c>, Midway itself) go out directly. Midway decrypts HTTPS with its own
/// certificate authority; a proxied handler accepts a certificate that fails the normal check only when it chains to the CA downloaded from this Midway
/// (<c>/api/ca.crt</c>) when the setting was switched on. Nothing is trusted machine-wide.
/// </summary>
public sealed partial class MidwayRouting(IOptions<CoworkeeMidwayOptions> options, ILogger<MidwayRouting> logger)
{
    private static readonly HttpClient Direct = new(new SocketsHttpHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(10) };

    private volatile bool _active;
    private volatile X509Certificate2? _ca;

    private CoworkeeMidwayOptions Options => options.Value;

    /// <summary>Whether the app host wired Midway (<see cref="CoworkeeMidwayOptions.IsWired"/>); without it nothing goes through Midway.</summary>
    public bool IsWired => Options.IsWired;

    /// <summary>Whether outgoing calls go through Midway now.</summary>
    public bool IsActive => _active;

    /// <summary>Midway's forward proxy.</summary>
    public Uri? ProxyUri => Uri.TryCreate(Options.ProxyUrl, UriKind.Absolute, out var uri) ? uri : null;

    /// <summary>Downloads the certificate authority; replaceable in tests.</summary>
    internal Func<Uri, CancellationToken, Task<string>> DownloadCa { get; set; } = (uri, ct) => Direct.GetStringAsync(uri, ct);

    /// <summary>Reads the setting and switches; on the way on it downloads Midway's certificate authority again.</summary>
    public async Task RefreshAsync(ISettingProvider settings, CancellationToken cancellationToken)
    {
        if (!IsWired)
        {
            return;
        }

        var on = await settings.GetAsync<bool>(MidwaySettings.RouteOutgoingRequests, cancellationToken);
        if (on == _active)
        {
            return;
        }

        if (on)
        {
            _ca = await LoadCaAsync(cancellationToken);
            LogOn(logger, Options.ProxyUrl);
        }
        else
        {
            LogOff(logger);
        }

        _active = on;
    }

    private async Task<X509Certificate2?> LoadCaAsync(CancellationToken cancellationToken)
    {
        var url = new Uri(new Uri(Options.Url!), "/api/ca.crt");
        try
        {
            return X509Certificate2.CreateFromPem(await DownloadCa(url, cancellationToken));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogNoCa(logger, exception, url);
            return null;
        }
    }

    /// <summary>Whether a call to <paramref name="destination"/> goes through Midway now.</summary>
    public bool Routes(Uri destination) => _active && !IsInternal(destination);

    private bool IsInternal(Uri destination)
    {
        var host = destination.IdnHost;
        return destination.IsLoopback || !host.Contains('.', StringComparison.Ordinal)
            || host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase) || host.Contains(".internal.", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
            || new[] { Options.Url, Options.ProxyUrl, Options.CaptureUrl }.Any(url => Uri.TryCreate(url, UriKind.Absolute, out var own) && string.Equals(own.IdnHost, host, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Whether <paramref name="host"/>:<paramref name="port"/> is Midway's forward proxy (a handler connecting there sends through Midway).</summary>
    public bool IsProxy(string host, int port) =>
        ProxyUri is { } proxy && proxy.Port == port && string.Equals(proxy.IdnHost, host, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A certificate that failed the normal check only because its chain is not trusted is accepted while Midway routes and the chain ends in Midway's CA.
    /// Name mismatches and every other error stay refused; a certificate that passed the normal check needs no help.
    /// </summary>
    public bool Accepts(X509Certificate? certificate, SslPolicyErrors errors)
    {
        if (errors != SslPolicyErrors.RemoteCertificateChainErrors || !_active || _ca is not { } ca || certificate is null)
        {
            return false;
        }

        using var leaf = new X509Certificate2(certificate);
        using var chain = new X509Chain();
        chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        chain.ChainPolicy.CustomTrustStore.Add(ca);
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        return chain.Build(leaf) && chain.ChainElements[^1].Certificate.RawDataMemory.Span.SequenceEqual(ca.RawDataMemory.Span);
    }

    /// <summary>
    /// Gives a primary handler the switchable proxy and the certificate check; other handlers stay as they are. The clients of <see cref="System.Net.Http.IHttpClientFactory"/>
    /// get it by themselves; call it for a handler made by hand.
    /// </summary>
    public void Attach(HttpMessageHandler handler)
    {
        switch (handler)
        {
            case SocketsHttpHandler sockets:
                sockets.Proxy = new MidwayProxy(this, sockets.UseProxy ? sockets.Proxy ?? HttpClient.DefaultProxy : null);
                sockets.UseProxy = true;
                var socketsCheck = sockets.SslOptions.RemoteCertificateValidationCallback;
                sockets.SslOptions.RemoteCertificateValidationCallback = (sender, certificate, chain, errors) =>
                    (socketsCheck?.Invoke(sender, certificate, chain, errors) ?? errors == SslPolicyErrors.None) || Accepts(certificate, errors);
                break;
            case HttpClientHandler client:
                client.Proxy = new MidwayProxy(this, client.UseProxy ? client.Proxy ?? HttpClient.DefaultProxy : null);
                client.UseProxy = true;
                var clientCheck = client.ServerCertificateCustomValidationCallback;
                client.ServerCertificateCustomValidationCallback = (request, certificate, chain, errors) =>
                    (clientCheck?.Invoke(request, certificate, chain, errors) ?? errors == SslPolicyErrors.None) || Accepts(certificate, errors);
                break;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outgoing requests go through Midway at {Proxy} (setting Midway.RouteOutgoingRequests): Midway records their headers and bodies.")]
    private static partial void LogOn(ILogger logger, string? proxy);

    [LoggerMessage(Level = LogLevel.Information, Message = "Outgoing requests go out directly again (setting Midway.RouteOutgoingRequests is off).")]
    private static partial void LogOff(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Midway's certificate authority could not be read from {Url}: HTTPS calls through Midway fail until the setting is switched on again.")]
    private static partial void LogNoCa(ILogger logger, Exception exception, Uri url);

    /// <summary>The proxy of the clients: Midway while it routes, else what the handler had (none, or the system's proxy).</summary>
    private sealed class MidwayProxy(MidwayRouting routing, IWebProxy? inner) : IWebProxy
    {
        public ICredentials? Credentials
        {
            get => inner?.Credentials;
            set
            {
                if (inner is not null)
                {
                    inner.Credentials = value;
                }
            }
        }

        public Uri? GetProxy(Uri destination) => routing.Routes(destination) ? routing.ProxyUri : inner?.GetProxy(destination);

        public bool IsBypassed(Uri host) => !routing.Routes(host) && (inner?.IsBypassed(host) ?? true);
    }
}

/// <summary>Attaches <see cref="MidwayRouting"/> to the primary handler of every <see cref="System.Net.Http.IHttpClientFactory"/> client, after the client's own configuration.</summary>
internal sealed class MidwayHandlerFilter(MidwayRouting routing) : IHttpMessageHandlerBuilderFilter
{
    public Action<HttpMessageHandlerBuilder> Configure(Action<HttpMessageHandlerBuilder> next) => builder =>
    {
        next(builder);
        if (routing.IsWired)
        {
            routing.Attach(builder.PrimaryHandler);
        }
    };
}
