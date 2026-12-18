using System.Globalization;
using System.Text.Json.Nodes;
using Coworkee.Client.Blazor.Components.Fields;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components.Users;

/// <summary>
/// The inputs of the app's user fields (no built-ins) for the own profile (<see cref="UserFieldEditor.Self"/>) or an administrator
/// (<see cref="UserFieldEditor.Admin"/>). <see cref="Value"/> is the JSON object of the values, a cleared one as null; it works as a MudEx <c>RenderWith</c> editor.
/// The rules of <see cref="UserFieldRules"/> show under the fields and keep the surrounding form from submitting; the server runs them again.
/// </summary>
public partial class UserFieldInputs
{
    private const string DateFormat = "yyyy-MM-dd";

    private JsonObject _values = [];
    private JsonObject _stored = [];
    private string? _shown;
    private bool _validated;
    private EditContext? _context;
    private ValidationMessageStore? _messages;
    private IReadOnlyList<UserFieldProblem> _problems = [];
    private readonly HashSet<string> _touched = new(StringComparer.Ordinal);

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    /// <summary>The app's fields to show, in their order; the caller leaves out built-ins and what the editor may not see.</summary>
    [Parameter] public IReadOnlyList<UserFieldDefinition> Fields { get; set; } = [];

    /// <summary>The values as JSON text (<see cref="UserFieldValues"/>); null without any.</summary>
    [Parameter] public string? Value { get; set; }

    [Parameter] public EventCallback<string?> ValueChanged { get; set; }

    [Parameter] public UserFieldEditor Editor { get; set; } = UserFieldEditor.Admin;

    [Parameter] public bool ReadOnly { get; set; }

    /// <summary>The stored values the rules compare with (values that did not change are not checked); <see cref="Value"/> when it first arrived by default.</summary>
    [Parameter] public string? Stored { get; set; }

    /// <summary>Called when the definitions changed elsewhere (realtime); the page loads them again. Without it nothing is followed.</summary>
    [Parameter] public EventCallback DefinitionsChanged { get; set; }

    [CascadingParameter] private EditContext? EditContext { get; set; }

    protected override void OnParametersSet()
    {
        if (_shown is null || Value != _shown)
        {
            var first = _shown is null;
            _values = UserFieldValues.Parse(Value);
            _shown = Value ?? string.Empty;
            if (first && Stored is null)
            {
                _stored = UserFieldValues.Parse(Value);
            }
        }

        if (Stored is not null)
        {
            _stored = UserFieldValues.Parse(Stored);
        }

        if (!ReferenceEquals(EditContext, _context))
        {
            Detach();
            _context = EditContext;
            if (_context is not null)
            {
                _messages = new ValidationMessageStore(_context);
                _context.OnValidationRequested += Validate;
            }
        }

        _problems = Check();
    }

    public void Dispose() => Detach();

    /// <summary>Checks every field and shows each problem; false when one is left.</summary>
    public bool Validate()
    {
        _validated = true;
        _problems = Check();
        StateHasChanged();
        return _problems.Count == 0;
    }

    private void Validate(object? sender, ValidationRequestedEventArgs e)
    {
        Validate();
        _messages!.Clear();
        foreach (var problem in _problems)
        {
            _messages.Add(new FieldIdentifier(_context!.Model, "Properties"), Message(problem));
        }
    }

    private void Detach()
    {
        if (_context is not null)
        {
            _context.OnValidationRequested -= Validate;
            _messages?.Clear();
        }
    }

    private IReadOnlyList<UserFieldProblem> Check()
    {
        var incoming = new JsonObject();
        foreach (var field in Fields.Where(f => _values.ContainsKey(f.Key)))
        {
            incoming[field.Key] = _values[field.Key]?.DeepClone();
        }

        return UserFieldRules.Check(Fields, incoming, _stored, Editor);
    }

    private async Task SetAsync(UserFieldDefinition field, JsonNode? value)
    {
        _touched.Add(field.Key);
        _values[field.Key] = value;
        _problems = Check();
        _shown = _values.Count == 0 ? null : _values.ToJsonString();
        Value = _shown;
        await ValueChanged.InvokeAsync(_shown);
        if (_context is not null)
        {
            _messages!.Clear();
            _context.NotifyFieldChanged(new FieldIdentifier(_context.Model, "Properties"));
        }
    }

    private string? ErrorOf(string key) =>
        (_validated || _touched.Contains(key)) && _problems.FirstOrDefault(p => p.Key == key) is { } problem ? Message(problem) : null;

    private string Message(UserFieldProblem problem)
    {
        object?[] arguments = [.. problem.Arguments];
        if (arguments.Length > 0 && Fields.FirstOrDefault(f => f.Key == problem.Key) is { } field)
        {
            arguments[0] = UserFieldValues.PlainLabel(L[field.Label]);
        }

        return L[problem.Message, arguments];
    }

    // the text under a switch or check box: the problem, else why a consent stays ticked, else the description
    private string? Hint(UserFieldDefinition field, string? error) =>
        error ?? (field.Type == UserFieldType.Consent && Locked(field) ? L["Required to use the app"] : Description(field));

    private string Label(UserFieldDefinition field) => L[field.Label];

    private string? Description(UserFieldDefinition field) => field.Description is { Length: > 0 } description ? L[description] : null;

    private bool Disabled(UserFieldDefinition field) => ReadOnly || (Editor == UserFieldEditor.Self && field.Profile != UserFieldProfile.Editable);

    // the own profile shows a required field as required: it cannot be cleared there
    private bool Asked(UserFieldDefinition field) => Editor == UserFieldEditor.Self && field.Required;

    // a required consent once accepted in its current version is not withdrawn on the profile
    private bool Locked(UserFieldDefinition field) =>
        field.Required && UserFieldValues.Consent(_stored[field.Key]) is { Accepted: true } consent && consent.Version >= field.Version;

    private string? Text(string key) => _values[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private decimal? Number(string key) => _values[key] is JsonValue value && value.TryGetValue<decimal>(out var number) ? number : null;

    private bool Flag(string key) => _values[key] is JsonValue value && value.TryGetValue<bool>(out var flag) && flag;

    private DateTime? Date(string key) =>
        DateOnly.TryParseExact(Text(key), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date.ToDateTime(TimeOnly.MinValue) : null;

    private bool Accepted(string key) => _values[key] switch
    {
        JsonValue value when value.TryGetValue<bool>(out var flag) => flag,
        var stored => UserFieldValues.Consent(stored)?.Accepted == true,
    };

    private string ConsentStatus(string key) => UserFieldValues.Consent(_values[key]) is { } consent
        ? consent.Accepted ? L["Accepted on {0} (version {1})", consent.At.ToLocalTime().ToString("g", CultureInfo.CurrentCulture), consent.Version] : L["Not accepted"]
        : L["Not accepted"];

    private string LinkText(string label) => UserFieldValues.SplitLink(label).Link ?? L["Show text"];

    private static JsonNode? Node(string? text) => string.IsNullOrWhiteSpace(text) ? null : JsonValue.Create(text);

    // the stored form of what a FieldInput hands back: a date as ISO text, a switch always as a value
    private static JsonNode? Node(UserFieldDefinition field, object? value) => value switch
    {
        null => field.Type == UserFieldType.Boolean ? JsonValue.Create(false) : null,
        decimal number => JsonValue.Create(number),
        bool flag => JsonValue.Create(flag),
        DateOnly date => JsonValue.Create(date.ToString(DateFormat, CultureInfo.InvariantCulture)),
        _ => Node(value.ToString()),
    };

    private object? Shown(UserFieldDefinition field) => field.Type switch
    {
        UserFieldType.Number => Number(field.Key),
        UserFieldType.Date => Date(field.Key),
        UserFieldType.Boolean => Flag(field.Key),
        _ => Text(field.Key),
    };

    private IReadOnlyList<(string Value, string Label)>? Choices(UserFieldDefinition field) =>
        field.Type == UserFieldType.Choice ? [.. field.Choices.Select(c => (c.Value, L[c.Label]))] : null;

    private static FieldInputKind KindOf(UserFieldType type) => type switch
    {
        UserFieldType.MultilineText => FieldInputKind.MultilineText,
        UserFieldType.Number => FieldInputKind.Number,
        UserFieldType.Date => FieldInputKind.Date,
        UserFieldType.Boolean => FieldInputKind.Boolean,
        UserFieldType.Choice => FieldInputKind.Choice,
        UserFieldType.Phone => FieldInputKind.Phone,
        UserFieldType.Email => FieldInputKind.Email,
        UserFieldType.Url => FieldInputKind.Url,
        _ => FieldInputKind.Text,
    };
}
