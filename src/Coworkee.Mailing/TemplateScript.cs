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

    /// <summary>The objects a model goes into at most, one inside the other: deeper ones are left out (null).</summary>
    public const int MaxDepth = 8;

    /// <summary>
    /// The model as a script object; strings (and URIs) HTML escaped with <paramref name="escape"/>. An object that refers back to one it is inside
    /// (an entity with its navigations: a move, its customer, the customer's moves) is there with its plain values only (texts, numbers, dates; its
    /// objects and lists null), and an object deeper than <see cref="MaxDepth"/> is null: a model of any graph ends.
    /// </summary>
    public static ScriptObject Model(object model, bool escape) => Model(model, escape, new HashSet<object>(ReferenceEqualityComparer.Instance), 0);

    private static ScriptObject Model(object model, bool escape, HashSet<object> path, int depth)
    {
        if (model is ScriptObject script)
        {
            return script;
        }

        var result = new ScriptObject();
        // an object met again inside itself is already on the path: it stays there until the outer one is done
        var entered = model is not JsonElement && path.Add(model);

        foreach (var (name, value) in Members(model))
        {
            result[name] = Convert(value, escape, path, depth + 1);
        }

        if (entered)
        {
            path.Remove(model);
        }

        return result;
    }

    // dictionaries and JSON objects (models stored as JSON) are named like the properties of an object: OldValue is old_value
    private static IEnumerable<(string Name, object? Value)> Members(object model) => model switch
    {
        JsonElement json => json.EnumerateObject().Select(p => (StandardMemberRenamer.Rename(p.Name), (object?)p.Value)),
        IEnumerable<KeyValuePair<string, object?>> pairs => pairs.Select(p => (StandardMemberRenamer.Rename(p.Key), p.Value)),
        // what the object has itself: no static members (DateOnly.MinValue is a DateOnly with a MinValue, without end), no indexers
        _ => model.GetType().GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance).Where(p => p.GetIndexParameters().Length == 0)
            .Select(p => (StandardMemberRenamer.Default(p), p.GetValue(model))),
    };

    private static object? Convert(object? value, bool escape, HashSet<object> path, int depth) => value switch
    {
        null => null,
        string text => escape ? WebUtility.HtmlEncode(text) : text,
        Uri uri => escape ? WebUtility.HtmlEncode(uri.ToString()) : uri.ToString(),
        _ when value.GetType().IsPrimitive || value is decimal or DateTime or DateTimeOffset or DateOnly or TimeOnly or Guid or Enum => value,
        JsonElement json => Convert(json, escape, path, depth),
        _ when depth > MaxDepth => null,
        // the way back: its plain values, nothing deeper
        _ when path.Contains(value) => value is IEnumerable and not IEnumerable<KeyValuePair<string, object?>> ? null : Model(value, escape, path, MaxDepth),
        IEnumerable<KeyValuePair<string, object?>> => Model(value, escape, path, depth),
        IEnumerable items => Items(items, escape, path, depth),
        _ => Model(value, escape, path, depth),
    };

    private static ScriptArray Items(IEnumerable items, bool escape, HashSet<object> path, int depth)
    {
        var entered = path.Add(items);
        var array = new ScriptArray(items.Cast<object?>().Select(item => Convert(item, escape, path, depth + 1)));
        if (entered)
        {
            path.Remove(items);
        }

        return array;
    }

    private static object? Convert(JsonElement json, bool escape, HashSet<object> path, int depth) => json.ValueKind switch
    {
        // a JSON text has no cycle: as deep as it is
        JsonValueKind.Object => Model(json, escape, path, 0),
        JsonValueKind.Array => new ScriptArray(json.EnumerateArray().Select(item => Convert(item, escape, path, 0))),
        JsonValueKind.String => Convert(json.GetString(), escape, path, depth),
        JsonValueKind.Number => json.TryGetInt64(out var number) ? (object)number : json.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null,
    };
}
