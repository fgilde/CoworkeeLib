# Captcha

The password sign-in and the registration of the auth server can ask for a captcha, so bots cannot try passwords or create accounts. System administrators add provider configurations with the keys of their own account. They pick one for the sign-in and one for the registration, or none: for example a Google checkbox for the registration and nothing on the sign-in. The server checks every token with the provider before the password is tried or the account is created.

If you want a captcha without a third party, use the self-hosted [proof of work](#proof-of-work). It runs on the auth server itself and needs no account, no keys and no script from another site.

![The Captcha tab of the sign-in page with the two choices, fail-open, the recovery hint and four providers](../assets/screenshots/captcha-admin-light.webp){ .shot loading=lazy }

## Providers

| Type | Widget | Keys from |
|---|---|---|
| `ReCaptchaV2` | Google reCAPTCHA v2, the *I'm not a robot* checkbox | [Google reCAPTCHA admin console](https://www.google.com/recaptcha/admin), type *Challenge (v2)* |
| `ReCaptchaV3` | Google reCAPTCHA v3: invisible, Google scores the visitor from 0 (a bot) to 1 (a person); a score below *Minimum score* (default 0.5) is refused | the same console, type *Score based (v3)* |
| `Turnstile` | Cloudflare Turnstile | Cloudflare dashboard, *Turnstile* |
| `HCaptcha` | hCaptcha | [hCaptcha dashboard](https://dashboard.hcaptcha.com/), *Sites* |
| `FriendlyCaptcha` | Friendly Captcha (v2 API): the site key, and an API key as secret key | [Friendly Captcha](https://app.friendlycaptcha.com/), application and API key |
| `ProofOfWork` | *Proof of work*, self-hosted: the browser solves a small puzzle, nothing comes from a third party (see [below](#proof-of-work)) | none: the server generates its key |

Every provider but the proof of work gives a *site key* (public: the page shows it to every visitor) and a *secret key* (only for the server, which uses it for the check). Register the domain of the auth server with the provider (`localhost` for development). With reCAPTCHA v3 the action is checked as well: `login` on the sign-in, `register` on the registration, `test` in the admin test.

For development the providers publish test keys that always pass, so the widget works without an account: Turnstile `1x00000000000000000000AA` with the secret `1x0000000000000000000000000000000AA`, hCaptcha `10000000-ffff-ffff-ffff-000000000001` with `0x0000000000000000000000000000000000000000`, and reCAPTCHA v2 `6LeIxAcTAAAAAJcZVRqyHh71UMIEGNQ_MXjiZKhI` with `6LeIxAcTAAAAAGG-vFI1TnRWxMZNFuojJ4WifJWe` (see the providers' testing pages). Google has no such key for v3.

## Proof of work

The self-hosted provider needs no account and no keys and loads nothing from another site. The auth server gives the page a puzzle, and the browser solves it while the visitor types. The solution is the token:

1. The page gets a challenge. It consists of a random salt with an expiry (10 minutes) and the action of the form (`login`, `register`, `widget`, `test`), a number chosen at random between 0 and the *difficulty*, and the SHA-256 of salt and number. The server signs the challenge with HMAC-SHA256 and a key it generates when the configuration is saved. The key is stored encrypted with the other provider secrets and is never shown, not even masked.
2. The browser tries the numbers from 0 up until the hash matches. It does this in a Web Worker, so the page stays responsive. The widget shows *Verifying…* with a spinner and then *Verified* with a check mark, in the page's language and color mode; screen readers announce this status. When the check fails (no worker, or the fresh puzzle could not be fetched), the widget says so at once, as an alert, and tells the visitor to reload the page.
3. The server checks the signature, the expiry, the action and the hash. It accepts each solution once; a used one is refused as `rejected` (the cache entry lives as long as the puzzle). With [Redis](../modules/realtime.md) all instances of the auth server and the API share this entry, so a solution passes only once across all of them, apart from a window of milliseconds while the entry is on its way to Redis. Without Redis every instance keeps its own entries, and a solution passes once per instance.

The scheme is that of [ALTCHA](https://altcha.org/docs/proof-of-work/) (fields `algorithm`, `challenge`, `number`, `salt`, `signature`; the token is their JSON in Base64), but the library has its own small script, without an npm package or a CDN.

**Difficulty** is the highest number the browser may have to try: 200,000 by default, from 1,000 to 10,000,000. On average the browser tries half of them. The default takes about half a second to a second on a mid-range phone and a fraction of that on a desktop.

A bot pays little for this: a native SHA-256 solver does the default puzzle in about 5 to 10 ms per core. A proof of work therefore stops scripts that do not solve it at all and adds a little cost to each attempt, but it does not limit how many attempts a determined bot makes. That is what the [rate limits](rate-limiting.md) do, and they also limit the number of used puzzles the server has to remember. A higher difficulty costs bots more, but also visitors on slow phones. A proof of work does not tell bots apart from people; where that matters, choose a provider with a risk score.

If a page is left open longer than the puzzle lives, it fetches a fresh one before it solves (`?handler=Challenge` of the sign-in and registration pages). The page judges the puzzle's age by the time passed since it arrived. It looks at its own timer and at how far the device clock has moved since then, and goes by whichever says first that the puzzle has expired. It never compares the device clock with the server's expiry, so a wrong clock causes neither extra puzzles nor a blocked form. The page refreshes at most once per submit and then sends the form; the server decides.

If the form is submitted before the puzzle is solved, it waits for the solution and is sent then. Without JavaScript the form is sent without a token, and the server refuses it like a missing captcha.

![The provider dialog for a proof of work: no keys, the difficulty with its default](../assets/screenshots/captcha-pow-dialog-light.webp){ .shot loading=lazy }

![The Captcha tab with the proof of work chosen for the sign-in and the registration; the site key column says Self-hosted](../assets/screenshots/captcha-pow-admin-light.webp){ .shot loading=lazy }

![Sign-in in the Card layout with the solved proof of work, light](../assets/screenshots/captcha-pow-signin-card-light.webp){ .shot loading=lazy }

![Sign-in in the Split layout with the solved proof of work, dark](../assets/screenshots/captcha-pow-signin-split-dark.webp){ .shot loading=lazy }

![Sign-in in the Poster layout while the browser solves the puzzle, German](../assets/screenshots/captcha-pow-verifying-poster-light-de.webp){ .shot loading=lazy }

**In tests** `ProofOfWorkSolver` (`Coworkee.Testing`) solves a puzzle the way the browser does. Give the configuration a small difficulty there (`Difficulty: 2_000`):

```csharp
// sign-in page: the puzzle is in data-challenge, the answer goes into pow-captcha-response
var html = await browser.GetStringAsync("/Account/Login");
var challenge = JsonSerializer.Deserialize<ProofOfWorkChallenge>(WebUtility.HtmlDecode(
    Regex.Match(html, "data-challenge=\"([^\"]+)\"").Groups[1].Value))!;
fields["pow-captcha-response"] = ProofOfWorkSolver.Solve(challenge);

// web components: GET /api/v1/widgets/captcha answers the puzzle in proofOfWork
var captcha = await anonymous.GetFromJsonAsync<WidgetCaptchaDto>("/api/v1/widgets/captcha");
request.Headers.Add(WidgetCaptchaDto.Header, ProofOfWorkSolver.Solve(captcha!.ProofOfWork!));
```

## On the page Sign-in

*Administration > Identity > Sign-in*, tab *Captcha* (system administrators with `Settings.Manage`; other tenants do not see it):

- **Where a captcha is asked**: *Captcha on the sign-in* and *Captcha on the registration*, each *None* or one of the providers, and *Captcha on web components* for the forms of [anonymous web components](#on-web-components). A disabled provider shows *(Off)*. If the provider of a stored choice is gone, the choice shows *Deleted provider*, so you see why sign-ins are refused. You save the choices and the switch *Let forms pass while the captcha cannot be checked* with the save bar, like every other setting of the page.
- **Providers**: a list with name, provider, site key and status (*Enabled* or *Off*, and *Sign-in*, *Registration* or *Web components* where it is chosen). *Add provider* or a click on a row opens the dialog, and the test button opens it with the test running. *Delete* asks first. It is refused while the sign-in, the registration (globally or in a tenant) or the web components use the provider: choose another one there, save, then delete it.

The dialog asks for a name of your own, the provider type, the site key and the secret key, for reCAPTCHA v3 also the minimum score, and whether the provider is enabled (when it is off, the forms that use it show no captcha). For the proof of work it asks for no keys, only the *Difficulty* (empty: the default).

The secret key works like the other secrets of the admin pages. Once stored it is shown masked and never comes back from the server. *Replace* lets you enter a new one; after the remove button you have to enter a new one before the next save. If you change the provider type, you have to enter a secret key for the new type.

**Test** shows the widget as visitors see it, in the admin's language and color mode. Once it is solved, the server verifies the token with the stored secret key and the dialog shows the provider's verdict:

| Result | Meaning |
|---|---|
| *Passed* | the provider accepted the token (with the score for reCAPTCHA v3) |
| *Rejected* | the token was refused: expired, used before, from another site key, a score below the minimum, another action |
| *Misconfigured* | the provider refuses the configuration: wrong secret key, or a site key that does not belong to it |
| *Unavailable* | the provider did not answer within 5 seconds or not as expected |

The test checks the stored configuration, so save changes first. It shows the real result: here, *Let forms pass* does not turn an outage into a pass.

For the proof of work the frame shows a puzzle for the action `test`, signed with the key of the stored configuration (`provider=<id>` instead of a site key). The browser solves it and the server checks it like any token.

![The test of a proof of work: solved in the frame, the result Passed, dark](../assets/screenshots/captcha-pow-test-dark.webp){ .shot loading=lazy }

![The provider dialog with the Turnstile widget solved and the result Passed, dark](../assets/screenshots/captcha-test-dark.webp){ .shot loading=lazy }

![The result Misconfigured for a wrong secret key](../assets/screenshots/captcha-test-misconfigured-light.webp){ .shot loading=lazy }

The widget of the test comes from the auth server, not from the app. The dialog frames `/bff/captcha-test?type=&siteKey=&theme=&origin=`, which redirects the frame to the auth server's `/Account/CaptchaTest`. That page renders the widget with only the public site key and posts each solved token to the framing page (`postMessage` to `origin`), which passes it on to `POST /api/v1/captcha/providers/{id}/test`. The app's own content security policy therefore never needs a provider's origins.

Like the [preview](sign-in-pages.md#on-the-page-sign-in), the page only responds when it is loaded in a frame (`Sec-Fetch-Dest: iframe`), and only the origins of registered clients may frame it. Any other `origin` gets 404, so the tokens go nowhere else, and the dialog only listens to its own frame. A browser that sends no `Sec-Fetch-Dest` (Safari before 16.4) shows an empty frame; run the test in a current browser then.

Changes by other administrators show at once: when a provider or a choice is saved, the tab reloads, unless it holds unsaved changes.

## On the sign-in and registration pages

The widget sits above *Sign in* in the password form and above *Create account* on the last step of the registration. It works in all seven layouts, in light and dark mode (*system* follows the device) and on phones (the fixed 300 px widgets scale to narrow screens). It uses the page's language: `hl` for reCAPTCHA and hCaptcha, `data-language` for Turnstile, `lang` for Friendly Captcha.

reCAPTCHA v3 shows no widget: the page asks Google for the token when the form is sent. The proof of work shows a box with its state instead of a widget: *Verifying…*, *Verified*, or *The security check failed.* when the browser cannot solve it (reload the page to try again).

![Sign-in in the Card layout with the Turnstile widget, light](../assets/screenshots/captcha-signin-card-light.webp){ .shot loading=lazy }

![Sign-in in the Split layout with the reCAPTCHA checkbox, dark](../assets/screenshots/captcha-signin-split-dark.webp){ .shot loading=lazy }

![Sign-in in the Slide layout with the solved Turnstile widget, dark](../assets/screenshots/captcha-signin-slide-dark.webp){ .shot loading=lazy }

![The registration's last step with hCaptcha, dark](../assets/screenshots/captcha-register-dark.webp){ .shot loading=lazy }

![Sign-in on a phone, Split layout, dark](../assets/screenshots/captcha-phone-dark.webp){ .shot loading=lazy }

The form is not sent while a widget is unsolved; *Solve the security check first.* shows under the widget until then. That way the files chosen on the documents step of the registration are not lost (a widget clears itself when its token expires after two to five minutes). When reCAPTCHA v3 cannot get a token (blocked script, network), the form is sent without one and the server responds with its message.

**What the server checks.** The sign-in checks the captcha first, before the user is looked up. Known and unknown addresses therefore get the same answer, and without a solved captcha no password is tried and no failed attempt is counted. The registration checks it before it validates the input, scans the documents or creates the account.

Every refusal goes to the [security log](../modules/auditing.md#security-log) with the reason `CaptchaFailed` and the failure (`missing-token`, `rejected`, `low-score`, `wrong-action`, `unavailable`, `misconfigured`), but never the token. The visitor reads *Complete the security check and try again.* or, when the provider cannot check it, *The security check is not available right now. Try again later.*

**Own views.** The widget is the partial `Pages/_Captcha.cshtml` (model `CaptchaChallenge`, CSS class `.captcha`, for the proof of work `.pow-captcha` with `data-state`). If your auth host replaces `Pages/Account/Login.cshtml` or `Register.cshtml` with its own view, render the partial inside the form, as the library's views do, before a provider is chosen. Without it, every password sign-in or registration there is refused because the token is missing:

```cshtml
@if (Model.Captcha is { } captcha)
{
  <partial name="_Captcha" model="captcha" />
}
```

For the proof of work a replaced page model also needs the handler `Challenge`, which the partial's `data-refresh` points to. `OnGetChallengeAsync` returns a fresh puzzle as JSON with `Cache-Control: no-store` (see the library's `LoginModel` and `RegisterModel`; `CaptchaVerifier.GetChallengeAsync` creates the puzzle). Without the handler, a page left open longer than the puzzle lives gets a 404 on refresh and the box shows the failed state.

```csharp
public async Task<IActionResult> OnGetChallengeAsync()
{
    if ((await captcha.GetChallengeAsync(CaptchaUse.SignIn, HttpContext.RequestAborted))?.ProofOfWork is not { } challenge)
    {
        return NotFound();
    }

    Response.Headers.CacheControl = "no-store";
    return new JsonResult(challenge);
}
```

**When no captcha is asked for.** There is no captcha for sign-ins with passkeys and [sign-in providers](sign-in-providers.md) (Keycloak, Google, Microsoft, ...), nor for completing a sign-up with a sign-in provider. The provider has already verified the person, and this path cannot be forged.

## On web components

[Anonymous web components](../web/web-components.md#anonymous-use) on other sites can ask for a captcha before they send a form. The choice *Captcha on web components* (setting `Captcha.Widgets`, global only, off by default) picks the provider. An endpoint opened with `AllowWidgetAnonymous(captcha: true)` then expects the token in the header `X-Captcha-Token` and otherwise responds with `400`, the code `captcha_failed` and the `failure`.

The component gets the token with `CaptchaTokenAsync()`: the provider's widget opens in a dialog over the page, in the component's language and color mode (reCAPTCHA v3 shows none). A token is good for one request. With the proof of work the dialog shows the progress and the check mark and closes by itself. `cw.js` solves the puzzle in a worker it creates from a blob; on a site whose policy forbids that (`worker-src`), it solves it on the page in small slices.

The site check runs first, so a refused site never costs a provider call. Callers with a key or a sign-in skip the site check but not the captcha.

Register the domains of the sites with the provider as well, and remember that the providers are external services; the captcha stays optional. For the proof of work you need neither a domain registered with a provider nor an origin in the site's policy.

![A web component's dialog with the solved proof of work on a foreign site](../assets/screenshots/captcha-pow-widget-light.webp){ .shot loading=lazy }

## When the provider cannot check

Sometimes the provider cannot check a captcha:

- It does not answer within 5 seconds.
- It answers with rate limiting (429), a server error or something unexpected.
- It refuses the configuration (*Misconfigured*, logged as error: its error codes blame the secret, the API key or the site key).
- The chosen configuration cannot be found or read.

In all these cases sign-ins, registrations and the forms of anonymous web components are refused by default (fail closed). The switch **Let forms pass while the captcha cannot be checked** (`Captcha.FailOpen`) lets them pass instead. The security log then records the pass with `Succeeded` true, the reason `CaptchaFailed` and `failOpen: true`. While the switch is on, bots get through like everyone else whenever the provider is down or the keys are wrong, so turn it on only to bridge an outage.

Refused tokens stay refused either way, and so does every other client error of the provider (a 400 for a malformed or overlong token). A bot cannot pick a token that makes the check count as an outage.

The proof of work has no such outages, because the auth server checks it itself. Only a configuration without its key (a damaged setting) counts as *Misconfigured*.

A saved change (the switch, another provider, *None*) reaches the auth server at once with Redis, and within a minute without Redis (see [Settings](../modules/settings.md#settings)).

**Recovery switch.** A broken captcha can keep everybody from signing in, and then nobody can change the settings either. In that case set the configuration value `Coworkee:Captcha:Disabled` to `true` on the auth server (environment variable `Coworkee__Captcha__Disabled=true`) and restart it. Until you remove the value, every captcha is off, the pages show no widget and the policy names no provider. The auth server logs a warning for every check it skips this way.

## Settings

| Setting | Scopes | Meaning |
|---|---|---|
| `Captcha.SignIn` | Global, Tenant | the provider configuration (its id) of the password sign-in; empty: none |
| `Captcha.Registration` | Global, Tenant | the provider configuration of the registration; empty: none |
| `Captcha.Widgets` | Global | the provider configuration of the forms of anonymous web components; empty: none |
| `Captcha.FailOpen` | Global | `false` (default) refuses while the provider cannot check; `true` lets them pass |
| `Captcha.Providers` | Global | the provider configurations, encrypted with the settings' data protector as one secret setting; the generic settings API only tells that it *is set*, and only the captcha API changes it |

The settings group *Captcha* belongs to the page *Sign-in*, so the generic settings pages leave it out.

**Tenants.** A tenant's own choice applies wherever the page knows the tenant. If a tenant leaves the value empty, it inherits the global choice (an empty value never switches the captcha off). The sign-in page runs before anyone is signed in and knows no tenant, so it always uses the global choice. The registration creates accounts in the system tenant and uses the system tenant's own choice, otherwise the global one. To have different captchas per tenant on the same sign-in page, the page would need a hint about the tenant, which it does not have today (for example a host name per tenant).

## Content security policy

The auth server's pages allow only their own scripts. A page that shows a widget adds the origins of that one provider (script, frame, connect and style sources as its documentation lists them). Pages without a captcha, and every page while the captcha is off, name no provider at all. The proof of work adds no origin, because its worker `/auth-assets/pow-worker.js` comes from the auth server, which `script-src 'self'` covers. The app's own policy stays as it is, since the admin test runs on the auth server.

## API

These endpoints are for system administrators of the system tenant with `Settings.Manage`. Other tenants get `403`. They are never offered to the assistant or MCP, since the requests contain keys.

| Endpoint | |
|---|---|
| `GET /api/v1/captcha/providers` | the configurations: id, name, type, site key, `hasSecret`, score threshold, enabled, difficulty; never the secret key |
| `POST /api/v1/captcha/providers` | creates one (`CaptchaProviderRequest`: name, type, site key, secret key, score threshold, enabled, `difficulty` for the proof of work, which takes no keys); returns its id |
| `PUT /api/v1/captcha/providers/{id}` | changes one; an empty secret key keeps the stored one (not when the type changes); a proof of work keeps its generated key |
| `DELETE /api/v1/captcha/providers/{id}` | `409` while a choice (global or a tenant's, also *Captcha on web components*) uses it |
| `POST /api/v1/captcha/providers/{id}/test` | verifies a solved token (`{ "token": "..." }`) and returns `succeeded`, `failure` and `score` |
