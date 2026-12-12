using Microsoft.AspNetCore.Components;

namespace Coworkee.Ide.Pages;

public partial class Overview
{
    private string? _version;

    [Inject] private IIdeBackend Backend { get; set; } = null!;

    [Inject] private IdeLocalizer L { get; set; } = null!;

    protected override void OnInitialized() => _version = Backend.CoworkeeVersion();
}
