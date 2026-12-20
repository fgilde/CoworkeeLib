namespace Coworkee.Client.Blazor.Components.Data;

/// <summary>
/// A component the toolbar of a record page shows (<see cref="RecordToolbarItems"/>: the dynamic entities' record page, and any page of the app that
/// places it), registered in DI by a package (external APIs add their actions this way). The component gets <c>EntitySet</c> and <c>Id</c>.
/// </summary>
public sealed record RecordToolbarItem(Type Component);
