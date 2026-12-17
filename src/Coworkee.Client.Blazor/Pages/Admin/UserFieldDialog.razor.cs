using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// Adds a user field (type, key, the values of the type) or changes one. A built-in or a field of the code changes only in <see cref="Overridable"/>;
/// each value changed here shows a dot. The server checks again and its messages go onto the inputs they name.
/// </summary>
public partial class UserFieldDialog
{
    /// <summary>What an administrator may change of a built-in or code field: the server's UserFieldMerge.Overridable.</summary>
    public static readonly IReadOnlyList<string> Overridable =
    [
        nameof(UserFieldDefinition.Label), nameof(UserFieldDefinition.Description), nameof(UserFieldDefinition.Order), nameof(UserFieldDefinition.Required),
        nameof(UserFieldDefinition.Registration), nameof(UserFieldDefinition.Step), nameof(UserFieldDefinition.Profile), nameof(UserFieldDefinition.AdminColumn),
        nameof(UserFieldDefinition.Claim), nameof(UserFieldDefinition.AskExistingUsers),
    ];

    private UserFieldType _type = UserFieldType.Text;
    private string? _label;
    private string _key = string.Empty;
    private string? _description;
    private int? _maxLength;
    private decimal? _min;
    private decimal? _max;
    private List<Choice> _choices = [new()];
    private string? _link;
    private int _version = 1;
    private UserFieldRegistration _registration = UserFieldRegistration.Hidden;
    private UserFieldStep _step = UserFieldStep.Profile;
    private UserFieldProfile _profile = UserFieldProfile.Editable;
    private bool _required;
    private bool _askExistingUsers = true;
    private bool _adminColumn;
    private string? _claim;
    private Dictionary<string, string[]> _errors = [];
    private string? _problem;
    private bool _saving;
    private bool _keyTyped;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private IUserFieldApi Api { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    /// <summary>The field to change; null adds one.</summary>
    [Parameter] public UserFieldAdminDto? Field { get; set; }

    /// <summary>The keys a new field cannot have: those of the other fields, deleted ones included.</summary>
    [Parameter] public IReadOnlyList<string> TakenKeys { get; set; } = [];

    /// <summary>Opens the dialog; true once the field was saved.</summary>
    public static async Task<bool> ShowAsync(IDialogService dialogs, CoworkeeLocalizer l, UserFieldAdminDto? field, IReadOnlyList<string> takenKeys)
    {
        var parameters = new DialogParameters { [nameof(Field)] = field, [nameof(TakenKeys)] = takenKeys };
        var title = field is null ? l["Add user field"] : l["Edit {0}", l[UserFieldValues.PlainLabel(field.Field.Label)]];
        var dialog = await dialogs.ShowExAsync<UserFieldDialog>(title, parameters, EditDialogExtensions.Small());
        return await dialog.Result is { Canceled: false };
    }

    protected override void OnInitialized()
    {
        if (Field?.Field is not { } field)
        {
            return;
        }

        (_type, _label, _key, _description, _maxLength, _min, _max) = (field.Type, field.Label, field.Key, field.Description, field.MaxLength, field.Min, field.Max);
        _choices = [.. field.Choices.Select(c => new Choice { Value = c.Value, Label = c.Label })];
        (_link, _version, _registration, _step, _profile) = (field.Link, field.Version, field.Registration, field.Step, field.Profile);
        (_required, _adminColumn, _claim, _askExistingUsers) = (field.Required, field.AdminColumn, field.Claim, field.AskExistingUsers);
    }

    private bool FromCode => Field is { Field.Source: not UserFieldSource.Ui };

    private bool IsText => _type is UserFieldType.Text or UserFieldType.MultilineText or UserFieldType.Phone or UserFieldType.Email or UserFieldType.Url;

    private string? KeyProblem => Field is not null ? null
        : !UserFieldRules.IsValidKey(_key) ? L["The key is camelCase: a lower-case letter, then 1 to 49 letters or digits."]
        : TakenKeys.Contains(_key, StringComparer.OrdinalIgnoreCase) ? L["This key is already used by another user field."]
        : null;

    // the key shows its problem once something was typed; save waits for a valid one either way
    private string? KeyError => (_key.Length > 0 ? KeyProblem : null) ?? Error(nameof(UserFieldRequest.Key));

    private Func<string, string?> KeyValidation => _ => KeyError;

    private bool CanSave => !_saving && !string.IsNullOrWhiteSpace(_label) && KeyProblem is null;

    private RenderFragment Changed(string property) => builder =>
    {
        if (Field?.Overridden.Contains(property) == true)
        {
            builder.OpenElement(0, "span");
            builder.AddAttribute(1, "class", "cw-field-changed");
            builder.AddAttribute(2, "title", L["Changed here"]);
            builder.AddAttribute(3, "data-changed", property);
            builder.CloseElement();
        }
    };

    // a new field's key follows the label until the administrator types an own one
    private void SetLabel(string? label)
    {
        _label = label;
        if (Field is null && !_keyTyped)
        {
            _key = KeyFrom(label);
            _errors.Remove(nameof(UserFieldRequest.Key));
        }
    }

    /// <summary>The camelCase key of a label: words of letters and digits (accents dropped), the first in lower case; empty when no valid key comes out.</summary>
    public static string KeyFrom(string? label)
    {
        var decomposed = UserFieldValues.PlainLabel(label ?? string.Empty).Replace("ß", "ss", StringComparison.Ordinal).Normalize(NormalizationForm.FormD);
        var words = Regex.Matches(new string([.. decomposed.Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)]), "[A-Za-z0-9]+").Select(m => m.Value).ToList();
        var key = string.Concat(words.Select((w, i) => (i == 0 ? char.ToLowerInvariant(w[0]) : char.ToUpperInvariant(w[0])) + w[1..].ToLowerInvariant()));
        key = key.TrimStart(['0', '1', '2', '3', '4', '5', '6', '7', '8', '9']);
        key = key.Length > 50 ? key[..50] : key;
        return UserFieldRules.IsValidKey(key) ? key : string.Empty;
    }

    private void SetKey(string? key)
    {
        _keyTyped = true;
        _key = key?.Trim() ?? string.Empty;
        _errors.Remove(nameof(UserFieldRequest.Key));
    }

    private string? Error(string field) => _errors.TryGetValue(field, out var messages) ? string.Join(" ", messages) : null;

    private UserFieldRequest Request() => new(
        _key, _label?.Trim() ?? string.Empty, _type, Blank(_description), Field?.Field.Order, _required,
        IsText ? _maxLength : null,
        _type == UserFieldType.Number ? _min : null,
        _type == UserFieldType.Number ? _max : null,
        _type == UserFieldType.Choice ? [.. _choices.Where(c => !string.IsNullOrWhiteSpace(c.Value)).Select(c => new UserFieldChoice(c.Value!.Trim(), Blank(c.Label) ?? c.Value!.Trim()))] : null,
        _registration, _step, _profile, _adminColumn, Blank(_claim),
        _type == UserFieldType.Consent ? Blank(_link) : null,
        _type == UserFieldType.Consent ? _version : 1,
        _type != UserFieldType.Consent || _askExistingUsers);

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private async Task SaveAsync()
    {
        _saving = true;
        _errors = [];
        _problem = null;
        try
        {
            if (Field is { } stored)
            {
                await Api.UpdateAsync(stored.Field.Key, Request());
            }
            else
            {
                await Api.CreateAsync(Request());
            }

            Snackbar.Add(L["Saved"], Severity.Success);
            Dialog.Close(DialogResult.Ok(true));
        }
        catch (ApiException exception)
        {
            Show(exception);
        }
        catch (HttpRequestException)
        {
            _problem = L["The server cannot be reached."];
        }
        finally
        {
            _saving = false;
        }
    }

    // the server's messages go onto the inputs they name (Field.Label, Label), the rest above the buttons
    private void Show(ApiException exception)
    {
        if (exception.Code == "user_fields.key_taken")
        {
            _errors[nameof(UserFieldRequest.Key)] = [L["This key is already used by another user field."]];
            return;
        }

        if (exception.Errors is not { Count: > 0 } errors)
        {
            _problem = exception.Title ?? exception.Message;
            return;
        }

        string[] shown =
        [
            nameof(UserFieldRequest.Key), nameof(UserFieldRequest.Label), nameof(UserFieldRequest.Description), nameof(UserFieldRequest.MaxLength),
            nameof(UserFieldRequest.Min), nameof(UserFieldRequest.Choices), nameof(UserFieldRequest.Link), nameof(UserFieldRequest.Claim),
        ];
        var rest = new List<string>();
        foreach (var (key, messages) in errors)
        {
            var name = shown.FirstOrDefault(s => string.Equals(s, key.Split('.')[^1].Split('[')[0], StringComparison.OrdinalIgnoreCase));
            if (name is not null)
            {
                _errors[name] = [.. messages.Select(m => L[m])];
            }
            else
            {
                rest.AddRange(messages.Select(m => L[m]));
            }
        }

        _problem = rest.Count > 0 ? string.Join(" ", rest) : null;
    }

    /// <summary>A line of the choices while it is edited.</summary>
    private sealed class Choice
    {
        public string? Value { get; set; }

        public string? Label { get; set; }
    }
}
