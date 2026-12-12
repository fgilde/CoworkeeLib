namespace Coworkee.Ide.Pages;

/// <summary>The app's permissions with group, display name, the permission they need and the demo roles that have them; filtered by role.</summary>
public partial class Permissions
{
    private IReadOnlyList<PermissionRow> _rows = [];
    private IReadOnlyList<string> _roles = [];
    private string? _search;
    private string? _role;

    private IEnumerable<PermissionRow> Visible => _rows
        .Where(r => _role is null || r.Roles.Contains(_role))
        .Where(r => string.IsNullOrWhiteSpace(_search) || r.Name.Contains(_search, StringComparison.OrdinalIgnoreCase)
            || r.DisplayName?.Contains(_search, StringComparison.OrdinalIgnoreCase) == true || r.Group?.Contains(_search, StringComparison.OrdinalIgnoreCase) == true);

    protected override void OnInitialized()
    {
        base.OnInitialized();
        Load();
    }

    private void Load()
    {
        _rows = PermissionScan.Read(Backend.Root, Backend.AppName);
        _roles = [.. _rows.SelectMany(r => r.Roles).Distinct().Order(StringComparer.OrdinalIgnoreCase)];
    }
}
