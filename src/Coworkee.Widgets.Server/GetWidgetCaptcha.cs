using Coworkee.Account.Captcha;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Widgets;
using Coworkee.Core.Results;

namespace Coworkee.Widgets.Server;

/// <summary>The captcha anonymous widgets show before they send a form (<see cref="WidgetCaptchaFilter"/>), with a fresh puzzle for the proof of work; null when none is chosen.</summary>
[NoPermissionRequired("anonymous widgets need the public site key")]
public sealed record GetWidgetCaptcha : IQuery<Result<WidgetCaptchaDto?>>;

internal sealed class GetWidgetCaptchaHandler(CaptchaVerifier captcha) : IHandler<GetWidgetCaptcha, Result<WidgetCaptchaDto?>>
{
    public async Task<Result<WidgetCaptchaDto?>> HandleAsync(GetWidgetCaptcha query, CancellationToken cancellationToken) =>
        Result<WidgetCaptchaDto?>.Success(await captcha.GetChallengeAsync(CaptchaUse.Widget, cancellationToken) is { } challenge
            ? new WidgetCaptchaDto(challenge.Type, challenge.SiteKey, challenge.Action, challenge.ScriptUrl, challenge.ProofOfWork)
            : null);
}
