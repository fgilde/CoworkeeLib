using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Alerts;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>The severity of an alert rule: icon and color always, the word as chip or (compact) as tooltip.</summary>
public partial class AlertSeverityChip
{
    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public AlertSeverity Severity { get; set; }

    /// <summary>Only the icon, the label as tooltip.</summary>
    [Parameter] public bool Compact { get; set; }

    private string Label => Severity switch { AlertSeverity.Critical => L["Critical"], AlertSeverity.Info => L["Info"], _ => L["Warning"] };

    private Color Color => Severity switch { AlertSeverity.Critical => Color.Error, AlertSeverity.Info => Color.Info, _ => Color.Warning };

    private string Icon => Severity switch
    {
        AlertSeverity.Critical => Icons.Material.Outlined.Error,
        AlertSeverity.Info => Icons.Material.Outlined.Info,
        _ => Icons.Material.Outlined.WarningAmber,
    };
}
