using System.Text.Encodings.Web;
using System.Text.Json;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Coworkee.Widgets.Server;

/// <summary>The loader, the manifest and the preview frame, next to the files of the widgets app.</summary>
internal static class WidgetAssetEndpoints
{
    public static void Map(IEndpointRouteBuilder app, string basePath)
    {
        var assets = app.MapGroup(basePath.TrimEnd('/')).WithTags("Widgets").AllowAnonymous();
        assets.MapGet("/cw.js", (HttpContext context) => Asset(context, "cw.js", "text/javascript")).RequireCors(WidgetCors.Assets);
        assets.MapGet("/hostile.css", (HttpContext context) => Asset(context, "hostile.css", "text/css"));
        assets.MapGet("/manifest.json", (WidgetManifestDto manifest) => Results.Ok(manifest)).RequireCors(WidgetCors.Assets);
        assets.MapGet("/frame", Frame);
    }

    private static Stream Open(string file) => typeof(WidgetAssetEndpoints).Assembly.GetManifestResourceStream($"Coworkee.Widgets.Server.Assets.{file}")!;

    private static readonly Lazy<string> FrameTemplate = new(() =>
    {
        using var reader = new StreamReader(Open("frame.html"));
        return reader.ReadToEnd();
    });

    // the loader changes with the library; pages always ask whether their copy is current
    private static IResult Asset(HttpContext context, string file, string contentType)
    {
        context.Response.Headers.CacheControl = "no-cache";
        return Results.Stream(Open(file), contentType);
    }

    // The frame runs on the API's origin, so nothing of the query reaches the page unchecked: only registered tags, the widget's own attribute
    // and event names; values HTML-encoded in the markup and JSON-encoded (JsonSerializer escapes <, > and quotes) in the script.
    private static IResult Frame(HttpContext context, WidgetManifestDto manifest, IOptions<WidgetServerOptions> options,
        string? tag, string? attrs, string? key, string? theme, string? culture, string? hostile, string? events)
    {
        if (manifest.Widgets.FirstOrDefault(w => string.Equals(w.Tag, tag, StringComparison.OrdinalIgnoreCase)) is not { } widget)
        {
            return Results.NotFound();
        }

        Dictionary<string, JsonElement> values;
        try
        {
            values = string.IsNullOrWhiteSpace(attrs) ? [] : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(attrs) ?? [];
        }
        catch (JsonException)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "attrs is no JSON object");
        }

        var element = new System.Text.StringBuilder("<").Append(widget.Tag);
        var written = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, value) in values)
        {
            var (attribute, type) = string.Equals(name, "group", StringComparison.OrdinalIgnoreCase) ? ("group", "string")
                : widget.Parameters.FirstOrDefault(p => string.Equals(p.Attribute, name, StringComparison.OrdinalIgnoreCase)) is { } parameter ? (parameter.Attribute, parameter.Type)
                : (null, null);
            if (attribute is null || !written.Add(attribute) || WidgetAttributes.Format(type!, value) is not { } text)
            {
                continue;
            }

            element.Append(' ').Append(attribute);
            if (type != "boolean")
            {
                element.Append("=\"").Append(HtmlEncoder.Default.Encode(text)).Append('"');
            }
        }

        element.Append("></").Append(widget.Tag).Append('>');
        var config = JsonSerializer.Serialize(new
        {
            tag = widget.Tag,
            api = GetWidgetsInfoHandler.PublicRoot(options.Value, context.Request) + "/",
            key,
            culture,
            theme,
            events = (events ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Where(e => widget.Events.Any(w => w.Name == e)).Distinct().ToArray(),
        });
        context.Response.Headers.CacheControl = "no-store";
        return Results.Content(FrameTemplate.Value
            .Replace("<!--hostile-->", hostile == "1" ? """<link rel="stylesheet" href="hostile.css">""" : "", StringComparison.Ordinal)
            .Replace("<!--element-->", element.ToString(), StringComparison.Ordinal)
            .Replace("/*config*/null", config, StringComparison.Ordinal), "text/html; charset=utf-8");
    }
}
