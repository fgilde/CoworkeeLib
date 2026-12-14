using System.Net.Http.Headers;
using System.Security.Claims;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Yarp.ReverseProxy.Transforms;

namespace Coworkee.Bff;

public static class BffExtensions
{
    private const string LoginHintItem = "login_hint";
    private const string PromptItem = "coworkee:prompt";
    private const string MaxAgeItem = "coworkee:max_age";

    private const string CsrfHeader = "X-CSRF";

    /// <summary>The developer portal's "as me" preview frame, served on this origin (see <c>MapCoworkeeBff</c>).</summary>
    internal const string WidgetsFramePath = "/bff/widgets/frame";

    // the API docs: the API decides who may read them (signed in with the permission, or everyone); a visitor it refuses for want of a sign-in signs in
    private static readonly string[] ApiDocsPaths = ["/api-docs", "/swagger", "/scalar", "/redoc"];

    private const string SessionCache = "coworkee:bff:sessions";

    public static WebApplicationBuilder AddCoworkeeBff(this WebApplicationBuilder builder)
    {
        var options = builder.Configuration.GetSection(BffOptions.Section).Get<BffOptions>() ?? new BffOptions();
        builder.Services.Configure<BffOptions>(builder.Configuration.GetSection(BffOptions.Section));
        // token links pass through the forwarder: their secret stays out of logs and traces
        Coworkee.Core.Diagnostics.SecretPaths.AddSecretPathRedaction(builder.Services);
        if (options.FrameAncestors.Count > 0)
        {
            // antiforgery would forbid every frame; MapCoworkeeBff allows the listed origins instead
            builder.Services.Configure<Microsoft.AspNetCore.Antiforgery.AntiforgeryOptions>(o => o.SuppressXFrameOptionsHeader = true);
        }

        builder.Services.AddHttpClient(nameof(TokenRefresher));
        builder.Services.AddScoped<TokenRefresher>();
        builder.Services.AddMemoryCache();
        builder.Services.AddSingleton<LoadingScreenSource>();
        builder.Services.AddSingleton<NavigationFrameSources>();
        builder.Services.AddHttpClient(LoadingScreenSource.Client, client =>
            {
                client.BaseAddress = Uri.TryCreate(options.ApiAddress.TrimEnd('/') + "/", UriKind.Absolute, out var api) ? api : null;
                client.Timeout = LoadingScreenSource.Timeout;
            })
            .AddServiceDiscovery();
        builder.Services.AddServiceDiscovery();
        builder.Services.AddHttpForwarderWithServiceDiscovery();

        builder.Services.AddAuthentication(auth =>
            {
                auth.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                auth.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
            })
            .AddCookie(cookie =>
            {
                if (options.CookieName is { Length: > 0 } name)
                {
                    cookie.Cookie.Name = name;
                }

                cookie.Cookie.SameSite = SameSiteMode.Strict;
                cookie.Cookie.HttpOnly = true;
                cookie.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                cookie.EventsType = typeof(TokenRefresher);
                cookie.Events.OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                };
            })
            .AddOpenIdConnect(oidc =>
            {
                oidc.Authority = options.Authority;
                oidc.ClientId = options.ClientId;
                oidc.ClientSecret = options.ClientSecret;
                oidc.ResponseType = OpenIdConnectResponseType.Code;

                // the code comes back as a plain redirect: a form_post answer needs an inline auto-submit script that the
                // auth server's content security policy refuses; PKCE protects the code
                oidc.ResponseMode = OpenIdConnectResponseMode.Query;
                oidc.UsePkce = true;
                oidc.Events.OnRedirectToIdentityProvider = context =>
                {
                    // e.g. right after setup: the sign-in form starts with the administrator's address
                    if (context.Properties.Items.TryGetValue(LoginHintItem, out var hint) && !string.IsNullOrWhiteSpace(hint))
                    {
                        context.ProtocolMessage.LoginHint = hint;
                    }

                    // a step-up (the environment view): the identity provider asks for the password again
                    if (context.Properties.Items.TryGetValue(PromptItem, out var prompt))
                    {
                        context.ProtocolMessage.Prompt = prompt;
                    }

                    if (context.Properties.Items.TryGetValue(MaxAgeItem, out var maxAge))
                    {
                        context.ProtocolMessage.MaxAge = maxAge;
                    }

                    // the theme this browser used last (remembered for the loading screen): the sign-in page shows the sign-in design it names
                    if (LoadingScreenPreferences.Read(context.Request).ThemeId is { } theme)
                    {
                        context.ProtocolMessage.SetParameter(Contracts.Theming.SignInDesign.ThemeParameter, theme.ToString());
                    }

                    return Task.CompletedTask;
                };
                oidc.SaveTokens = true;
                oidc.MapInboundClaims = false;
                oidc.GetClaimsFromUserInfoEndpoint = false;
                oidc.RequireHttpsMetadata = !options.Authority.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
                oidc.TokenValidationParameters.NameClaimType = "name";
                oidc.TokenValidationParameters.RoleClaimType = "role";
                oidc.Scope.Clear();
                foreach (var scope in new[] { "openid", "profile", "email", "roles", "offline_access" }.Concat(options.Scopes))
                {
                    oidc.Scope.Add(scope);
                }

                if (options.AuthorizationEndpoint is not null)
                {
                    oidc.Configuration = new OpenIdConnectConfiguration
                    {
                        AuthorizationEndpoint = options.AuthorizationEndpoint,
                        TokenEndpoint = options.Authority.TrimEnd('/') + "/connect/token",
                        EndSessionEndpoint = options.Authority.TrimEnd('/') + "/connect/endsession",
                    };
                }
            });
        AddSessionStore(builder);
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationPolicyProvider, ClientPolicyProvider>();
        return builder;
    }

    // the tokens stay on the server: a cookie carrying them grows past 8 KB, and browsers send it to every localhost port (Keycloak answers 431)
    private static void AddSessionStore(WebApplicationBuilder builder)
    {
        var redis = builder.Configuration.GetConnectionString("redis");
        builder.Services.AddKeyedSingleton<IDistributedCache>(SessionCache, (_, _) => redis is { Length: > 0 }
            ? new RedisCache(Options.Create(new RedisCacheOptions { ConfigurationOptions = Reconnecting(redis) }))
            : new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())));
        builder.Services.AddOptions<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme)
            .Configure<IServiceProvider>((cookie, services) => cookie.SessionStore = new CacheTicketStore(services.GetRequiredKeyedService<IDistributedCache>(SessionCache)));
        if (redis is { Length: > 0 })
        {
            // every instance and every restart reads the session cookie with the same keys
            var connection = new Lazy<StackExchange.Redis.IConnectionMultiplexer>(() => StackExchange.Redis.ConnectionMultiplexer.Connect(Reconnecting(redis)));
            builder.Services.AddDataProtection().SetApplicationName("Coworkee.Bff")
                .PersistKeysToStackExchangeRedis(() => connection.Value.GetDatabase(), "coworkee:bff:data-protection");
        }
    }

    private static StackExchange.Redis.ConfigurationOptions Reconnecting(string redis)
    {
        var options = StackExchange.Redis.ConfigurationOptions.Parse(redis);
        options.AbortOnConnectFail = false;
        return options;
    }

    private static bool HasApiKey(HttpRequest request) =>
        request.Headers[ApiKeyDefaults.Header].ToString().Trim().Length > 0
        || request.Headers.Authorization.ToString() is var authorization
            && (authorization.StartsWith("Bearer " + ApiKeyDefaults.Prefix, StringComparison.Ordinal) || authorization.StartsWith("Bearer " + ApiKeyDefaults.PublishablePrefix, StringComparison.Ordinal));

    /// <summary>
    /// The items of a sign-in: the login hint, and for a step-up <c>prompt=login</c> and a <c>max_age</c> of 0 to 86400 seconds;
    /// anything else is dropped (a <c>prompt=none</c> would end in an error page instead of a sign-in).
    /// </summary>
    private static Dictionary<string, string?> LoginItems(string? loginHint, string? prompt, string? maxAge)
    {
        var items = new Dictionary<string, string?>();
        if (loginHint is { Length: > 0 and <= 256 })
        {
            items[LoginHintItem] = loginHint;
        }

        if (prompt == "login")
        {
            items[PromptItem] = prompt;
        }

        if (int.TryParse(maxAge, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var seconds) && seconds <= 86400)
        {
            items[MaxAgeItem] = seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return items;
    }

    // Url.IsLocalUrl's rules for a path, stricter on backslashes: browsers read "/\host" and "/<tab>/host" as another site
    private static bool IsLocalPath([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] string? url) =>
        url is { Length: > 0 } && url[0] == '/' && (url.Length == 1 || url[1] != '/') && !url.Any(c => c == '\\' || char.IsControl(c));

    /// <summary>The auth server's preview of <paramref name="page"/> (register, forgot, external, else the sign-in) with the design and a light or dark mode.</summary>
    internal static string SignInPreviewTarget(string design, string? page, string? mode)
    {
        var (path, state) = page switch
        {
            "register" => ("/Account/Preview/Register", null),
            "forgot" => ("/Account/Preview/ForgotPassword", null),
            "external" => ("/Account/Preview", "external"),
            _ => ("/Account/Preview", (string?)null),
        };
        var query = new Dictionary<string, string?> { ["design"] = design };
        if (state is not null)
        {
            query["state"] = state;
        }

        if (mode is "light" or "dark")
        {
            query["mode"] = mode;
        }

        return path + QueryString.Create(query);
    }

    // "Log in as" and back switch the sign-in of the auth server, which then sends the browser through /bff/login, so this session follows
    private static IResult ToAuthServer(BffOptions options, HttpContext context, string page, string? returnUrl, params KeyValuePair<string, string?>[] parameters)
    {
        if (returnUrl is not null && !IsLocalPath(returnUrl))
        {
            return Results.BadRequest();
        }

        var login = UriHelper.BuildAbsolute(context.Request.Scheme, context.Request.Host, context.Request.PathBase, "/bff/login", QueryString.Create("returnUrl", returnUrl ?? "/"));
        return Results.Redirect(options.Authority.TrimEnd('/') + page + QueryString.Create([.. parameters, new("returnUrl", login)]));
    }

    private static async Task<IResult> LogoutAsync(HttpContext context)
    {
        await context.SignOutAsync(OpenIdConnectDefaults.AuthenticationScheme, new AuthenticationProperties { RedirectUri = "/" });
        await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        var redirect = context.Response.Headers.Location.ToString();
        context.Response.Headers.Location = default;
        context.Response.StatusCode = StatusCodes.Status200OK;
        return Results.Ok(new BffLogoutDto(redirect.Length > 0 ? redirect : "/"));
    }

    /// <summary>The policy that lets the configured origins frame the pages, null when there are none.</summary>
    internal static string? FrameAncestors(BffOptions options)
    {
        var origins = options.FrameAncestors.Select(o => Uri.TryCreate(o, UriKind.Absolute, out var uri) ? uri.GetLeftPart(UriPartial.Authority) : null).OfType<string>().Distinct().ToList();
        return origins.Count == 0 ? null : $"frame-ancestors 'self' {string.Join(' ', origins)}";
    }

    public static WebApplication MapCoworkeeBff(this WebApplication app)
    {
        var options = app.Configuration.GetSection(BffOptions.Section).Get<BffOptions>() ?? new BffOptions();
        // UseCoworkeeSecurityHeaders puts frame-ancestors into its policy; a second policy would only narrow it
        if (FrameAncestors(options) is { } ancestors && !((IApplicationBuilder)app).Properties.ContainsKey(SecurityHeaders.Marker))
        {
            app.Use((context, next) =>
            {
                context.Response.OnStarting(() =>
                {
                    var headers = context.Response.Headers;
                    if (SecurityHeaders.WithFrameAncestors(headers.ContentSecurityPolicy.ToString(), ancestors) is { } framed)
                    {
                        headers.ContentSecurityPolicy = framed;
                    }
                    else
                    {
                        headers.Append("Content-Security-Policy", ancestors);
                    }

                    return Task.CompletedTask;
                });
                return next(context);
            });
        }

        // the session cookie is the credential here: no other origin may read answers sent with it, whatever CORS headers the API forwards
        app.Use((context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                foreach (var header in context.Response.Headers.Keys.Where(k => k.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase)).ToList())
                {
                    context.Response.Headers.Remove(header);
                }

                return Task.CompletedTask;
            });
            return next(context);
        });

        // the forwarders below send the session's token along: through the API's own ones (API, OData, OpenAPI, docs) a cookie alone changes
        // nothing. The configured ones (Bff:ForwardedPrefixes, e.g. /hubs, /admin/jobs) serve clients that cannot send the header (SignalR's
        // negotiation, the Hangfire dashboard); the session cookie's SameSite=Strict keeps other sites out of them
        string[] guarded = ["/api", "/odata", "/openapi", .. ApiDocsPaths];
        var forwarded = guarded.Concat(options.ForwardedPrefixes).Select(p => p.TrimEnd('/')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        app.Use(async (context, next) =>
        {
            var unsafeMethod = !HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method) && !HttpMethods.IsOptions(context.Request.Method);
            var guardedPath = guarded.Any(p => context.Request.Path.StartsWithSegments(p));
            if (unsafeMethod
                && (guardedPath || context.Request.Path.StartsWithSegments("/bff/logout"))
                && context.Request.Headers[CsrfHeader] != "1"
                // a call with its own API key does not act with the session: the forwarder leaves its token out
                && !(HasApiKey(context.Request) && guardedPath)
                && !options.CsrfExemptPaths.Any(p => context.Request.Path.Equals(p, StringComparison.OrdinalIgnoreCase)))
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            await next(context);
        });
        // the "as me" frame page (below) only inside a frame of this origin's own pages: opened by another site top level or as a popup, its widgets
        // would call this origin with the session cookie and the CSRF header. The Fetch Metadata headers are the browser's; no script sets them
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.Equals(WidgetsFramePath, StringComparison.OrdinalIgnoreCase)
                && !(context.Request.Headers["Sec-Fetch-Dest"] == "iframe" && context.Request.Headers["Sec-Fetch-Site"] == "same-origin"))
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            await next(context);
        });
        app.UseAuthentication();
        app.UseAuthorization();

        app.MapGet("/bff/login", (string? returnUrl, string? loginHint, string? prompt, string? max_age) => Results.Challenge(
            new AuthenticationProperties(LoginItems(loginHint, prompt, max_age)) { RedirectUri = IsLocalPath(returnUrl) ? returnUrl : "/" },
            [OpenIdConnectDefaults.AuthenticationScheme]));
        app.MapPost("/bff/logout", (Delegate)LogoutAsync);
        app.MapGet("/bff/impersonate", (HttpContext context, string? ticket, string? returnUrl) => ticket is { Length: > 0 }
            ? ToAuthServer(options, context, "/Account/Impersonate", returnUrl, KeyValuePair.Create("ticket", (string?)ticket))
            : Results.BadRequest());
        app.MapGet("/bff/stop-impersonation", (HttpContext context, string? returnUrl) => ToAuthServer(options, context, "/Account/StopImpersonation", returnUrl));
        // the Themes page's preview frame: the auth server renders its sign-in page with the unsaved design (only inside a frame of a client's origin)
        app.MapGet("/bff/sign-in-preview", (string? design, string? page, string? mode) => design is { Length: > 0 }
            ? Results.Redirect(options.Authority.TrimEnd('/') + SignInPreviewTarget(design, page, mode))
            : Results.BadRequest());
        // the captcha test of the sign-in page's admin section frames the provider's widget on the auth server (only inside a frame of a client's origin)
        app.MapGet("/bff/captcha-test", (HttpContext context) => Results.Redirect(options.Authority.TrimEnd('/') + "/Account/CaptchaTest" + context.Request.QueryString));
        app.MapGet(LoadingScreenLogo.Path, LoadingScreenLogo.ServeAsync);
        app.MapGet(LoadingScreenScript.Path, LoadingScreenScript.Serve);
        Pwa.PwaEndpoints.Map(app);
        var launcher = app.Configuration["Coworkee:AirWorks:Launcher"] is { Length: > 0 } configured ? configured : null;
        app.MapGet("/bff/user", (ClaimsPrincipal user) => user.Identity?.IsAuthenticated == true
            ? new BffUserDto(
                true,
                user.FindFirstValue("name"),
                user.FindFirstValue("email"),
                Guid.TryParse(user.FindFirstValue("sub"), out var id) ? id : null,
                Guid.TryParse(user.FindFirstValue("tenant"), out var tenant) ? tenant : null,
                user.FindAll("role").Select(c => c.Value).ToArray(),
                // the account pages refuse someone signed in as another user
                user.HasClaim(c => c.Type == ImpersonationClaims.Impersonator) ? null : options.Authority.TrimEnd('/') + "/Account/Manage",
                user.FindFirstValue("system_tenant") is { } system ? system == "true" : null,
                options.WebAppUrl is { Length: > 0 } web ? web.TrimEnd('/') : null,
                launcher,
                Guid.TryParse(user.FindFirstValue(ImpersonationClaims.Impersonator), out var impersonator) ? impersonator : null,
                user.FindFirstValue(ImpersonationClaims.ImpersonatorName),
                user.FindFirstValue("sid"))
            : BffUserDto.Anonymous with { Launcher = launcher });

        // the developer portal's "as me" preview: the widgets' frame page (bff=1) on this origin, so its web components call the API through the
        // forwarders below with the session cookie and the CSRF header, as the app does: no token ever reaches a script. The page itself is asked
        // for without the session. ponytail: the API's default widgets path (Coworkee:Widgets:BasePath /widgets); an option once an app moves it
        app.MapForwarder(WidgetsFramePath, options.ApiAddress, Yarp.ReverseProxy.Forwarder.ForwarderRequestConfig.Empty, transforms =>
        {
            transforms.UseDefaultForwarders = false;
            transforms.AddXForwardedFor(action: ForwardedTransformActions.Append);
            transforms.AddXForwardedHost();
            transforms.AddXForwardedProto();
            transforms.AddPathSet("/widgets/frame");
            transforms.AddQueryValue("bff", "1", append: false);
            transforms.AddQueryRemoveKey("key");
            transforms.AddRequestHeaderRemove("Cookie");
            transforms.AddRequestHeaderRemove("Authorization");
        });

        // the assistant may think and call tools for minutes before the first byte of its answer
        var longRequests = new Yarp.ReverseProxy.Forwarder.ForwarderRequestConfig { ActivityTimeout = TimeSpan.FromMinutes(10) };
        foreach (var prefix in forwarded)
        {
            var docs = ApiDocsPaths.Contains(prefix, StringComparer.OrdinalIgnoreCase);
            var forwarder = app.MapForwarder(prefix + "/{**catch-all}", options.ApiAddress, longRequests, transforms =>
            {
                // the API sees the chain (client, then the BFF's peer) instead of only the BFF: it decides whom to trust (RequestOrigin)
                transforms.UseDefaultForwarders = false;
                transforms.AddXForwardedFor(action: ForwardedTransformActions.Append);
                transforms.AddXForwardedHost();
                transforms.AddXForwardedProto();
                transforms.AddXForwardedPrefix();
                transforms.AddRequestTransform(async transform =>
                {
                    // a request with its own API key (e.g. tried out on the API docs) acts as that key, never as the session
                    if (HasApiKey(transform.HttpContext.Request))
                    {
                        return;
                    }

                    var token = await transform.HttpContext.GetTokenAsync("access_token");
                    if (token is not null)
                    {
                        transform.ProxyRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    }
                });

                transforms.AddResponseTransform(async transform =>
                {
                    var context = transform.HttpContext;
                    if (transform.ProxyResponse?.StatusCode != System.Net.HttpStatusCode.Unauthorized || HasApiKey(context.Request))
                    {
                        return;
                    }

                    // a step-up answer (a fresh sign-in is needed): the session stays, the page sends the browser through /bff/login
                    if (transform.ProxyResponse.Headers.WwwAuthenticate.ToString().Contains(StepUp.Error, StringComparison.Ordinal))
                    {
                        return;
                    }

                    if (context.User.Identity?.IsAuthenticated == true)
                    {
                        // the API refused a token the session still held: an administrator signed the user out or locked the account
                        await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                    }
                    else if (docs && HttpMethods.IsGet(context.Request.Method))
                    {
                        transform.SuppressResponseBody = true;
                        context.Response.Headers.Clear();
                        await context.ChallengeAsync(OpenIdConnectDefaults.AuthenticationScheme,
                            new AuthenticationProperties { RedirectUri = context.Request.PathBase + context.Request.Path + context.Request.QueryString });
                    }
                });
            });

            // the API enforces its own body limits per endpoint, large file uploads stream through past Kestrel's 30 MB
            forwarder.WithMetadata(options.MaxRequestBodySize is { } max
                ? new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(max)
                : new Microsoft.AspNetCore.Mvc.DisableRequestSizeLimitAttribute());
        }

        McpForwarding.MapMcpForwarder(app, options.ApiAddress, longRequests);
        return app;
    }
}
