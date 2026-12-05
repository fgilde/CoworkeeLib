using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Utils;
using Coworkee.Aspire.Settings;
using Nextended.Aspire.Hosting.Midway;

namespace Aspire.Hosting;

public sealed partial class CoworkeeApp
{
    /// <summary>The name of Midway's capture listener, the target for webhook tests (<c>Coworkee:Midway:CaptureUrl</c>).</summary>
    public const string MidwayCaptureListener = "capture";

    /// <summary>The Midway image the app host runs and deploys: 0.1.5 answers on the UI's port under <c>/capture/{name}</c>.</summary>
    public const string MidwayImageTag = "v0.1.5";

    /// <summary>Midway of <see cref="CoworkeeAppOptions.UseMidway"/>; in a deployment with the auth server unless <see cref="CoworkeeTools.Midway"/> is switched off.</summary>
    public IResourceBuilder<MidwayResource>? Midway { get; private set; }

    private void AddMidway(Action<IResourceBuilder<MidwayResource>> configure)
    {
        // the forward proxy decrypts HTTPS; the services accept its certificates in the proxied handler only, checked against the CA of this instance
        var midway = Builder.AddMidway(CoworkeeTools.Midway, tag: MidwayImageTag)
            .WithTitle(Title)
            .WithForwardListener(decryptHttps: true)
            .WithCaptureListener(MidwayCaptureListener);

        // Nextended names the volume after the resource only, so every app on the machine would share it; the CA in it has to stay the same
        if (Persistent)
        {
            midway.WithDataVolume(DataVolume(CoworkeeTools.Midway) ?? VolumeNameGenerator.Generate(midway, "data"));
        }
        else
        {
            midway.Resource.Annotations.OfType<ContainerMountAnnotation>().Where(m => m.Target == "/data").ToList().ForEach(m => midway.Resource.Annotations.Remove(m));
        }

        if (Publishing)
        {
            // its sign-in at the auth server publishes it (AddMidwaySignIn takes this off again); without the auth server Midway stays out of a deployment
            midway.WithAnnotation(ManifestPublishingCallbackAnnotation.Ignore);
            // the listeners stay internal: Container Apps maps them as TCP ports of the app (additionalPortMappings), Compose exposes them on its network only;
            // the capture listener answers on the UI's port too (/capture/{name}), which is what reaches it from outside
        }

        Midway = midway;
        configure(midway);
        // the services are added after the tools
        Builder.Eventing.Subscribe<BeforeStartEvent>((_, _) =>
        {
            WireMidway(midway);
            return Task.CompletedTask;
        });
    }

    /// <summary>
    /// Midway signs people in at the auth server itself (OpenID Connect, a client <c>{app}-midway</c>): administrators of the system organisation only, as
    /// Midway's admins, everybody else is refused. The sign-in guards the UI and its API only; the capture listener answers on the UI's port under
    /// <c>/capture/{name}</c> without it (Midway 0.1.5), so webhooks of other systems reach it at Midway's public address.
    /// </summary>
    private void AddMidwaySignIn(IResourceBuilder<MidwayResource> midway)
    {
        _midwaySignIn = true;
        midway.Resource.Annotations.Remove(ManifestPublishingCallbackAnnotation.Ignore);
        var url = ToolUrl(midway, MidwayResource.HttpEndpointName);
        var (clientId, secret) = AddToolClient(CoworkeeTools.Midway, "Midway", ReferenceExpression.Create($"{url}/signin-oidc"));
        midway.WithSingleSignOn(PublicUrl(AuthServer!), clientId, secret, Title, scopes: ["openid", "profile", "email"])
            .WithSignInRoles(admins: ["admin"], defaultRole: MidwayRoles.None)
            .WithRequireAuth();
        if (Publishing)
        {
            // behind the ingress or reverse proxy: the redirect address of the sign-in has to be https like the one registered at the auth server
            midway.WithEnvironment("ASPNETCORE_FORWARDEDHEADERS_ENABLED", "true");
        }
    }

    private bool _midwaySignIn;

    /// <summary>
    /// The services get Midway's addresses (<c>Coworkee:Midway</c>): its API for the certificate authority, the forward proxy the setting
    /// <c>Midway.RouteOutgoingRequests</c> sends their outgoing calls through, and the capture listener as webhook target. A deployment without the
    /// auth server has no Midway, so its services get nothing and the setting stays hidden.
    /// </summary>
    private void WireMidway(IResourceBuilder<MidwayResource> midway)
    {
        if (Publishing && !_midwaySignIn)
        {
            return;
        }

        var resource = midway.Resource;
        foreach (var service in _services.OfType<ProjectResource>().Select(Builder.CreateResourceBuilder))
        {
            service.WithSetting(s => s.Coworkee.Midway.Url, Http(resource.HttpEndpoint))
                .WithSetting(s => s.Coworkee.Midway.ProxyUrl, Http(resource.GetEndpoint(MidwayResource.OutboundRouteName)))
                // the capture listener on the UI's port: plain http inside, no port of its own to publish
                .WithSetting(s => s.Coworkee.Midway.CaptureUrl, ReferenceExpression.Create($"{Http(resource.HttpEndpoint)}/capture/{MidwayCaptureListener}"));
        }
    }
}
