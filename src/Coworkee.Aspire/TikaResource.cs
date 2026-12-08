using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

/// <summary>An Apache Tika server; its connection string is its http address, what Coworkee.Extraction reads as <c>ConnectionStrings:tika</c>.</summary>
public sealed class TikaResource(string name) : ContainerResource(name), IResourceWithConnectionString
{
    public const string EndpointName = "http";

    /// <summary>The name services get its address under: <c>ConnectionStrings:tika</c>.</summary>
    public const string ConnectionStringName = "tika";

    public const int Port = 9998;

    public EndpointReference Endpoint => new(this, EndpointName);

    // the url, not host and port: Container Apps answer an internal http ingress on 80 (or 443 with https), never on the port of a host:port pair
    public ReferenceExpression ConnectionStringExpression => ReferenceExpression.Create($"{Endpoint.Property(EndpointProperty.Url)}");
}

public static class TikaResourceExtensions
{
    public const string Image = "apache/tika";

    /// <summary>The <c>-full</c> image brings Tesseract (OCR of scans and pictures) with English, German, French, Italian, Spanish and Japanese.</summary>
    public const string Tag = "3.4.0.0-full";

    /// <summary>
    /// An Apache Tika server (http 9998, internal: a deployment gives it ingress inside the environment only) that reads the text of PDFs, Office files and
    /// pictures, with OCR by Tesseract for scans. It keeps nothing, so it has no volume. <c>coworkee deploy azure</c> gives it 1 CPU and 2 GiB (OCR of
    /// large scans needs more than the default 1 GiB).
    /// </summary>
    public static IResourceBuilder<TikaResource> AddTika(this IDistributedApplicationBuilder builder, string name = "tika") =>
        builder.AddResource(new TikaResource(name))
            .WithImage(Image, Tag)
            .WithImageRegistry("docker.io")
            .WithHttpEndpoint(targetPort: TikaResource.Port, name: TikaResource.EndpointName)
            .WithHttpHealthCheck("/version", endpointName: TikaResource.EndpointName);
}
