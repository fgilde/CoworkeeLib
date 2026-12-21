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

    /// <summary>
    /// Paths of Stirling the sign-in proxy answers with 404: saved policies (automations), their sources and server processing folders are one store for
    /// every user of every organisation and Stirling lets anyone without its login write them (checked on 3.6.1); its admin and settings endpoints
    /// refuse (403) without the login.
    /// </summary>
    public static readonly IReadOnlyList<string> StirlingPdfBlockedPaths = ["/api/v1/policies", "/api/v1/sources", "/api/v1/processing-folders"];

    /// <summary>
    /// The page of Stirling that takes a PDF from the app (<c>/coworkee-open.html</c>): Stirling has no address that opens a document, so the app opens this
    /// page, sends the file with <c>postMessage</c> and the page hands it to Stirling's file input. Stirling serves it from <c>/customFiles/static</c>.
    /// </summary>
    public const string StirlingPdfOpenPage = "coworkee-open.html";

    private void AddStirlingPdf(Action<IResourceBuilder<ContainerResource>> configure)
    {
        // no volume: with its login off Stirling keeps nothing worth keeping, it writes its settings.yml anew on every start
        var stirling = Builder.AddContainer(CoworkeeTools.StirlingPdf, StirlingPdfImage, StirlingPdfTag)
            .WithImageRegistry("docker.io")
            .WithHttpEndpoint(targetPort: 8080, name: "http")
            .WithUrlForEndpoint("http", u => u.DisplayText = "PDF tools")
            // the open page goes in as base64 and is written before Stirling's own start (tini -- /scripts/init.sh of the image): no volume, no file to
            // copy, the same in every deployment (like the setup of Uptime Kuma); no $ in the command, Docker Compose would read it as its own variable
            .WithEntrypoint("tini")
            .WithArgs("--", "sh", "-c", $"mkdir -p /customFiles/static && printenv COWORKEE_PDF_OPEN | base64 -d > /customFiles/static/{StirlingPdfOpenPage} && exec /scripts/init.sh")
            .WithEnvironment("COWORKEE_PDF_OPEN", Convert.ToBase64String(StirlingPdfOpenPageContent()))
            // the sign-in proxy (or nobody, locally without the auth server) decides who gets in; Stirling's own login would ask a second time
            .WithEnvironment("SECURITY_ENABLELOGIN", "false")
            .WithEnvironment("SYSTEM_ENABLEANALYTICS", "false")
            .WithEnvironment("SYSTEM_ENABLEPOSTHOG", "false")
            .WithEnvironment("SYSTEM_ENABLESCARF", "false")
            // no update check against GitHub (the image is pinned) and no feedback sent to Stirling
            .WithEnvironment("SYSTEM_SHOWUPDATE", "false")
            .WithEnvironment("SYSTEM_ENABLEFEEDBACK", "false")
            // without its login every user would see the server settings
            .WithEnvironment("SYSTEM_SHOWSETTINGSWHENNOLOGIN", "false")
            // users of every organisation reach it: nothing that loads an address the user names on the server (Stirling calls URL to PDF internal only),
            // HTML and Markdown conversions load no remote resources, no automations (one store for everybody) and no document ingestion
            .WithEnvironment("SYSTEM_ENABLEURLTOPDF", "false")
            .WithEnvironment("ENDPOINTS_TOREMOVE", "url-to-pdf")
            .WithEnvironment("ENDPOINTS_GROUPSTOREMOVE", "Automation")
            .WithEnvironment("SYSTEM_HTML_URLSECURITY_ENABLED", "true")
            .WithEnvironment("SYSTEM_HTML_URLSECURITY_LEVEL", "MAX")
            .WithEnvironment("SECURITY_VALIDATION_ALLOWAIA", "false")
            .WithEnvironment("DOCPARSE_ENABLED", "false")
            // the proxy passes its session cookie on (7 KB for an administrator with many permissions); Jetty's 8 KB limit for the whole request header answers 431
            .WithEnvironment("SERVER_MAX_HTTP_REQUEST_HEADER_SIZE", "64KB");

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
            // the blocked paths (with and without a sub path) go to a folder that does not exist: 404
            .WithEnvironment("OAUTH2_PROXY_UPSTREAMS", ReferenceExpression.Create(
                $"{Http(stirling.GetEndpoint("http"))}{string.Concat(StirlingPdfBlockedPaths.SelectMany(p => new[] { $",file:///nonexistent/#{p}", $",file:///nonexistent/#{p}/" }))}"))
            // PDFs of 100 MB and more pass the proxy
            .WithEnvironment("OAUTH2_PROXY_UPSTREAM_TIMEOUT", "300s");

    private static byte[] StirlingPdfOpenPageContent()
    {
        using var stream = typeof(CoworkeeApp).Assembly.GetManifestResourceStream("StirlingPdf.coworkee-open.html")!;
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
