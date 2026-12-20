using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.DynamicEntities.Components.Admin;

/// <summary>The published versions of a schema, newest first, each with what it changed against the one before.</summary>
public partial class VersionList
{
    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter, EditorRequired] public IReadOnlyList<DynamicSchemaVersionDto> Versions { get; set; } = [];

    [Parameter] public int Current { get; set; }
}
