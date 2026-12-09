using Coworkee.Contracts.Captcha;

namespace Coworkee.Widgets.E2E.Tests;

/// <summary>
/// <c>cw._captcha</c> against the providers' real scripts with their public test keys, which always pass: the dialog, the provider's render call
/// and its callback give a token. The error and expired paths stay with the stubs in <see cref="LoaderTests"/> (a test key never fails).
/// reCAPTCHA v3 has no public test key (Google: "create a separate key for testing environments"), so it is not here.
/// Needs the network: without it the tests skip.
/// </summary>
[Trait("Category", "Network")]
public sealed class CaptchaProviderTests(E2EHost fixture)
{
    [Theory]
    // https://developers.cloudflare.com/turnstile/troubleshooting/testing/: always passes, without a click
    [InlineData(CaptchaProviderType.Turnstile, "1x00000000000000000000AA", null)]
    // https://docs.hcaptcha.com/#integration-testing-test-keys: passes with a click on the checkbox
    [InlineData(CaptchaProviderType.HCaptcha, "10000000-ffff-ffff-ffff-000000000001", "#checkbox")]
    // https://developers.google.com/recaptcha/docs/faq#id-like-to-run-automated-tests-with-recaptcha.-what-should-i-do: passes with a click
    [InlineData(CaptchaProviderType.ReCaptchaV2, "6LeIxAcTAAAAAJcZVRqyHh71UMIEGNQ_MXjiZKhI", "#recaptcha-anchor")]
    public async Task The_real_provider_script_gives_a_token(CaptchaProviderType type, string siteKey, string? checkbox)
    {
        fixture.RequireApp();
        var script = CaptchaProviderInfo.For(type).ScriptFor(siteKey, "en");
        using (var probe = new HttpClient { Timeout = TimeSpan.FromSeconds(10) })
        {
            try
            {
                (await probe.GetAsync(script, TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
            {
                Assert.Skip($"{type}'s script is not reachable ({exception.Message})");
            }
        }

        await using var host = await fixture.OpenAsync(fixture.Site("host.html"));
        await host.ReadyAsync();

        var token = host.Page.EvaluateAsync<string?>(
            "([type, siteKey, scriptUrl]) => cw._captcha({ type, siteKey, action: 'widget', scriptUrl }, 'Cancel', 'Security check')",
            new[] { type.ToString(), siteKey, script });
        if (checkbox is not null)
            await host.Page.FrameLocator("[role=dialog] iframe").First.Locator(checkbox).ClickAsync(new() { Timeout = 30_000 });

        var value = await token.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
        value.ShouldNotBeNullOrWhiteSpace();
        TestContext.Current.TestOutputHelper!.WriteLine($"{type}: token {value[..Math.Min(24, value.Length)]}... ({value.Length} characters)");
        host.Errors.ShouldBeEmpty();
    }
}
