using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

/// <summary>Gotenberg, the PDF renderer of Coworkee.Pdf; its connection string is its http address, read as <c>ConnectionStrings:gotenberg</c>.</summary>
public sealed class GotenbergResource(string name) : ContainerResource(name), IResourceWithConnectionString
{
    public const string EndpointName = "http";

    /// <summary>The name services get its address under: <c>ConnectionStrings:gotenberg</c>.</summary>
    public const string ConnectionStringName = "gotenberg";

    public const int Port = 3000;

    public EndpointReference Endpoint => new(this, EndpointName);

    public ReferenceExpression ConnectionStringExpression => ReferenceExpression.Create($"{Endpoint.Property(EndpointProperty.Url)}");
}

public static class GotenbergResourceExtensions
{
    public const string Image = "gotenberg/gotenberg";

    public const string Tag = "8.40.0";

    /// <summary>Chromium of Gotenberg loads nothing but the files of the request: a template cannot fetch internal addresses (no server-side request forgery).</summary>
    public const string DenyList = "^(?!file:///tmp/).*";

    /// <summary>
    /// A Gotenberg container (MIT, Chromium and LibreOffice behind an HTTP API) on port 3000, internal: a deployment gives it ingress inside the environment only.
    /// Chromium loads no remote addresses (<see cref="DenyList"/>), so images and fonts of a template are embedded. <c>coworkee deploy azure</c> gives it 1 CPU and 2 GiB.
    /// </summary>
    public static IResourceBuilder<GotenbergResource> AddGotenberg(this IDistributedApplicationBuilder builder, string name = "gotenberg") =>
        builder.AddResource(new GotenbergResource(name))
            .WithImage(Image, Tag)
            .WithImageRegistry("docker.io")
            .WithHttpEndpoint(targetPort: GotenbergResource.Port, name: GotenbergResource.EndpointName)
            .WithArgs("gotenberg", $"--chromium-deny-list={DenyList}")
            .WithHttpHealthCheck("/health")
            .WithUrlForEndpoint(GotenbergResource.EndpointName, u => u.DisplayText = "Gotenberg");
}
