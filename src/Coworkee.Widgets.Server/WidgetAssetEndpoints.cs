using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Widgets;
using Coworkee.Theming;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace Coworkee.Widgets.Server;

/// <summary>The loader, the manifest and the preview frame, next to the files of the widgets app.</summary>
internal static partial class WidgetAssetEndpoints
{
    public static void Map(IEndpointRouteBuilder app, string basePath)
    {
        var assets = app.MapGroup(basePath.TrimEnd('/')).WithTags("Widgets").AllowAnonymous();
        assets.MapGet("/cw.js", (HttpContext context) => Asset(context, Loader.Value, "text/javascript; charset=utf-8")).RequireCors(WidgetCors.Assets);
        assets.MapGet("/hostile.css", (HttpContext context) => Asset(context, Read("hostile.css"), "text/css; charset=utf-8"));
        assets.MapGet("/manifest.json", (WidgetManifestDto manifest) => Results.Ok(manifest)).RequireCors(WidgetCors.Assets);
        assets.MapGet("/frame", Frame);
    }

    private static Stream Open(string file) => typeof(WidgetAssetEndpoints).Assembly.GetManifestResourceStream($"Coworkee.Widgets.Server.Assets.{file}")!;

    private static string Read(string file)
    {
        using var reader = new StreamReader(Open(file));
        return reader.ReadToEnd();
    }

    /// <summary>
    /// The loader as pages get it: cw.js with Coworkee.Widgets' <c>wwwroot/cw-captcha.js</c> (the module widgets inside an app import through
    /// <c>cw-bus.js</c>) in place of its marker, every <c>export</c> dropped, so the captcha dialog and solver have one source for both.
    /// </summary>
    internal static readonly Lazy<string> Loader = new(() =>
        Read("cw.js").Replace("/*cw-captcha.js*/", Export().Replace(Read("cw-captcha.js"), ""), StringComparison.Ordinal));

    private static readonly Lazy<string> FrameTemplate = new(() => Read("frame.html"));

    // the loader changes with the library; pages always ask whether their copy is current
    private static IResult Asset(HttpContext context, string content, string contentType)
    {
        context.Response.Headers.CacheControl = "no-cache";
        return Results.Content(content, contentType);
    }

    // The frame runs on the API's origin (bff=1: on the app's, served by its backend at /bff/widgets/frame), so nothing of the query reaches the page unchecked: only registered tags, the widget's own attribute
    // and event names; values HTML-encoded in the markup and JSON-encoded (JsonSerializer escapes <, > and quotes) in the script.
    private static async Task<IResult> Frame(HttpContext context, WidgetManifestDto manifest, IOptions<WidgetServerOptions> options, IDispatcher dispatcher,
        string? tag, string? attrs, string? key, string? theme, string? culture, string? hostile, string? events, string? bff)
    {
        if (manifest.Widgets.FirstOrDefault(w => string.Equals(w.Tag, tag, StringComparison.OrdinalIgnoreCase)) is not { } widget)
        {
            return Results.NotFound();
        }

        if (!string.IsNullOrEmpty(key) && !KeyPattern().IsMatch(key))
        {
            return Invalid("key is no publishable key");
        }

        if (!string.IsNullOrEmpty(culture) && !CulturePattern().IsMatch(culture))
        {
            return Invalid("culture is no culture name");
        }

        if (!string.IsNullOrEmpty(theme) && !ThemeModes.Contains(theme, StringComparer.OrdinalIgnoreCase)
            && !(await dispatcher.SendAsync(new GetBuiltInThemes(), context.RequestAborted) is { IsSuccess: true } themes
                && themes.Value.Any(t => string.Equals(t.Name, theme, StringComparison.OrdinalIgnoreCase))))
        {
            return Invalid("theme is no mode and no built-in theme");
        }

        Dictionary<string, JsonElement> values;
        try
        {
            values = string.IsNullOrWhiteSpace(attrs) ? [] : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(attrs) ?? [];
        }
        catch (JsonException)
        {
            return Invalid("attrs is no JSON object");
        }

        var element = new System.Text.StringBuilder("<").Append(widget.Tag);
        var written = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, value) in values)
        {
            var parameter = widget.Parameters.FirstOrDefault(p => string.Equals(p.Attribute, name, StringComparison.OrdinalIgnoreCase));
            var (attribute, type) = string.Equals(name, "group", StringComparison.OrdinalIgnoreCase) ? ("group", "string")
                : parameter is not null ? (parameter.Attribute, parameter.Type)
                : (null, null);
            // false against a default of true must be written (dense="false"), else the loader reads the absent attribute as the default
            var text = type == "boolean" && value.ValueKind == JsonValueKind.False && parameter?.Default is { ValueKind: JsonValueKind.True }
                ? "false"
                : WidgetAttributes.Format(type ?? "string", value);
            if (attribute is null || !written.Add(attribute) || text is null)
            {
                continue;
            }

            element.Append(' ').Append(attribute);
            if (type != "boolean" || text == "false")
            {
                element.Append("=\"").Append(HtmlEncoder.Default.Encode(text)).Append('"');
            }
        }

        element.Append("></").Append(widget.Tag).Append('>');
        var root = GetWidgetsInfoHandler.PublicRoot(options.Value, context.Request);
        // absolute: served by the app's backend, the page is not next to the loader
        var widgetsBase = root + options.Value.BasePath.TrimEnd('/') + "/";
        // the app's own pages (the developer portal) frame it and get its messages; nobody else
        var parents = options.Value.AppOrigins.Prepend(root).Select(WidgetOrigin.Normalize).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
        var config = JsonSerializer.Serialize(new
        {
            tag = widget.Tag,
            api = root + "/",
            @base = widgetsBase,
            // "as me" in the developer portal: the widgets call the API through the app's backend with its session cookie, no token and no key
            bff = bff == "1",
            key = bff == "1" ? null : key,
            culture,
            theme,
            events = (events ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Where(e => widget.Events.Any(w => w.Name == e)).Distinct().ToArray(),
            parents,
        });
        // only the frame's own script runs, and what it loads: no inline handler, even if markup slipped through
        var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
        context.Response.Headers.ContentSecurityPolicy = $"script-src 'nonce-{nonce}' 'strict-dynamic' 'wasm-unsafe-eval'; object-src 'none'; base-uri 'none'; frame-ancestors 'self' {string.Join(' ', parents)}";
        context.Response.Headers.CacheControl = "no-store";
        // one pass over the template: a value is never searched for placeholders again
        var page = Placeholder().Replace(FrameTemplate.Value, m => m.Value switch
        {
            "<!--hostile-->" => hostile == "1" ? $"""<link rel="stylesheet" href="{HtmlEncoder.Default.Encode(widgetsBase + "hostile.css")}">""" : "",
            "<!--element-->" => element.ToString(),
            "/*config*/null" => config,
            _ => nonce,
        });
        return Results.Content(page, "text/html; charset=utf-8");
    }

    private static readonly string[] ThemeModes = ["light", "dark", "auto"];

    private static IResult Invalid(string title) => Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: title);

    [GeneratedRegex("^export ", RegexOptions.Multiline)]
    private static partial Regex Export();

    [GeneratedRegex(@"<!--hostile-->|<!--element-->|/\*config\*/null|__nonce__")]
    private static partial Regex Placeholder();

    [GeneratedRegex("^" + ApiKeyDefaults.PublishablePrefix + @"[A-Za-z0-9_-]{1,128}\z")]
    private static partial Regex KeyPattern();

    // BCP 47 shape: de, de-DE, zh-Hant-TW
    [GeneratedRegex(@"^[A-Za-z]{2,8}(-[A-Za-z0-9]{1,8}){0,3}\z")]
    internal static partial Regex CulturePattern();
}
