using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.SignIn;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Theming;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// The sign-in methods of the sign-in page (system administrators): the password and the sign-in providers with a switch each, in the order of their buttons.
/// The switches edit <see cref="AuthSettings.SignInMethods"/> in <see cref="Settings"/>, which the page's save bar saves (the server refuses a selection without a
/// working method); the order, adding, editing and deleting providers apply at once. The look of the buttons is part of <see cref="Design"/>.
/// </summary>
public partial class SignInMethodsSection
{
    private SignInProvidersDto? _data;
    private string? _error;
    private bool _reordering;

    [Inject] private ISignInProviderApi Providers { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private IJSRuntime JS { get; set; } = null!;

    [Parameter, EditorRequired] public SettingsModel Settings { get; set; } = null!;

    /// <summary>The design of the sign-in page with the look of the provider buttons; null hides the buttons card.</summary>
    [Parameter] public SignInDesign? Design { get; set; }

    /// <summary>After a switch or the button style changed, so the page's save bar follows.</summary>
    [Parameter] public EventCallback Changed { get; set; }

    // the schemes this host can offer, in the order of the buttons
    private IReadOnlyList<string> Available => _data is null ? [] : [.. _data.Providers.Where(Offerable).Select(p => p.Scheme)];

    // the operator's override wins over every stored selection; the host may also fix the selection itself
    private string? FixedMode =>
        _data?.Methods.FixedMode ?? Settings.Definition(AuthSettings.LoginMode)?.FixedValue ?? Settings.Definition(AuthSettings.SignInMethods)?.FixedValue;

    private bool Locked => FixedMode is not null || Settings.Definition(AuthSettings.SignInMethods) is null || !Settings.Editable(AuthSettings.SignInMethods);

    /// <summary>
    /// What the switches show: the edited selection; while nothing is stored (the login mode applies) or the host fixes the mode, what the server resolved.
    /// Empty is every method.
    /// </summary>
    private (bool Password, IReadOnlyList<string> Schemes) Selection
    {
        get
        {
            if (Locked || Settings.Get(AuthSettings.SignInMethods) is not string stored)
            {
                return (_data!.Methods.Password, _data.Methods.Schemes);
            }

            if (string.IsNullOrWhiteSpace(stored))
            {
                return (true, Available);
            }

            var keys = SignInMethodKeys.Parse(stored);
            return (keys.Contains(SignInMethodKeys.Password), [.. Available.Where(a => keys.Contains(a, StringComparer.OrdinalIgnoreCase))]);
        }
    }

    protected override Task OnInitializedAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        try
        {
            _data = await Providers.GetAsync();
            _error = null;
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            // without a list the card says why; a reload that fails keeps the list shown
            if (_data is null)
            {
                _error = exception.Message;
            }
            else
            {
                Snackbar.Add(exception.Message, Severity.Error);
            }
        }
    }

    private int Index(SignInProviderDto provider) => _data!.Providers.Select(p => p.Id).ToList().IndexOf(provider.Id);

    private bool Offerable(SignInProviderDto provider) => _data!.Types.Contains(provider.Type);

    // the label the sign-in page shows: the admin's, the code's, or "Sign in with" and the name
    private string Label(SignInProviderDto provider) => provider.ButtonLabel ?? provider.DefaultButtonLabel ?? L["Sign in with {0}", provider.DisplayName];

    private Task ToggleAsync(string key, bool on)
    {
        var (password, schemes) = Selection;
        var chosen = schemes.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (key == SignInMethodKeys.Password)
        {
            password = on;
        }
        else if (on)
        {
            chosen.Add(key);
        }
        else
        {
            chosen.Remove(key);
        }

        Settings.SetExactly(AuthSettings.SignInMethods, SignInMethodKeys.Format(password, [.. Available.Where(chosen.Contains)], Available));
        return Changed.InvokeAsync();
    }

    private Task DroppedAsync(MudItemDropInfo<SignInProviderDto> drop) => MoveAsync(drop.Item!, drop.IndexInZone);

    // the menu's way to reorder, for the keyboard and screen readers
    private Task MoveAsync(SignInProviderDto provider, int index)
    {
        var order = _data!.Providers.Where(p => p.Id != provider.Id).ToList();
        order.Insert(Math.Clamp(index, 0, order.Count), provider);
        return ReorderAsync(order);
    }

    private async Task ReorderAsync(List<SignInProviderDto> order)
    {
        _data = _data! with { Providers = order };
        _reordering = true;
        try
        {
            await Providers.ReorderAsync([.. order.Select(p => p.Id)]);
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            Snackbar.Add(exception.Message, Severity.Error);
            await LoadAsync();
        }
        finally
        {
            _reordering = false;
        }
    }

    // a new provider cannot take the scheme of another one or "password"; realtime reloads as well, the reload here shows the change at once
    private async Task OpenDialogAsync(SignInProviderDto? provider)
    {
        if (_data is { } data && await SignInProviderDialog.ShowAsync(Dialogs, L, provider, data.Types, data.AuthUrl,
                [.. data.Providers.Select(p => p.Scheme), SignInMethodKeys.Password]))
        {
            await LoadAsync();
        }
    }

    private Task TestAsync(SignInProviderDto provider) => SignInProviderDialog.TestAsync(JS, _data!.AuthUrl!, provider.Scheme).AsTask();

    private async Task DeleteAsync(SignInProviderDto provider)
    {
        if (!await Dialogs.ConfirmAsync(L["Delete sign-in provider"], L["Delete {0}? This cannot be undone.", provider.DisplayName], L["Delete"], L["Cancel"], Icons.Material.Outlined.Delete))
        {
            return;
        }

        try
        {
            await Providers.DeleteAsync(provider.Id);
            await LoadAsync();
        }
        catch (ApiException exception) when (exception.Code == "sign_in.last_method")
        {
            Snackbar.Add(L["{0} is the last way to sign in. Switch the password or another sign-in method on and save, then delete it.", provider.DisplayName], Severity.Warning);
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            Snackbar.Add(exception.Message, Severity.Error);
        }
    }

    private Task SetButtonsAsync(string? value)
    {
        Design!.ProviderButtons = Enum.TryParse<ProviderButtons>(value, out var buttons) ? buttons : null;
        return Changed.InvokeAsync();
    }

    private Task SetButtonColorsAsync(string? value)
    {
        Design!.ProviderButtonColors = Enum.TryParse<ProviderButtonColors>(value, out var colors) ? colors : null;
        return Changed.InvokeAsync();
    }
}
