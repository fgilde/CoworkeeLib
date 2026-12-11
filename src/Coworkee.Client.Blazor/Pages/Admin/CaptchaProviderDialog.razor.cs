using System.Globalization;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Captcha;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Captcha;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// Creates or changes a captcha provider configuration and tests a saved one: the widget comes from the auth server in a frame
/// (/bff/captcha-test), the solved token goes to the API, which verifies it with the stored secret key and answers the provider's verdict.
/// </summary>
public partial class CaptchaProviderDialog : IAsyncDisposable
{
    private string _name = string.Empty;
    private CaptchaProviderType _type = CaptchaProviderType.Turnstile;
    private string _siteKey = string.Empty;
    private string? _secret;
    private bool _secretRemoved;
    private double? _threshold;
    private int? _difficulty;
    private bool _enabled = true;

    private bool _testing;
    private bool _checking;
    private int _attempt;
    private Outcome? _outcome;
    private ElementReference _frame;
    private DotNetObjectReference<CaptchaProviderDialog>? _self;
    private IJSObjectReference? _listener;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private ICaptchaApi Captchas { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IJSRuntime JS { get; set; } = null!;

    [Inject] private NavigationManager Navigation { get; set; } = null!;

    [Inject] private Theming.ThemeService Theme { get; set; } = null!;

    /// <summary>The configuration to change; null creates one.</summary>
    [Parameter] public CaptchaProviderDto? Provider { get; set; }

    /// <summary>Starts the test at once (the list's test button).</summary>
    [Parameter] public bool Test { get; set; }

    /// <summary>Opens the dialog; true when a configuration was saved.</summary>
    public static async Task<bool> ShowAsync(IDialogService dialogs, CoworkeeLocalizer l, CaptchaProviderDto? provider, bool test = false)
    {
        var parameters = new DialogParameters { [nameof(Provider)] = provider, [nameof(Test)] = test };
        var dialog = await dialogs.ShowExAsync<CaptchaProviderDialog>(provider is null ? l["Add captcha provider"] : provider.Name, parameters, EditDialogExtensions.Small());
        return await dialog.Result is { Canceled: false };
    }

    private bool NeedsKeys => CaptchaProviderInfo.For(_type).NeedsKeys;

    // the stored secret applies: nothing typed, not removed, same provider type (a secret belongs to one provider account)
    private bool KeepsSecret => Provider is { HasSecret: true } stored && !_secretRemoved && string.IsNullOrWhiteSpace(_secret) && _type == stored.Type;

    private string SecretHelp => Provider is { HasSecret: true } stored && _type != stored.Type && string.IsNullOrWhiteSpace(_secret)
        ? L["Another provider type needs its own secret key."]
        : KeepsSecret ? L["Stored encrypted; it is never shown again."] : L["From the provider's admin console; stored encrypted and never shown again."];

    // the proof of work takes no keys: the server generates the one it signs with
    private bool CanSave => Changed && !string.IsNullOrWhiteSpace(_name)
        && (!NeedsKeys || (!string.IsNullOrWhiteSpace(_siteKey) && (KeepsSecret || !string.IsNullOrWhiteSpace(_secret))))
        && _difficulty is null or (>= CaptchaSettings.MinDifficulty and <= CaptchaSettings.MaxDifficulty);

    private bool Changed => Provider is not { } stored
        || _name.Trim() != stored.Name || _type != stored.Type || _enabled != stored.Enabled
        || (NeedsKeys && (_siteKey.Trim() != stored.SiteKey || !KeepsSecret))
        || (_type == CaptchaProviderType.ReCaptchaV3 && _threshold != stored.ScoreThreshold)
        || (_type == CaptchaProviderType.ProofOfWork && _difficulty != stored.Difficulty);

    // the test verifies against the stored configuration, so it needs one without unsaved changes
    private bool CanTest => Provider is not null && !Changed;

    private string FrameSource => "/bff/captcha-test?" + string.Join('&', new (string Name, string Value)[]
    {
        ("type", Provider!.Type.ToString()),
        ("siteKey", Provider.SiteKey),
        ("theme", Theme.Mode),
        ("ui-culture", CultureInfo.CurrentUICulture.Name),
        ("origin", new Uri(Navigation.BaseUri).GetLeftPart(UriPartial.Authority)),
        ("attempt", _attempt.ToString(CultureInfo.InvariantCulture)),
        // the proof of work has no site key: the auth server signs a puzzle with the stored configuration's key
        ("provider", Provider.Type == CaptchaProviderType.ProofOfWork ? Provider.Id.ToString() : string.Empty),
    }.Where(p => p.Name != "provider" || p.Value.Length > 0).Select(p => $"{p.Name}={Uri.EscapeDataString(p.Value)}"));

    protected override void OnInitialized()
    {
        if (Provider is { } provider)
        {
            (_name, _type, _siteKey, _threshold, _difficulty, _enabled) = (provider.Name, provider.Type, provider.SiteKey, provider.ScoreThreshold, provider.Difficulty, provider.Enabled);
        }

        _testing = Test && CanTest;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        // the frame stays while the test runs; a new attempt only changes its address
        if (_testing && _listener is null)
        {
            _self = DotNetObjectReference.Create(this);
            var module = await JS.InvokeAsync<IJSObjectReference>("import", "./_content/Coworkee.Client.Blazor/coworkee.js");
            _listener = await module.InvokeAsync<IJSObjectReference>("onCaptchaToken", _frame, _self);
        }
    }

    private void StartTest()
    {
        _attempt++;
        _outcome = null;
        _testing = true;
    }

    /// <summary>A token solved in the frame (null: reCAPTCHA v3 could not get one).</summary>
    [JSInvokable]
    public async Task CaptchaAnswered(string? token)
    {
        if (_checking || Provider is null)
        {
            return;
        }

        if (token is null)
        {
            _outcome = new Outcome("no-token", Severity.Warning, L["The widget got no token"],
                L["Check that the site key is a reCAPTCHA v3 key and allows this domain."]);
            await InvokeAsync(StateHasChanged);
            return;
        }

        _checking = true;
        _outcome = null;
        await InvokeAsync(StateHasChanged);
        try
        {
            _outcome = Describe(await Captchas.TestAsync(Provider.Id, token));
        }
        catch (ApiException exception)
        {
            Snackbar.Add(exception.Message, Severity.Error);
        }
        finally
        {
            _checking = false;
            await InvokeAsync(StateHasChanged);
        }
    }

    private Outcome Describe(CaptchaTestResultDto result) => result switch
    {
        { Succeeded: true } => new Outcome("passed", Severity.Success, L["Passed"], result.Score is { } score
            ? L["The provider accepted the token with the score {0}.", score.ToString("0.0#", CultureInfo.CurrentCulture)]
            : L["The provider accepted the token; sign-ins with this captcha work."]),
        { Failure: CaptchaFailures.Misconfigured } => new Outcome("misconfigured", Severity.Error, L["Misconfigured"],
            L["The provider refuses the configuration: check the secret key and that the site key belongs to it."]),
        { Failure: CaptchaFailures.Unavailable } => new Outcome("unavailable", Severity.Warning, L["Unavailable"],
            L["The provider did not answer within 5 seconds. Try again; while this lasts, sign-ins are refused unless they may pass without the captcha."]),
        _ => new Outcome("rejected", Severity.Error, L["Rejected"], result.Failure switch
        {
            CaptchaFailures.LowScore => L["The score {0} is below the minimum score.", (result.Score ?? 0).ToString("0.0#", CultureInfo.CurrentCulture)],
            CaptchaFailures.WrongAction => L["The token was solved for another action."],
            _ => L["The provider refused the token: it expired, was used before or belongs to another site key."],
        }),
    };

    private async Task SaveAsync()
    {
        var request = new CaptchaProviderRequest(_name.Trim(), _type, _siteKey.Trim(), string.IsNullOrWhiteSpace(_secret) ? null : _secret.Trim(),
            _type == CaptchaProviderType.ReCaptchaV3 ? _threshold : null, _enabled, _type == CaptchaProviderType.ProofOfWork ? _difficulty : null);
        if (await Snackbar.RunAsync(() => Captchas.SaveAsync(Provider?.Id, request), L["Saved"]))
        {
            Dialog.Close(DialogResult.Ok(true));
        }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_listener is not null)
            {
                await _listener.InvokeVoidAsync("dispose");
                await _listener.DisposeAsync();
            }
        }
        catch (JSDisconnectedException)
        {
        }

        _self?.Dispose();
        GC.SuppressFinalize(this);
    }

    private sealed record Outcome(string Kind, Severity Severity, string Title, string Detail);
}
