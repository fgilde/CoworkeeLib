using Coworkee.Application.Messaging;
using Coworkee.Contracts.Theming;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Microsoft.Extensions.Options;

namespace Coworkee.Theming;

internal sealed class LoadingScreenHandler(IDispatcher dispatcher, IOptionsMonitor<SignInDesign> design, ICurrentUser currentUser) : IHandler<GetLoadingScreen, Result<LoadingScreenDto>>
{
    public async Task<Result<LoadingScreenDto>> HandleAsync(GetLoadingScreen query, CancellationToken cancellationToken)
    {
        var chosen = query.ThemeId is { } id ? await dispatcher.SendAsync(new GetChoosableTheme(id), cancellationToken) : null;
        var theme = chosen is { IsSuccess: true } ? chosen : await dispatcher.SendAsync(new GetCurrentTheme(), cancellationToken);
        // the media of the design the sign-in page shows for this theme (the one it names, else the active one); the default design's own media
        // (the loading screen's field on the page Sign-in) when that design has none
        var current = design.CurrentValue;
        var look = current.For(theme.IsSuccess ? SignInDesign.KeyOf(theme.Value.Options) : null);
        return new LoadingScreenDto(theme.IsSuccess ? theme.Value : null, current.LoadingScreen ?? LoadingScreenBackground.Animated, look.MediaUrl ?? current.MediaUrl,
            currentUser.IsAuthenticated);
    }
}
