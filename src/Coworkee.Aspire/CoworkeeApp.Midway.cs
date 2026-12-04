using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Utils;
using Coworkee.Aspire.Settings;
using Nextended.Aspire.Hosting.Midway;

namespace Aspire.Hosting;

public sealed partial class CoworkeeApp
{
    /// <summary>The name of Midway's capture listener, the target for webhook tests (<c>Coworkee:Midway:CaptureUrl</c>).</summary>
    public const string MidwayCaptureListener = "capture";

    /// <summary>Midway of <see cref="CoworkeeAppOptions.UseMidway"/>; in a deployment with the auth server unless <see cref="CoworkeeTools.Midway"/> is switched off.</summary>
    public IResourceBuilder<MidwayResource>? Midway { get; private set; }

    private void AddMidway(Action<IResourceBuilder<MidwayResource>> configure)
    {
        // the forward proxy decrypts HTTPS; the services accept its certificates in the proxied handler only, checked against the CA of this instance
        var midway = Builder.AddMidway(CoworkeeTools.Midway)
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
            // the sign-in proxy publishes it (AddSignInProxy takes this off again); without the auth server Midway stays out of a deployment
            midway.WithAnnotation(ManifestPublishingCallbackAnnotation.Ignore);
            // the listeners stay internal: Container Apps maps them as TCP ports of the app (additionalPortMappings), Compose exposes them on its network only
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
    /// The services get Midway's addresses (<c>Coworkee:Midway</c>): its API for the certificate authority, the forward proxy the setting
    /// <c>Midway.RouteOutgoingRequests</c> sends their outgoing calls through, and the capture listener as webhook target. A deployment without the
    /// auth server has no Midway, so its services get nothing and the setting stays hidden.
    /// </summary>
    private void WireMidway(IResourceBuilder<MidwayResource> midway)
    {
        if (Publishing && !_behindSignIn.Contains(midway.Resource))
        {
            return;
        }

        var resource = midway.Resource;
        foreach (var service in _services.OfType<ProjectResource>().Select(Builder.CreateResourceBuilder))
        {
            service.WithSetting(s => s.Coworkee.Midway.Url, Http(resource.HttpEndpoint))
                .WithSetting(s => s.Coworkee.Midway.ProxyUrl, Http(resource.GetEndpoint(MidwayResource.OutboundRouteName)))
                .WithSetting(s => s.Coworkee.Midway.CaptureUrl, Http(resource.GetEndpoint(MidwayCaptureListener)));
        }
    }
}
