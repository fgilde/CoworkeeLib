using System.Collections.Generic;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Coworkee.VisualStudio.Core
{
    /// <summary>The stdio protocol with <c>coworkee ide</c>: one JSON object per line in both directions.</summary>
    public static class Protocol
    {
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        public static HostMessage Parse(string line)
        {
            try
            {
                using (var document = JsonDocument.Parse(line))
                {
                    var root = document.RootElement;
                    if (root.ValueKind != JsonValueKind.Object)
                    {
                        return new UnknownMessage(line);
                    }

                    if (Text(root, "url") is string url)
                    {
                        return new UrlMessage(url);
                    }

                    if (Text(root, "open") is string path)
                    {
                        return new OpenMessage(path, root.TryGetProperty("line", out var number) && number.ValueKind == JsonValueKind.Number ? number.GetInt32() : (int?)null);
                    }

                    if (Text(root, "notify") is string text)
                    {
                        return new NotifyMessage(text, Text(root, "level") ?? "info");
                    }

                    if (root.TryGetProperty("reloadSolution", out var reload) && reload.ValueKind == JsonValueKind.True)
                    {
                        var files = new List<string>();
                        if (root.TryGetProperty("files", out var list) && list.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var file in list.EnumerateArray())
                            {
                                if (file.ValueKind == JsonValueKind.String)
                                {
                                    files.Add(file.GetString()!);
                                }
                            }
                        }

                        return new ReloadSolutionMessage(files);
                    }

                    if (root.TryGetProperty("version", out _) || root.TryGetProperty("latest", out _))
                    {
                        return new VersionMessage(Text(root, "version"), Text(root, "latest"));
                    }

                    return new UnknownMessage(line);
                }
            }
            catch (JsonException)
            {
                return new UnknownMessage(line);
            }
        }

        public static string Theme(ThemeInfo theme) => JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["theme"] = theme.Dark ? "dark" : "light",
            ["accent"] = theme.Accent,
            ["background"] = theme.Background,
            ["foreground"] = theme.Foreground,
            ["font"] = theme.Font,
            ["fontSize"] = theme.FontSize,
        }, Json);

        /// <summary>Shows a page of the UI (an app-relative path such as <c>/texts</c>).</summary>
        public static string Navigate(string path) => JsonSerializer.Serialize(new Dictionary<string, string> { ["navigate"] = path }, Json);

        /// <summary>
        /// The host's first url opened at a page: <c>http://127.0.0.1:5000/?token=t</c> + <c>/texts?x=1</c> =
        /// <c>http://127.0.0.1:5000/texts?x=1&amp;token=t</c> (the host keeps the page when it turns the token into its cookie).
        /// </summary>
        public static string PageUrl(string url, string path)
        {
            var start = new System.Uri(url);
            var query = start.Query.TrimStart('?');
            var page = path.StartsWith("/", System.StringComparison.Ordinal) ? path : "/" + path;
            var separator = page.Contains("?") ? "&" : "?";
            return start.GetLeftPart(System.UriPartial.Authority) + page + (query.Length == 0 ? string.Empty : separator + query);
        }

        /// <summary>
        /// Whether <paramref name="target"/> is on the host of <paramref name="hostUrl"/>: scheme, host and port parsed, not compared as text
        /// (<c>http://127.0.0.1:5123@evil.example/</c> and <c>http://127.0.0.1:51234</c> start like <c>http://127.0.0.1:5123</c>); no host: false.
        /// </summary>
        public static bool SameOrigin(string target, string? hostUrl) =>
            hostUrl != null
            && System.Uri.TryCreate(target, System.UriKind.Absolute, out var a) && System.Uri.TryCreate(hostUrl, System.UriKind.Absolute, out var b)
            && a.UserInfo.Length == 0
            && string.Equals(a.Scheme, b.Scheme, System.StringComparison.OrdinalIgnoreCase)
            && string.Equals(a.Host, b.Host, System.StringComparison.OrdinalIgnoreCase)
            && a.Port == b.Port;

        private static string? Text(JsonElement root, string name) =>
            root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }
}
