#if (storage == "azureBlob" || ai || withDynamicRegistration)
using Coworkee.Aspire.Settings;

#endif
#if (keycloak || grafana || signoz || webDataStudio || aspireUI || n8n || uptimeKuma)
using MyApp.Migrations;
#endif
#if (aspireUI)
using Nextended.Aspire.Hosting.AspireUI;
#endif
#if (withN8nSample)
using Nextended.Aspire.Hosting.N8n.Builders;
#endif
#if (keycloak || grafana || signoz || webDataStudio || aspireUI || n8n || uptimeKuma || withN8nSample)

#endif
var builder = DistributedApplication.CreateBuilder(args);
#if (grafana || signoz || webDataStudio || aspireUI || n8n || uptimeKuma)

var administrator = DemoUsers.All.First(u => u.IsAdmin);
#endif
#if (translationProvider != "libreTranslate" && translationProvider != "none" && translationProvider != "ai")

// key, Azure region and MyMemory contact of the translation service optionally from the user secrets (Parameters:translation-key, translation-region, translation-email)
var translation = new[] { "key", "region", "email" }.Where(n => builder.Configuration[$"Parameters:translation-{n}"] is { Length: > 0 })
    .ToDictionary(n => n, n => builder.AddParameter($"translation-{n}", secret: n == "key"));
#endif

var app = builder.AddCoworkeeApp("myapp", options =>
{
    options.DisplayName = "COWORKEE_APP_TITLE";
    options.LogoUrl = "/coworkee-icon.svg";
#if (customSignIn)
    options.SignIn.Layout = "COWORKEE_SIGNIN_LAYOUT";
    options.SignIn.MediaSide = Coworkee.Contracts.Theming.SignInMediaSide.COWORKEE_SIGNIN_SIDE;
#endif
#if (signInMedia != "")
    options.SignIn.MediaUrl = "COWORKEE_SIGNIN_MEDIA";
#endif
#if (signInBackground != "")
    options.SignIn.BackgroundUrl = "COWORKEE_SIGNIN_BACKGROUND";
#endif
#if (signInBackgroundVideo != "")
    options.SignIn.BackgroundVideoUrl = "COWORKEE_SIGNIN_VIDEO";
#endif
#if (loadingScreen != "Animated")
    options.SignIn.LoadingScreen = Coworkee.Contracts.Theming.LoadingScreenBackground.COWORKEE_LOADING_SCREEN;
#endif
#if (pwa && notifications)
    // Web Push for the notifications: the VAPID key pair is made at the first start and kept in the user secrets
    options.UsePush();
#endif
#if (!redis)
    options.WithoutRedis();
#endif
#if (withCalls)
    // audio and video calls in the chat on the app's own LiveKit server: a container here, an Azure Container Instance on Azure
    options.UseChatCalls();
#endif
#if (antivirus)
    // ClamAV scans every upload before it is stored, here and in a deployment; after a start it loads its signatures for a minute or two
    options.UseAntivirus();
#endif
#if (withOcr)
    // Apache Tika with Tesseract reads the text of documents and scans for the document extraction, here and in a deployment
    options.UseTextExtraction("eng+deu");
#endif
#if (database == "sqlServer")
    options.UseSqlServer();
#elif (database == "sqlite")
    options.UseSqlite();
#endif
#if (grafana || signoz || webDataStudio || aspireUI || n8n || uptimeKuma)
    // the tools take the sign-in of the app's administrator (LOGIN.md); a deployment takes the administrator of its parameters
    options.Administrator = new(administrator.Email, administrator.Password);
#endif
#if (grafana)
    options.UseGrafana();
#endif
#if (signoz)
    options.UseSigNoz();
#endif
#if (webDataStudio)
    options.UseWebDataStudio();
#endif
#if (redis && redisCommander)
    // Redis Commander next to the Redis container; administrators of the system tenant sign in at the auth server (LOGIN.md)
    options.UseRedisCommander();
#endif
#if (redis && redisInsight)
    // RedisInsight next to the Redis container; administrators of the system tenant sign in at the auth server (LOGIN.md)
    options.UseRedisInsight();
#endif
#if (elasticsearch && kibana && (searchEngine != "meilisearch"))
    // Kibana (OpenSearch Dashboards with OpenSearch) next to the search container; administrators of the system tenant sign in at the auth server (LOGIN.md)
    options.UseKibana();
#endif
#if (translationSource != "en")
    options.TranslationSource = "COWORKEE_TRANSLATION_SOURCE";
#endif
#if (translationProvider == "libreTranslate")
    // free machine translation without an account; the first start downloads the models of the app's languages
#if (languages != "")
    options.UseLibreTranslate(["COWORKEE_LANGUAGES", "COWORKEE_DEFAULT_LANGUAGE"]);
#else
    options.UseLibreTranslate(["de", "COWORKEE_DEFAULT_LANGUAGE"]);
#endif
#elif (translationProvider == "none" || translationProvider == "ai")
    options.UseTranslation("COWORKEE_TRANSLATION_PROVIDER");
#else
    options.UseTranslation("COWORKEE_TRANSLATION_PROVIDER", translation.GetValueOrDefault("key"), translation.GetValueOrDefault("region"), translation.GetValueOrDefault("email"));
#endif
#if (eventBus == "rabbitMq")
    // the broker of the event bus; administrators of the system tenant sign in to its management UI at the auth server
    options.UseRabbitMq();
#endif
#if (n8n)
    // n8n for integrations with other systems; administrators of the system tenant sign in once at the auth server and work as its owner (LOGIN.md)
#if (withN8nSample)
    options.UseN8n(n8n =>
    {
        // the sample workflow (n8n/coworkee-products.json): new products without a description get one, written back through the API
        n8n.WithWorkflowsFromDirectory(Path.Combine(builder.AppHostDirectory, "n8n"));
#if (ai && aiProvider == "ollama")
#if (aiModel != "")
        n8n.WithEnvironment("APP_OLLAMA_MODEL", "COWORKEE_AI_MODEL");
#else
        n8n.WithEnvironment("APP_OLLAMA_MODEL", "llama3.2");
#endif
#endif
    });
    // while running, the app sends new products to it, signed (the endpoint shows on the webhooks page)
    options.SendWebhooksToN8n("coworkee-products", "products.created");
    // what n8n's service user may do in the API (its key is n8n's credential): read the products it hears of and write their description
    options.WithN8nPermissions("Catalog.Products.View", "Catalog.Products.Edit");
#else
    options.UseN8n();
#endif
#endif
#if (uptimeKuma)
    // Uptime Kuma: a monitor for every service and tool and the public status page /status/myapp, set up on every start; administrators of the
    // system tenant sign in at the auth server (LOGIN.md)
    options.UseUptimeKuma();
#endif
#if (stirlingPdf)
    // the PDF tools (Stirling-PDF): users with the permission PdfTools.Use sign in at the auth server and find them in the navigation (LOGIN.md)
    options.UseStirlingPdf();
#endif
#if (midway)
    // Midway, the debugging proxy: administrators of the system tenant sign in at the auth server; the setting "Route outgoing requests through Midway"
    // sends the services' outgoing calls through it (off by default), and the webhook dialog offers its capture listener as a test target
    options.UseMidway();
#endif
#if (keycloak)
    // the same users and passwords as the app's seed (LOGIN.md)
    options.UseKeycloak(keycloak => keycloak.Users.AddRange(DemoUsers.All.Select(u => new KeycloakUser(u.Email, u.FirstName, u.LastName ?? "COWORKEE_APP_TITLE") { Password = u.Password, Roles = u.IsAdmin ? ["Administrator", .. u.Roles ?? []] : u.Roles ?? [] })));
#endif
#if (signInAny)
    // sign-in providers: register an app at each provider with the callback https://<auth server>/signin-<scheme>, then set its parameters in the
    // user secrets (Parameters:<scheme>-client-id, Parameters:<scheme>-client-secret); a provider without them stays off, in a deployment as well (fill them there)
    options.SignIn.ProviderButtons = Coworkee.Contracts.Theming.ProviderButtons.COWORKEE_SIGNIN_PROVIDER_BUTTONS;
#endif
#if (signInGoogle)
    options.UseGoogleSignIn();
#endif
#if (signInMicrosoft)
    options.UseMicrosoftSignIn();
#endif
#if (signInEntraId)
    options.UseEntraIdSignIn();
#endif
#if (signInApple)
    options.UseAppleSignIn();
#endif
#if (signInLinkedIn)
    options.UseLinkedInSignIn();
#endif
#if (signInAuth0)
    options.UseAuth0SignIn();
#endif
#if (signInGitHub)
    options.UseGitHubSignIn();
#endif
#if (signInSpotify)
    options.UseSpotifySignIn();
#endif
#if (signInDiscord)
    options.UseDiscordSignIn();
#endif
});
#if (storage == "azureBlob")

var blobs = builder.AddAzureStorage("storage").RunAsEmulator().AddBlobs("blobs");
app.Modules[Coworkee.Aspire.Modules.CoworkeeModules.Storage] = (_, service) => service.WithReference(blobs).WaitFor(blobs)
    .WithSetting(s => s.Coworkee.Storage.Provider, "AzureBlob")
    .WithSetting(s => s.Coworkee.Storage.AzureBlob.ConnectionString, blobs.Resource.ConnectionStringExpression);
#endif
#if (ai)

// the AI provider of the spec; key, endpoint and model from the user secrets (Parameters:ai-apikey, ai-endpoint, ai-model) take precedence
string aiModel = "COWORKEE_AI_MODEL", aiEndpoint = "COWORKEE_AI_ENDPOINT";
var aiParameters = new[] { "ApiKey", "Endpoint", "Model" }.Where(n => builder.Configuration[$"Parameters:ai-{n.ToLowerInvariant()}"] is { Length: > 0 })
    .ToDictionary(n => n, n => builder.AddParameter($"ai-{n.ToLowerInvariant()}", secret: n == "ApiKey"));
#if (aiProvider == "ollama")
// Ollama runs next to the app and goes along into a deployment (coworkee deploy --without ollama leaves it out, then set Ai.Endpoint to your model server)
var ollama = app.Deploys(CoworkeeTools.Ollama) ? builder.AddOllama("ollama").WithDataVolume(builder.ExecutionContext.IsPublishMode ? "myapp-ollama-data" : null) : null;
ollama?.AddModel(aiModel.Length > 0 ? aiModel : "llama3.2");
#endif
app.Modules.Add("Coworkee.Ai", (_, service) =>
{
    service.WithSetting(s => s.Coworkee.Settings.Defaults["Ai.Provider"], "COWORKEE_AI_PROVIDER");
#if (!mcp)
    // without the MCP server option: /mcp lists and runs no tools until an administrator switches it on (AI page)
    service.WithSetting(s => s.Coworkee.Settings.Defaults["Mcp.Enabled"], false);
#endif
    if (aiModel.Length > 0)
    {
        service.WithSetting(s => s.Coworkee.Settings.Defaults["Ai.Model"], aiModel);
    }

    if (aiEndpoint.Length > 0)
    {
        service.WithSetting(s => s.Coworkee.Settings.Defaults["Ai.Endpoint"], aiEndpoint);
    }

    foreach (var (name, parameter) in aiParameters)
    {
        service.WithSetting(s => s.Coworkee.Settings.Defaults[$"Ai.{name}"], parameter);
    }
#if (aiProvider == "ollama")
    if (ollama is not null)
    {
        service.WithReference(ollama)
            .WithSetting(s => s.Coworkee.Settings.Defaults["Ai.Endpoint"], ollama.GetEndpoint("http"))
            .WithSetting(s => s.Coworkee.Settings.Defaults["Ai.Enabled"], true);
    }
#elif (aiProvider == "lmStudio")
    // LM Studio serves the model it has loaded on this machine, without a key
    service.WithSetting(s => s.Coworkee.Settings.Defaults["Ai.Enabled"], true);
#elif (aiProvider == "openAICompatible")
    if (aiParameters.ContainsKey("ApiKey") || aiParameters.ContainsKey("Endpoint") || aiEndpoint.Length > 0)
    {
        service.WithSetting(s => s.Coworkee.Settings.Defaults["Ai.Enabled"], true);
    }
#else
    if (aiParameters.ContainsKey("ApiKey"))
    {
        service.WithSetting(s => s.Coworkee.Settings.Defaults["Ai.Enabled"], true);
    }
#endif
});
#endif

app.AddMigrations<Projects.MyApp_Migrations>();
#if (withDynamicRegistration)
// ChatGPT, Claude and other MCP clients may register themselves at the auth server (RFC 7591) to use the MCP server (/mcp);
// the global setting Clients.DynamicRegistration switches it off at runtime
app.AddAuthServer<Projects.MyApp_Auth>().WithSetting(s => s.Coworkee.Auth.DynamicRegistration.Enabled, true);
#else
app.AddAuthServer<Projects.MyApp_Auth>();
#endif
#if (widgets)
var api = app.AddApi<Projects.MyApp_Api>();
#else
app.AddApi<Projects.MyApp_Api>();
#endif
app.AddWeb<Projects.MyApp_Web>();
#if (widgets)

// the web components of the api for other sites: the popup sign-in at the auth server and the web app as the api's own origin
app.WithWidgets(api);
#endif
#if (airworks)

// the AirWorks web desktop: a second client of the same auth server and api (LOGIN.md)
app.AddAirWorks<Projects.MyApp_AirWorks>();
#endif
#if (withElsaStudio)

// the workflow designer: a client of its own of the auth server that works with the Elsa API of the api; the app's "Workflow designer" link leads there
if (app.Deploys(CoworkeeTools.ElsaStudio))
{
    app.AddElsaStudio<Projects.MyApp_ElsaStudio>();
}
#endif
#if (aspireUI)

// the apps and stacks hosted with AspireUI show up under Services; the administrator signs in locally or at the auth server (LOGIN.md)
if (app.Deploys(CoworkeeTools.AspireUI))
{
    var aspireUi = builder.AddAspireUI().WithCoworkee(app).WithRetrieveApi();
    if (builder.ExecutionContext.IsRunMode)
    {
        aspireUi.WithSeedFromDirectory(builder.AppHostDirectory);
    }
}
#endif
#if (withOpenWebUI)

// a chat over the models of Ollama; the administrator signs in locally or at the auth server (LOGIN.md)
if (ollama is not null && app.Deploys(CoworkeeTools.OpenWebUI))
{
    app.AddOpenWebUI(ollama);
}
#endif

builder.Build().Run();
