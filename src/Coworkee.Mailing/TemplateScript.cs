using System.Collections;
using System.Net;
using System.Text.Json;
using Scriban;
using Scriban.Runtime;

namespace Coworkee.Mailing;

/// <summary>
/// The Scriban side of the templates of the library (mails, PDF): a model becomes a script object whose members are named like Scriban's standard
/// renamer does (<c>OldValue</c> is <c>old_value</c>, also for dictionaries and JSON), with strings HTML escaped when asked; templates render with it.
/// </summary>
public static class TemplateScript
{
    /// <summary>The parse errors of <paramref name="text"/>, each prefixed with <paramref name="part"/>; empty when it is a valid template.</summary>
    public static IEnumerable<string> Errors(string part, string? text)
    {
        var template = Template.Parse(text ?? string.Empty);
        return template.HasErrors ? template.Messages.Select(m => $"{part}: {m}") : [];
    }

    /// <summary>Renders <paramref name="text"/> with <paramref name="model"/>; a loop runs at most <paramref name="loopLimit"/> times (Scriban's default 1000).</summary>
    public static async Task<string> RenderAsync(string text, ScriptObject model, string what = "Template", int loopLimit = 1000)
    {
        var template = Template.Parse(text);
        if (template.HasErrors)
        {
            throw new InvalidOperationException($"{what} is invalid: " + string.Join("; ", template.Messages));
        }

        var context = new TemplateContext { MemberRenamer = StandardMemberRenamer.Default, LoopLimit = loopLimit };
        context.PushGlobal(model);
        return await template.RenderAsync(context);
    }

    /// <summary>The model as a script object; strings (and URIs) HTML escaped with <paramref name="escape"/>.</summary>
    public static ScriptObject Model(object model, bool escape)
    {
        if (model is ScriptObject script)
        {
            return script;
        }

        var result = new ScriptObject();
        foreach (var (name, value) in Members(model))
        {
            result[name] = Convert(value, escape);
        }

        return result;
    }

    // dictionaries and JSON objects (models stored as JSON) are named like the properties of an object: OldValue is old_value
    private static IEnumerable<(string Name, object? Value)> Members(object model) => model switch
    {
        JsonElement json => json.EnumerateObject().Select(p => (StandardMemberRenamer.Rename(p.Name), (object?)p.Value)),
        IEnumerable<KeyValuePair<string, object?>> pairs => pairs.Select(p => (StandardMemberRenamer.Rename(p.Key), p.Value)),
        _ => model.GetType().GetProperties().Select(p => (StandardMemberRenamer.Default(p), p.GetValue(model))),
    };

    private static object? Convert(object? value, bool escape) => value switch
    {
        null => null,
        string text => escape ? WebUtility.HtmlEncode(text) : text,
        Uri uri => escape ? WebUtility.HtmlEncode(uri.ToString()) : uri.ToString(),
        _ when value.GetType().IsPrimitive || value is decimal or DateTime or DateTimeOffset or Guid or Enum => value,
        JsonElement json => Convert(json, escape),
        IEnumerable<KeyValuePair<string, object?>> => Model(value, escape),
        IEnumerable items => new ScriptArray(items.Cast<object?>().Select(item => Convert(item, escape))),
        _ => Model(value, escape),
    };

    private static object? Convert(JsonElement json, bool escape) => json.ValueKind switch
    {
        JsonValueKind.Object => Model(json, escape),
        JsonValueKind.Array => new ScriptArray(json.EnumerateArray().Select(item => Convert(item, escape))),
        JsonValueKind.String => Convert(json.GetString(), escape),
        JsonValueKind.Number => json.TryGetInt64(out var number) ? (object)number : json.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null,
    };
}
