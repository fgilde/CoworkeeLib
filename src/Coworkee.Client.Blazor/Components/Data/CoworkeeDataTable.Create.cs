using System.Web;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.Components.Data;

public partial class CoworkeeDataTable<T>
{
    /// <summary>"?new=1" on the page opens the create dialog once, e.g. from a "New product" command of the palette.</summary>
    public const string CreateParameter = "new";

    internal const int MaxCreateValue = 500;

    [Inject] private Security.PermissionStore Permissions { get; set; } = null!;

    /// <summary>
    /// The create dialog with values, e.g. the assistant's <c>open_create</c> ("show me how to add a drill" opens it with Name = Drill); keys are
    /// properties of <typeparamref name="T"/>. The "New" button calls it with no values when <see cref="OnCreate"/> is not set.
    /// </summary>
    [Parameter] public EventCallback<IReadOnlyDictionary<string, string>> OnCreateWith { get; set; }

    private bool HasCreate => OnCreate.HasDelegate || OnCreateWith.HasDelegate;

    // the writable properties of a row a create dialog may take, by name in any case; never its key
    private static readonly Dictionary<string, string> CreateProperties = typeof(T)
        .GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance)
        .Where(p => p.SetMethod?.IsPublic == true && p.GetIndexParameters().Length == 0 && p.Name != "Id")
        .ToDictionary(p => p.Name, p => p.Name, StringComparer.OrdinalIgnoreCase);

    private async Task<Coworkee.Client.Blazor.Ai.AssistantCreateStatus> OpenCreateAsync(IReadOnlyDictionary<string, string>? values)
    {
        if (!HasCreate || (CreatePermission is not null && !await Permissions.HasAsync(CreatePermission)))
        {
            return Coworkee.Client.Blazor.Ai.AssistantCreateStatus.NoCreate;
        }

        var clean = (values ?? new Dictionary<string, string>())
            .Where(v => CreateProperties.ContainsKey(v.Key) && v.Value.Length <= MaxCreateValue)
            .ToDictionary(v => CreateProperties[v.Key], v => v.Value);
        // not awaited: the dialog stays open until the user saves or cancels, the assistant answers now
        _ = InvokeAsync(() => CreateAsync(clean));
        return OnCreateWith.HasDelegate || values is not { Count: > 0 } ? Coworkee.Client.Blazor.Ai.AssistantCreateStatus.Opened : Coworkee.Client.Blazor.Ai.AssistantCreateStatus.OpenedWithoutValues;
    }

    private async Task CreateFromUrlAsync()
    {
        if (!HasCreate || HttpUtility.ParseQueryString(new Uri(Nav.Uri).Query)[CreateParameter] != "1")
        {
            return;
        }

        Nav.NavigateTo(Nav.GetUriWithQueryParameter(CreateParameter, (string?)null), replace: true);
        if (CreatePermission is null || await Permissions.HasAsync(CreatePermission))
        {
            await CreateAsync();
        }
    }
}
