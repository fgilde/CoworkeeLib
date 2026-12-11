namespace Coworkee.Client.Blazor.Components;

/// <summary>
/// A library page that tells the layout only after a load whether it shows without layout (<see cref="LayoutState.SetBare"/>), e.g. a CMS page. When
/// the app starts on it, <see cref="CoworkeeLayout"/> shows only the page until then: the app bar and navigation of a page without layout never start
/// (nor their loads, which need a sign-in a visitor of a public page does not have). Reached later in the app, the chrome stays until the page decides.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class LayoutAfterLoadAttribute : Attribute;
