using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.SignIn;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using MudBlazor.Extensions;
using F = Coworkee.Contracts.Configuration.ExternalProviderFields;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// Adds a sign-in provider (a gallery of the types, then the fields of the chosen one) or changes one: the callback URL to register at the provider, its
/// credentials and the test on the auth server. Secrets are never read back: a stored one shows masked and an empty field keeps it. A provider from code
/// only changes its button label here.
/// </summary>
public partial class SignInProviderDialog
{
    private const string Mask = "••••";

    private readonly Dictionary<string, string?> _values = [];
    private readonly HashSet<string> _shown = [];
    private ExternalProviderType? _type;
    private string _scheme = string.Empty;
    private string _prefilled = string.Empty;
    private string? _name;
    private string? _label;
    private bool _trustEmail;
    private SignInProviderRequest? _initial;
    private Dictionary<string, string[]> _errors = [];
    private string? _problem;
    private bool _saving;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private ISignInProviderApi Providers { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IJSRuntime JS { get; set; } = null!;

    /// <summary>The provider to change; null adds one.</summary>
    [Parameter] public SignInProviderDto? Provider { get; set; }

    /// <summary>The types the auth server can add; the others need the package Coworkee.Auth.OAuth.</summary>
    [Parameter] public IReadOnlyList<ExternalProviderType> Types { get; set; } = [];

    /// <summary>The auth server's public address, for the callback URL and the test; null shows neither.</summary>
    [Parameter] public string? AuthUrl { get; set; }

    /// <summary>The schemes a new provider cannot have: those of the other providers and "password".</summary>
    [Parameter] public IReadOnlyList<string> TakenSchemes { get; set; } = [];

    /// <summary>Opens the dialog; true once the provider was saved.</summary>
    public static async Task<bool> ShowAsync(IDialogService dialogs, CoworkeeLocalizer l, SignInProviderDto? provider, IReadOnlyList<ExternalProviderType> types,
        string? authUrl, IReadOnlyList<string> takenSchemes)
    {
        var parameters = new DialogParameters
        {
            [nameof(Provider)] = provider, [nameof(Types)] = types, [nameof(AuthUrl)] = authUrl, [nameof(TakenSchemes)] = takenSchemes,
        };
        var dialog = await dialogs.ShowExAsync<SignInProviderDialog>(provider is null ? l["Add sign-in provider"] : provider.DisplayName, parameters, EditDialogExtensions.Small());
        return await dialog.Result is { Canceled: false };
    }

    /// <summary>The auth server's test page: it signs in with the provider in a popup and shows what it sent, without touching the admin's session.</summary>
    internal static ValueTask TestAsync(IJSRuntime js, string authUrl, string scheme) =>
        js.InvokeVoidAsync("open", $"{authUrl}/Account/TestProvider?scheme={Uri.EscapeDataString(scheme)}", "_blank", "popup,noopener,width=520,height=720");

    private ExternalProviderBrand Brand => ExternalProviderBrands.For(_type!.Value);

    private bool FromCode => Provider?.Source == SignInProviderSource.Code;

    private IEnumerable<ExternalProviderField> Fields => Brand.Fields.Where(f => f.Name != F.TrustEmail);

    private bool HasTrustEmail => Brand.Fields.Any(f => f.Name == F.TrustEmail);

    // the generic OpenID Connect provider last: the named ones are what most look for
    private static IEnumerable<ExternalProviderBrand> Gallery => ExternalProviderBrands.All.OrderBy(b => b.Type == ExternalProviderType.OpenIdConnect);

    private string Scheme => _scheme.Trim().ToLowerInvariant();

    private string? SchemeProblem => Provider is not null ? null
        : TakenSchemes.Contains(Scheme, StringComparer.OrdinalIgnoreCase) ? L["Another sign-in method uses this scheme."]
        : !SignInMethodKeys.IsNewScheme(Scheme) ? L["Lower case letters, digits and hyphens, starting with a letter; 2 to 50 characters."]
        : null;

    private string? SchemeError => SchemeProblem ?? Error(nameof(SignInProviderRequest.Scheme));

    // the field validates itself on every input and would drop Error otherwise: it asks for the same message
    private Func<string, string?> SchemeValidation => _ => SchemeError;

    /// <summary>The secret field a saved provider needs again: the server sends a stored secret only where it was entered for (its type, addresses and client).</summary>
    private ExternalProviderField? SecretAgain
    {
        get
        {
            if (Provider is not { Source: SignInProviderSource.Ui } stored || _type is null)
            {
                return null;
            }

            var r = Request();
            return (r.Type, r.Authority, r.Domain, r.ClientId, r.TenantId, r.TeamId, r.KeyId)
                   == (stored.Type, stored.Authority, stored.Domain, stored.ClientId, stored.TenantId, stored.TeamId, stored.KeyId)
                ? null
                : Fields.FirstOrDefault(f => f.Secret && Value(f.Name) is null && (f.Required || stored.HasSecret));
        }
    }

    private bool Changed => FromCode ? Blank(_label) != Provider!.ButtonLabel
        : _initial is null || (Request() is var now && (now with { Scopes = null } != _initial with { Scopes = null } || !now.Scopes!.SequenceEqual(_initial.Scopes!)));

    // the server checks all of it again; this only keeps the button off while it would refuse
    private bool CanSave => !_saving && _type is not null && Changed
        && (FromCode || (SchemeProblem is null && SecretAgain is null && Fields.Where(f => f.Required && (!f.Secret || Provider is null)).All(f => Value(f.Name) is not null)));

    // only for a scheme that can be saved: another one would send the admin to register an address that never works
    private string? Callback => AuthUrl is null || SchemeProblem is not null ? null : $"{AuthUrl}/signin-{Scheme}";

    protected override void OnInitialized()
    {
        if (Provider is not { } provider)
        {
            return;
        }

        (_type, _scheme, _label, _trustEmail) = (provider.Type, provider.Scheme, provider.ButtonLabel, provider.TrustEmail);
        // the server stores the brand's name when none is given: shown as the placeholder, so the name keeps following the brand
        _name = FromCode || provider.DisplayName != Brand.Name ? provider.DisplayName : null;
        _values[F.Authority] = provider.Authority;
        _values[F.ClientId] = provider.ClientId;
        _values[F.TenantId] = provider.TenantId;
        _values[F.Domain] = provider.Domain;
        _values[F.TeamId] = provider.TeamId;
        _values[F.KeyId] = provider.KeyId;
        _values[F.Scopes] = string.Join(' ', provider.Scopes);
        _initial = Request();
    }

    private void Choose(ExternalProviderType type)
    {
        // a scheme the admin typed stays; the one prefilled for the previous type follows the new one
        if (_scheme == _prefilled)
        {
            _scheme = _prefilled = type.ToString().ToLowerInvariant();
        }

        _type = type;
    }

    private string? Value(string field) => Brand.Fields.Any(f => f.Name == field) && _values.GetValueOrDefault(field) is { } value && !string.IsNullOrWhiteSpace(value)
        ? value.Trim()
        : null;

    private void Set(string field, string? value)
    {
        _values[field] = value;
        _errors.Remove(field);
    }

    private void SetScheme(string? value)
    {
        _scheme = value ?? string.Empty;
        _errors.Remove(nameof(SignInProviderRequest.Scheme));
    }

    private void SetName(string? value)
    {
        _name = value;
        _errors.Remove(nameof(SignInProviderRequest.DisplayName));
    }

    private void SetLabel(string? value)
    {
        _label = value;
        _errors.Remove(nameof(SignInProviderRequest.ButtonLabel));
    }

    private void ToggleShown(string field)
    {
        if (!_shown.Remove(field))
        {
            _shown.Add(field);
        }
    }

    // the brand's name is the default: sent as none, so it keeps following the brand
    private SignInProviderRequest Request() => new(
        Scheme, _type!.Value, Blank(_name) is { } name && name != Brand.Name ? name : null, Blank(_label), Provider?.IconUrl, Value(F.Authority), Value(F.ClientId),
        Value(F.ClientSecret), Value(F.TenantId), Value(F.Domain), Value(F.TeamId), Value(F.KeyId), Value(F.PrivateKey),
        Value(F.Scopes)?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [], HasTrustEmail && _trustEmail);

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // the messages arrive translated (ProblemTextHandler)
    private string? Error(string field) => _errors.TryGetValue(field, out var messages) ? string.Join(" ", messages) : null;

    private string Label(string field) => field switch
    {
        F.Authority => L["Issuer address"],
        F.ClientId => L["Client ID"],
        F.ClientSecret => L["Client secret"],
        F.TenantId => L["Directory (tenant) ID"],
        F.Domain => L["Domain"],
        F.TeamId => L["Team ID"],
        F.KeyId => L["Key ID"],
        F.PrivateKey => L["Private key"],
        F.Scopes => L["Scopes"],
        _ => field,
    };

    private string? Help(ExternalProviderField field)
    {
        if (FromCode)
        {
            return L["Set in the code or configuration of the app"];
        }

        if (field.Secret)
        {
            return SecretAgain == field ? null
                : Provider is { HasSecret: true } ? L["Stored encrypted; leave it empty to keep the stored one."]
                : L["Stored encrypted; it is never shown again."];
        }

        return field.Name switch
        {
            F.Authority => _type == ExternalProviderType.Keycloak ? L["The address of the realm, e.g. https://keycloak.example.com/realms/main."]
                : L["The address the provider publishes its OpenID Connect metadata under, e.g. https://login.example.com."],
            F.TenantId => L["From the overview of the app registration."],
            F.Domain => L["The Auth0 domain of the application, e.g. example.eu.auth0.com."],
            F.PrivateKey => L["The content of the .p8 file."],
            F.Scopes => L["Separated by spaces; empty asks for openid, profile and email."],
            _ => null,
        };
    }

    private string? FieldError(ExternalProviderField field) =>
        Error(field.Name) ?? (SecretAgain != field ? null
            : field.Name == F.PrivateKey ? L["Enter the private key again: the provider's address or client changed."]
            : L["Enter the client secret again: the provider's address or client changed."]);

    private Task TestAsync() => TestAsync(JS, AuthUrl!, Provider!.Scheme).AsTask();

    private async Task SaveAsync()
    {
        _saving = true;
        _errors = [];
        _problem = null;
        try
        {
            if (FromCode)
            {
                await Providers.SetLabelAsync(Provider!.Id, Blank(_label));
            }
            else if (Provider is { } stored)
            {
                await Providers.UpdateAsync(stored.Id, Request());
            }
            else
            {
                await Providers.CreateAsync(Request());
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

    // the server's messages go onto the fields they name (Provider.ClientId, ClientId), the rest above the buttons
    private void Show(ApiException exception)
    {
        if (exception.Code == "sign_in.provider_exists")
        {
            _errors[nameof(SignInProviderRequest.Scheme)] = [L["Another sign-in method uses this scheme."]];
            return;
        }

        if (exception.Errors is not { Count: > 0 } errors)
        {
            _problem = exception.Title ?? exception.Message;
            return;
        }

        var shown = Fields.Select(f => f.Name).Append(nameof(SignInProviderRequest.Scheme)).Append(nameof(SignInProviderRequest.DisplayName))
            .Append(nameof(SignInProviderRequest.ButtonLabel)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rest = new List<string>();
        foreach (var (key, messages) in errors)
        {
            var field = key.Split('.')[^1];
            if (shown.TryGetValue(field, out var name))
            {
                _errors[name] = messages;
            }
            else
            {
                rest.AddRange(messages);
            }
        }

        _problem = rest.Count > 0 ? string.Join(" ", rest) : null;
    }
}
