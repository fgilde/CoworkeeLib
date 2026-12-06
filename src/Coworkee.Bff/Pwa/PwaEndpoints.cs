using System.Buffers.Binary;
using System.Net;
using System.Text.Json;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Theming;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Coworkee.Bff.Pwa;

/// <summary>
/// The installable app: the web manifest in the colours and with the logo of the visitor's organisation, the service worker, the icon and the
/// page the worker shows without network. A page turns them on by rendering <see cref="CoworkeePwa"/> into its head.
/// </summary>
internal static class PwaEndpoints
{
    public const string ManifestPath = "/manifest.webmanifest";

    public const string IconPath = "/bff/pwa/icon";

    public const string OfflinePath = "/bff/pwa/offline";

    /// <summary>The chat on its own (client page key <c>chat-app</c>): pages below it link <see cref="ChatManifestPath"/>, so browsers install it as an app of its own.</summary>
    public const string ChatAppPath = "/chat/app";

    public const string ChatManifestPath = "/bff/pwa/chat.webmanifest";

    public const string ChatIconPath = "/bff/pwa/chat-icon";

    // Material "forum" (Apache 2.0), white on the colour of the app bar
    private const string ChatGlyph = "M21 6h-2v9H6v2c0 .55.45 1 1 1h11l4 4V7c0-.55-.45-1-1-1zm-4 6V3c0-.55-.45-1-1-1H3c-.55 0-1 .45-1 1v14l4-4h10c.55 0 1-.45 1-1z";

    public static void Map(WebApplication app)
    {
        app.MapGet(ManifestPath, ManifestAsync);
        app.MapGet(ChatManifestPath, ChatManifestAsync);
        app.MapGet(ChatIconPath, ChatIconAsync);
        app.MapGet(PwaServiceWorker.Path, PwaServiceWorker.Serve);
        app.MapGet(IconPath, IconAsync);
        app.MapGet(OfflinePath, OfflineAsync);
    }

    private static Task<IResult> ManifestAsync(HttpContext context, LoadingScreenSource source, IOptions<BffOptions> options) =>
        ManifestForAsync(context, source, options, chat: false);

    // a second app: own id, name, icon and scope, so it installs beside the app and opens without its navigation
    private static Task<IResult> ChatManifestAsync(HttpContext context, LoadingScreenSource source, IOptions<BffOptions> options) =>
        ManifestForAsync(context, source, options, chat: true);

    private static async Task<IResult> ManifestForAsync(HttpContext context, LoadingScreenSource source, IOptions<BffOptions> options, bool chat)
    {
        var theme = (await source.GetAsync(context, LoadingScreenPreferences.Read(context.Request).ThemeId))?.Theme;
        var pwa = options.Value.Pwa;
        var name = pwa.Name is { Length: > 0 } configured ? configured : context.Request.Host.Host;
        var root = chat ? ChatAppPath : "/";
        context.Response.Headers.CacheControl = "private, no-cache";
        context.Response.Headers.Vary = "Cookie";
        return Results.Json(new Dictionary<string, object?>
        {
            ["id"] = root,
            ["name"] = chat ? $"{name} Chat" : name,
            ["short_name"] = chat ? "Chat" : name,
            ["start_url"] = root,
            ["scope"] = root,
            ["display"] = "standalone",
            ["background_color"] = LoadingScreenMarkup.PaletteColor(theme?.PaletteLight, "Background") ?? "#ffffff",
            ["theme_color"] = BarColor(theme?.PaletteLight) ?? "#594ae2",
            ["icons"] = chat ? new List<Dictionary<string, string?>> { Entry(ChatIconPath, ThemeLogo.Svg, "any", null) } : Icons(theme, pwa),
        }, JsonSerializerOptions.Web, "application/manifest+json");
    }

    /// <summary>The chat's icon: a speech bubble on the colour of the visitor's app bar, so it differs from the app's icon at a glance.</summary>
    private static async Task<IResult> ChatIconAsync(HttpContext context, LoadingScreenSource source)
    {
        var theme = (await source.GetAsync(context, LoadingScreenPreferences.Read(context.Request).ThemeId))?.Theme;
        var color = WebUtility.HtmlEncode(BarColor(theme?.PaletteLight) ?? "#594ae2");
        context.Response.Headers.CacheControl = "private, no-cache";
        context.Response.Headers.Vary = "Cookie";
        return Results.Text(
            $"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 96 96"><rect width="96" height="96" rx="22" fill="{color}"/><path transform="translate(18 18) scale(2.5)" fill="#ffffff" d="{ChatGlyph}"/></svg>""",
            ThemeLogo.Svg);
    }

    /// <summary>The colour of the app bar, which the browser's title bar should match.</summary>
    public static string? BarColor(JsonElement? palette) =>
        LoadingScreenMarkup.PaletteColor(palette, "AppbarBackground") ?? LoadingScreenMarkup.PaletteColor(palette, "Primary");

    // the theme's logo, else the app's icon
    private static async Task<IResult> IconAsync(HttpContext context, LoadingScreenSource source, IOptions<BffOptions> options)
    {
        var screen = await source.GetAsync(context, LoadingScreenPreferences.Read(context.Request).ThemeId);
        if (LoadingScreenLogo.Url(screen?.Theme) is not null)
        {
            return await LoadingScreenLogo.ServeAsync(context, source, null);
        }

        var pwa = options.Value.Pwa;
        return (pwa.Icon ?? pwa.Icons.Select(i => i.Src).FirstOrDefault(IsLocal)) is { } icon && IsLocal(icon) ? Results.Redirect(icon) : Results.NotFound();
    }

    private static bool IsLocal(string? path) => path is { Length: > 1 } && path[0] == '/' && path[1] != '/' && path[1] != '\\';

    // the theme's logo; without one the app's icons with their sizes, else its one icon
    private static List<Dictionary<string, string?>> Icons(ThemeDto? theme, BffPwaOptions pwa)
    {
        if ((theme is null || !ThemeLogo.TryRead(theme.Logo, out _, out _)) && pwa.Icons.Where(i => IsLocal(i.Src)).ToList() is { Count: > 0 } icons)
        {
            return [.. icons.Select(i => Entry(i.Src, i.Type ?? TypeOf(i.Src), i.Sizes is { Length: > 0 } sizes ? sizes : "any", i.Purpose))];
        }

        var (type, size) = Icon(theme, pwa.Icon);
        return [Entry(IconPath, type, size, null)];
    }

    private static Dictionary<string, string?> Entry(string src, string? type, string sizes, string? purpose) =>
        new() { ["src"] = src, ["type"] = type, ["sizes"] = sizes, ["purpose"] = purpose is { Length: > 0 } ? purpose : "any" };

    private static string? TypeOf(string? path) => Path.GetExtension(path ?? string.Empty).ToLowerInvariant() switch
    {
        ".svg" => ThemeLogo.Svg, ".png" => "image/png", ".webp" => "image/webp", ".jpg" or ".jpeg" => "image/jpeg", _ => null,
    };

    private static (string? Type, string Sizes) Icon(ThemeDto? theme, string? icon)
    {
        if (theme is not null && ThemeLogo.TryRead(theme.Logo, out var bytes, out var contentType))
        {
            // browsers pick installable icons by size; only PNG says it in its header
            return (contentType, contentType == "image/png" && bytes.Length > 24
                ? $"{BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16))}x{BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20))}"
                : "any");
        }

        return (TypeOf(icon), "any");
    }

    /// <summary>Shown by the service worker for a page while there is no network: the organisation's colours and logo, a hint and a reload link.</summary>
    private static async Task<IResult> OfflineAsync(HttpContext context, LoadingScreenSource source, IOptions<BffOptions> options)
    {
        var preferences = LoadingScreenPreferences.Read(context.Request);
        var theme = (await source.GetAsync(context, preferences.ThemeId))?.Theme;
        var texts = await source.TextsAsync(context, preferences.Culture);
        var logo = theme is not null && ThemeLogo.TryRead(theme.Logo, out var bytes, out var contentType) ? $"data:{contentType};base64,{Convert.ToBase64String(bytes)}" : null;
        string Color(string name, string fallback) => LoadingScreenMarkup.PaletteColor(theme?.PaletteLight, name) ?? fallback;
        string Encode(string value) => WebUtility.HtmlEncode(value);
        context.Response.Headers.CacheControl = "no-store";
        return Results.Content($$"""
            <!doctype html><html lang="{{Encode(texts.Culture)}}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover">
            <title>{{Encode(options.Value.Pwa.Name ?? texts.Title)}}</title><style>
            body{margin:0;min-height:100dvh;display:grid;place-items:center;font-family:system-ui,sans-serif;background:{{Color("Background", "#ffffff")}};color:{{Color("TextPrimary", "#424242")}};padding:24px;box-sizing:border-box;text-align:center}
            main{max-width:420px}img{width:72px;height:72px;object-fit:contain}h1{font-size:1.3rem;margin:16px 0 8px}p{opacity:.8;line-height:1.5}
            a{display:inline-block;margin-top:12px;padding:12px 28px;border-radius:999px;background:{{Color("Primary", "#594ae2")}};color:{{Color("PrimaryContrastText", "#ffffff")}};text-decoration:none;font-weight:600}
            </style></head><body><main>{{(logo is null ? string.Empty : $"<img src=\"{Encode(logo)}\" alt=\"\">")}}
            <h1>{{Encode(texts.Title)}}</h1><p>{{Encode(texts.Message)}}</p><a href="">{{Encode(texts.Reload)}}</a></main></body></html>
            """, "text/html; charset=utf-8");
    }
}
