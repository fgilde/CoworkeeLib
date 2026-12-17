using System.Globalization;
using System.Linq.Expressions;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components.Users;

/// <summary>A country picker over <see cref="CountryList"/>: flag and translated name, the value is the alpha-2 code. Works as a MudEx <c>RenderWith</c> editor.</summary>
public partial class CountryField
{
    [Parameter] public string? Value { get; set; }

    [Parameter] public EventCallback<string?> ValueChanged { get; set; }

    [Parameter] public Expression<Func<string>>? For { get; set; }

    [Parameter] public string? Label { get; set; }

    [Parameter] public string? HelperText { get; set; }

    [Parameter] public bool Disabled { get; set; }

    [Parameter] public bool ReadOnly { get; set; }

    [Parameter] public bool Required { get; set; }

    [Parameter] public bool Error { get; set; }

    [Parameter] public string? ErrorText { get; set; }

    [Parameter] public Variant Variant { get; set; } = Variant.Text;

    [Parameter] public Margin Margin { get; set; } = Margin.None;

    private static string Name(string? code) => code is null ? string.Empty : UserFieldValues.CountryName(code, CultureInfo.CurrentUICulture);

    private static Task<IEnumerable<string>> SearchAsync(string? text, CancellationToken cancellationToken) => Task.FromResult<IEnumerable<string>>(
    [
        .. CountryList.Codes
            .Where(c => string.IsNullOrWhiteSpace(text) || c.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase)
                || Name(c).Contains(text.Trim(), StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(Name, StringComparer.Create(CultureInfo.CurrentUICulture, true)),
    ]);
}
