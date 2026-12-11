using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Theming;
using Coworkee.Contracts.Widgets;
using Coworkee.Core.Results;
using Coworkee.Localization.Features.Languages;
using Coworkee.Localization.Features.Texts;
using Coworkee.Theming;

namespace Coworkee.Widgets.Server;

/// <summary>The theme (a built-in one by name, else the current one), the texts of <paramref name="Culture"/> and the languages switched on, in one call.</summary>
[NoPermissionRequired("theme, texts and languages are public; anonymous widgets boot with them")]
public sealed record GetWidgetBoot(string? Culture, string? Theme) : IQuery<Result<WidgetBootDto>>;

internal sealed class GetWidgetBootHandler(IDispatcher dispatcher) : IHandler<GetWidgetBoot, Result<WidgetBootDto>>
{
    // the modes of the loader's data-theme; anything else names a theme
    private static readonly string[] Modes = ["light", "dark", "auto", "app"];

    public async Task<Result<WidgetBootDto>> HandleAsync(GetWidgetBoot query, CancellationToken cancellationToken)
    {
        ThemeDto? theme = null;
        if (query.Theme is { Length: > 0 } name && !Modes.Contains(name, StringComparer.OrdinalIgnoreCase)
            && await dispatcher.SendAsync(new GetBuiltInThemes(), cancellationToken) is { IsSuccess: true } builtIn)
        {
            theme = builtIn.Value.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        if (theme is null && await dispatcher.SendAsync(new GetCurrentTheme(), cancellationToken) is { IsSuccess: true } current)
        {
            theme = current.Value;
        }

        var texts = await dispatcher.SendAsync(new GetTextsQuery(string.IsNullOrWhiteSpace(query.Culture) ? "en" : query.Culture), cancellationToken);
        // the languages cw-language-switch offers: the ones switched on, as the app's own language menu (GET localization/languages)
        var languages = await dispatcher.SendAsync(new GetLanguagesQuery(), cancellationToken);
        return new WidgetBootDto(theme, texts.IsSuccess ? texts.Value.Texts : new Dictionary<string, string>(), languages.IsSuccess ? languages.Value : []);
    }
}
