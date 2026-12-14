using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Users;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.People;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.JSInterop;
using MudBlazor;
using MudBlazor.Extensions.Components.ObjectEdit;
using MudBlazor.Extensions.Components.ObjectEdit.Options;

namespace Coworkee.Client.Blazor.Pages;

public partial class ProfileDetails
{
    [Inject] private ICoworkeeApi Api { get; set; } = null!;

    [Inject] private UserCards Cards { get; set; } = null!;

    [Inject] private IJSRuntime JS { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IUserFieldApi UserFields { get; set; } = null!;

    [CascadingParameter] private Task<AuthenticationState> AuthenticationState { get; set; } = null!;

    private ProfileDto? _profile;
    private ProfileForm _form = new();
    private ObjectEditMeta<ProfileForm>? _meta;
    private Guid _userId;
    private IReadOnlyList<UserFieldDefinition> _fields = [];
    private bool _busy;

    private string DisplayName => $"{_profile?.FirstName} {_profile?.LastName}".Trim() is { Length: > 0 } name ? name : _profile!.Email;

    protected override async Task OnInitializedAsync()
    {
        var user = (await AuthenticationState).User;
        _userId = ClientUser.From(user).UserId ?? Guid.Empty;
        await Snackbar.RunAsync(async () => _fields = await UserFields.GetAsync());
        Show(await Api.GetMyProfileAsync());
    }

    // an administrator changed the fields: the form shows the new ones and keeps what was typed
    private async Task ReloadFieldsAsync()
    {
        await Snackbar.RunAsync(async () => _fields = await UserFields.GetAsync());
        _meta = _form.ObjectEditMeta(Configure);
    }

    private void Show(ProfileDto profile)
    {
        _profile = profile;
        _form = ProfileForm.From(profile);
        _meta = _form.ObjectEditMeta(Configure);
    }

    private void Configure(ObjectEditMeta<ProfileForm> meta)
    {
        string details = L["Profile details"], address = L["Address"];
        const UserFieldEditor self = UserFieldEditor.Self;
        UserFieldMeta.BuiltIn(meta, p => p.FirstName, BuiltInUserFields.FirstName, L["First name"], _fields, L, self).WithGroup(details).WithAdditionalAttribute("MaxLength", 100);
        UserFieldMeta.BuiltIn(meta, p => p.LastName, BuiltInUserFields.LastName, L["Last name"], _fields, L, self).WithGroup(details).WithAdditionalAttribute("MaxLength", 100);
        UserFieldMeta.BuiltIn(meta, p => p.PhoneNumber, BuiltInUserFields.PhoneNumber, L["Phone"], _fields, L, self).WithGroup(details).WithAdditionalAttribute("MaxLength", 50);
        UserFieldMeta.BuiltIn(meta, p => p.Street, BuiltInUserFields.Street, L["Street"], _fields, L, self).WithGroup(address).WithAdditionalAttribute("MaxLength", 200);
        UserFieldMeta.BuiltIn(meta, p => p.ZipCode, BuiltInUserFields.ZipCode, L["Zip code"], _fields, L, self).WithGroup(address).WithAdditionalAttribute("MaxLength", 20);
        UserFieldMeta.BuiltIn(meta, p => p.City, BuiltInUserFields.City, L["City"], _fields, L, self).WithGroup(address).WithAdditionalAttribute("MaxLength", 100);
        UserFieldMeta.BuiltIn(meta, p => p.Country, BuiltInUserFields.Country, L["Country"], _fields, L, self).WithGroup(address).WithAdditionalAttribute("MaxLength", 100);
        UserFieldMeta.Properties(meta, p => p.Properties, _fields, L, self, readOnly: false);
    }

    private Task SaveAsync(EditContext context) => RunAsync(async () =>
    {
        Show(await Api.UpdateMyProfileAsync(_form.ToRequest()));
        Cards.Forget(_userId);
        Snackbar.Add(L["Profile saved"], Severity.Success);
    });

    private Task UploadAsync(IBrowserFile? file) => file is null ? Task.CompletedTask : RunAsync(async () =>
    {
        var resized = await AvatarPicture.ReadAsync(JS, file);
        if (resized is null)
        {
            Snackbar.Add(L["This file is no picture the browser can show."], Severity.Warning);
            return;
        }

        Show(await Api.SetMyAvatarAsync(resized));
        Cards.Forget(_userId);
        Snackbar.Add(L["Picture saved"], Severity.Success);
    });

    private Task RemoveAsync() => RunAsync(async () =>
    {
        Show(await Api.SetMyAvatarAsync(null));
        Cards.Forget(_userId);
    });

    private async Task RunAsync(Func<Task> action)
    {
        _busy = true;
        try
        {
            await Snackbar.RunAsync(action);
        }
        finally
        {
            _busy = false;
        }
    }
}
