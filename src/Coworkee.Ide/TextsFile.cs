using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Coworkee.Ide;

/// <summary>
/// A flat translation file ({ "English text": "translation" }) that is saved with as few changes as possible: only the lines of changed keys,
/// new keys before the closing brace; line ends, indentation, escaping, byte order mark and final newline stay as they were.
/// </summary>
public sealed partial class TextsFile
{
    private static readonly UTF8Encoding Utf8 = new(false);
    private readonly string _path;
    private readonly bool _bom;
    private readonly List<KeyValuePair<string, string>> _entries;
    private readonly Dictionary<string, string> _changed = new(StringComparer.Ordinal);
    private string _text;

    private TextsFile(string path, string text, bool bom)
    {
        (_path, _text, _bom) = (path, text, bom);
        using var json = JsonDocument.Parse(text.Length == 0 ? "{}" : text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        _entries = [.. json.RootElement.EnumerateObject().Select(p => new KeyValuePair<string, string>(p.Name, p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString()! : p.Value.GetRawText()))];
    }

    public IReadOnlyList<KeyValuePair<string, string>> Entries => _entries;

    /// <summary>Reads <paramref name="path"/>; a file that does not exist yet reads as empty and is written as "{ }" with the platform's line end.</summary>
    public static TextsFile Read(string path)
    {
        var bytes = File.Exists(path) ? File.ReadAllBytes(path) : [];
        var bom = bytes is [0xEF, 0xBB, 0xBF, ..];
        return new TextsFile(path, Utf8.GetString(bom ? bytes[3..] : bytes), bom);
    }

    public void Set(string key, string value)
    {
        var index = _entries.FindIndex(e => e.Key == key);
        if (index >= 0 && _entries[index].Value == value)
        {
            return;
        }

        if (index >= 0)
        {
            _entries[index] = new(key, value);
        }
        else
        {
            _entries.Add(new(key, value));
        }

        _changed[key] = value;
    }

    public void Save()
    {
        if (_changed.Count == 0 && File.Exists(_path))
        {
            return;
        }

        _text = Patch(_text) ?? Rewrite();
        _changed.Clear();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
        File.WriteAllBytes(_path, [.. _bom ? new byte[] { 0xEF, 0xBB, 0xBF } : [], .. Utf8.GetBytes(_text)]);
    }

    /// <summary>The text with the changed lines replaced and the new keys added; null when the file is not one key per line.</summary>
    private string? Patch(string text)
    {
        var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        var encoder = Escapes(text) ? JavaScriptEncoder.Default : JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
        var pending = new Dictionary<string, string>(_changed, StringComparer.Ordinal);
        var lastEntry = -1;
        string? indent = null;
        for (var i = 0; i < lines.Count; i++)
        {
            if (Entry().Match(lines[i]) is not { Success: true } match)
            {
                continue;
            }

            lastEntry = i;
            indent ??= match.Groups["indent"].Value;
            var key = Decode(match.Groups["key"].Value);
            if (key is not null && pending.Remove(key, out var value))
            {
                lines[i] = match.Groups["indent"].Value + match.Groups["head"].Value + Encode(value, encoder) + match.Groups["tail"].Value;
            }
        }

        // a key whose line was not found (several keys on one line): the file is written anew
        if (pending.Keys.Any(k => _entries.Take(_entries.Count - pending.Count).Any(e => e.Key == k)))
        {
            return null;
        }

        if (pending.Count > 0)
        {
            var close = lines.FindLastIndex(l => l.TrimEnd().EndsWith('}'));
            if (close < 0 || lines[close].Trim() != "}" || (lastEntry < 0 && lines.Take(close).Any(l => l.Trim() is not ("" or "{"))))
            {
                return null;
            }

            if (lastEntry >= 0 && !lines[lastEntry].TrimEnd().EndsWith(','))
            {
                lines[lastEntry] = lines[lastEntry].TrimEnd() + ",";
            }

            var added = _entries.Where(e => pending.ContainsKey(e.Key)).Select(e => $"{indent ?? "  "}{Encode(e.Key, encoder)}: {Encode(e.Value, encoder)}").ToList();
            for (var i = 0; i < added.Count - 1; i++)
            {
                added[i] += ",";
            }

            // "{ }" or "{}" on one line: the brace opens a block of its own
            if (lines[close].Trim() == "}" && lastEntry < 0 && close > 0 && lines[..close].All(l => l.Trim() is "" or "{"))
            {
                lines.RemoveRange(0, close);
                lines.InsertRange(0, ["{", .. added]);
            }
            else
            {
                lines.InsertRange(close, added);
            }
        }

        return string.Join(newline, lines);
    }

    private string Rewrite()
    {
        var newline = _text.Contains("\r\n", StringComparison.Ordinal) || _text.Length == 0 && OperatingSystem.IsWindows() ? "\r\n" : "\n";
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, NewLine = newline, Encoder = Escapes(_text) ? JavaScriptEncoder.Default : JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            foreach (var (key, value) in _entries)
            {
                writer.WriteString(key, value);
            }

            writer.WriteEndObject();
        }

        return Utf8.GetString(stream.ToArray()) + (_text.Length == 0 || _text.EndsWith('\n') ? newline : string.Empty);
    }

    private static string Encode(string value, JavaScriptEncoder encoder) => JsonSerializer.Serialize(value, new JsonSerializerOptions { Encoder = encoder });

    private static string? Decode(string raw)
    {
        try
        {
            return JsonSerializer.Deserialize<string>($"\"{raw}\"");
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // the file writes umlauts as ö escapes: new texts too
    private static bool Escapes(string text) => NonAscii().IsMatch(text);

    [GeneratedRegex("""^(?<indent>\s*)(?<head>"(?<key>(?:[^"\\]|\\.)*)"\s*:\s*)"(?:[^"\\]|\\.)*"(?<tail>\s*,?\s*)$""")]
    private static partial Regex Entry();

    [GeneratedRegex(@"\\u00[89a-fA-F][0-9a-fA-F]|\\u0[1-9a-fA-F][0-9a-fA-F]{2}|\\u[1-9a-fA-F][0-9a-fA-F]{3}")]
    private static partial Regex NonAscii();
}
