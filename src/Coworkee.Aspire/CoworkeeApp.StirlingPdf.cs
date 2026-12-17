using Aspire.Hosting.ApplicationModel;
using Coworkee.Contracts.Pdf;

namespace Aspire.Hosting;

public sealed partial class CoworkeeApp
{
    /// <summary>The Stirling-PDF image the app host runs and deploys (the standard variant: OCR with Tesseract and OCRmyPDF, without the AI engine of <c>-fat</c>).</summary>
    public const string StirlingPdfImage = "stirlingtools/stirling-pdf";
    public const string StirlingPdfTag = "3.6.1";

    /// <summary>Stirling-PDF of <see cref="CoworkeeAppOptions.UseStirlingPdf"/>; in a deployment with the auth server unless <see cref="CoworkeeTools.StirlingPdf"/> is switched off.</summary>
    public IResourceBuilder<ContainerResource>? StirlingPdf { get; private set; }

    /// <summary>oauth2-proxy in front of <see cref="StirlingPdf"/> (<c>stirlingpdf-signin</c>): users with <see cref="PdfToolsPermissions.Use"/>.</summary>
    public IResourceBuilder<ContainerResource>? StirlingPdfSignIn { get; private set; }

    private void AddStirlingPdf(Action<IResourceBuilder<ContainerResource>> configure)
    {
        // no volume: with its login off Stirling keeps nothing worth keeping, it writes its settings.yml anew on every start
        var stirling = Builder.AddContainer(CoworkeeTools.StirlingPdf, StirlingPdfImage, StirlingPdfTag)
            .WithImageRegistry("docker.io")
            .WithHttpEndpoint(targetPort: 8080, name: "http")
            .WithUrlForEndpoint("http", u => u.DisplayText = "PDF tools")
            // the sign-in proxy (or nobody, locally without the auth server) decides who gets in; Stirling's own login would ask a second time
            .WithEnvironment("SECURITY_ENABLELOGIN", "false")
            .WithEnvironment("SYSTEM_ENABLEANALYTICS", "false")
            .WithEnvironment("SYSTEM_ENABLEPOSTHOG", "false")
            .WithEnvironment("SYSTEM_ENABLESCARF", "false")
            // no update check against GitHub (the image is pinned) and no feedback sent to Stirling
            .WithEnvironment("SYSTEM_SHOWUPDATE", "false")
            .WithEnvironment("SYSTEM_ENABLEFEEDBACK", "false")
            // without its login every user would see the server settings
            .WithEnvironment("SYSTEM_SHOWSETTINGSWHENNOLOGIN", "false");

        if (Publishing)
        {
            // its sign-in proxy publishes it (AddSignInProxy takes this off again): without the auth server Stirling stays out of a deployment, it has no login of its own then
            stirling.WithAnnotation(ManifestPublishingCallbackAnnotation.Ignore)
                .WithEndpoint("http", e => e.IsExternal = false);
        }

        StirlingPdf = stirling;
        configure(stirling);
    }

    /// <summary>
    /// Stirling-PDF behind oauth2-proxy (<c>stirlingpdf-signin</c>): the browser signs in at the auth server, which lets in users of every organisation who hold
    /// <see cref="PdfToolsPermissions.Use"/> (checked again at every refresh of the proxy's session). Stirling's own login stays off.
    /// </summary>
    private void AddStirlingPdfSignIn(IResourceBuilder<ContainerResource> stirling) =>
        StirlingPdfSignIn = AddSignInProxy(CoworkeeTools.StirlingPdf, "PDF tools", stirling.GetEndpoint("http"), permission: PdfToolsPermissions.Use)
            // PDFs of 100 MB and more pass the proxy
            .WithEnvironment("OAUTH2_PROXY_UPSTREAM_TIMEOUT", "300s");
}
