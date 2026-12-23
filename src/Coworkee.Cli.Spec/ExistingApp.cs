using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Coworkee.Cli.Spec;

/// <summary>
/// An app created with <c>coworkee new</c>: its options from <c>.coworkee/app.json</c>, or for apps created before that file existed, read from what the template wrote:
/// package references, the app host, the infrastructure module and the seed. Options it cannot see keep their default.
/// </summary>
// ponytail: regexes over the template's own lines; an app that rewrote them reads as the defaults, the 3-way merge then lists the conflicts
public static class ExistingApp
{
    public static string StatePath(string root) => Path.Combine(root, ".coworkee", "app.json");

    /// <summary>The folder with the .slnx at or above <paramref name="directory"/>, or null.</summary>
    public static string? Root(string directory)
    {
        for (var current = new DirectoryInfo(directory); current is not null; current = current.Parent)
        {
            if (current.Exists && current.GetFiles("*.slnx").Length > 0)
            {
                return current.FullName;
            }
        }

        return null;
    }

    /// <summary>The stored spec of the app in <paramref name="root"/>, or the one read from its files.</summary>
    public static (AppSpec Spec, bool Inferred) Read(string root) => Read(root, out _);

    /// <summary>
    /// The stored spec of the app in <paramref name="root"/>, or the one read from its files. Where <c>.coworkee/app.json</c> contradicts what the files
    /// show for sure (a module's package is referenced or not), the files win: <paramref name="corrected"/> names those options. An app.json goes stale
    /// when options are wired by hand, and a stale one would make coworkee add merge against the wrong template output.
    /// </summary>
    public static (AppSpec Spec, bool Inferred) Read(string root, out IReadOnlyList<string> corrected)
    {
        corrected = [];
        var file = StatePath(root);
        if (!File.Exists(file))
        {
            return (Infer(root), true);
        }

        var spec = SpecJson.Read(File.ReadAllText(file));
        var files = SpecOptions.Resolve(Infer(root));
        // apps from before 0.1.69 have no mcp or dynamicRegistration in app.json (the MCP server came with ai): what their files show
        foreach (var id in new[] { "mcp", "dynamicRegistration" }.Where(id => !spec.Options.ContainsKey(id)))
        {
            spec.Options[id] = JsonValue.Create(files[id] == "true");
        }

        var stored = SpecOptions.Resolve(spec);
        var changed = new List<string>();
        foreach (var option in OptionCatalog.All.Where(o => IsCertain(o, files) && stored[o.Id] != files[o.Id]))
        {
            spec.Options[option.Id] = option.Kind == OptionKind.Bool ? JsonValue.Create(files[option.Id] == "true") : JsonValue.Create(files[option.Id]);
            changed.Add(option.Id);
        }

        corrected = changed;
        return (spec, false);
    }

    // a module's package reference, the event bus and search packages; the samples bring the extended attributes anyway, so their package says nothing then
    private static bool IsCertain(CliOption option, IReadOnlyDictionary<string, string?> files) => option.Id switch
    {
        "eventBus" or "clientEntities" or "elasticsearch" => true,
        "searchEngine" => files["elasticsearch"] == "true",
        "extendedAttributes" => files["samples"] != "true",
        // ai and mcp share the package Coworkee.Ai: certain is only that both are off without it; the app host tells them apart (see Infer)
        "ai" or "mcp" => files["ai"] == "false" && files["mcp"] == "false",
        "elsaStudio" or "backup" or "dynamicRegistration" => false,
        _ => option is { Group: OptionCatalog.Modules, Kind: OptionKind.Bool, Package: not null },
    };

    public static AppSpec Infer(string root)
    {
        var name = Path.GetFileNameWithoutExtension(Directory.GetFiles(root, "*.slnx").First());
        var src = Path.Combine(root, "src");
        var hasSamples = Directory.Exists(Path.Combine(src, name + ".Catalog"));
        var appHost = Text(Path.Combine(src, $"{name}.AppHost", "AppHost.cs"));
        var infrastructure = Text(Path.Combine(src, $"{name}.Infrastructure", $"{name}InfrastructureModule.cs"));
        var seed = Text(Path.Combine(src, $"{name}.Migrations", "DemoSeed.cs"));
        var apiSettings = Text(Path.Combine(src, $"{name}.Api", "appsettings.json"));
        var design = Design(Text(Path.Combine(src, $"{name}.Auth", "appsettings.json")));
        var deployWorkflow = Text(Path.Combine(root, DeployWorkflowSettings.RelativePath));
        // a package referenced in a Directory.Build.props or .targets (of the root or under src) counts like one in a project
        var projects = string.Concat((Directory.Exists(src)
                ? Directory.EnumerateFiles(src, "*.csproj", SearchOption.AllDirectories).Concat(Directory.EnumerateFiles(src, "Directory.Build.*", SearchOption.AllDirectories))
                : [])
            .Concat(new[] { "Directory.Build.props", "Directory.Build.targets" }.Select(f => Path.Combine(root, f)).Where(File.Exists))
            .Select(File.ReadAllText));

        var values = new Dictionary<string, string?>
        {
            ["samples"] = Flag(hasSamples),
            ["tests"] = Flag(Directory.Exists(Path.Combine(root, "tests"))),
            ["githubActions"] = Flag(File.Exists(Path.Combine(root, ".github", "workflows", "ci.yml"))),
            ["devcontainer"] = Flag(Directory.Exists(Path.Combine(root, ".devcontainer"))),
            ["git"] = Flag(Directory.Exists(Path.Combine(root, ".git"))),
            ["airworks"] = Flag(appHost.Contains("AddAirWorks<", StringComparison.Ordinal)),
            ["elsaStudio"] = Flag(appHost.Contains("AddElsaStudio<", StringComparison.Ordinal)),
            // the AI provider's settings come with the assistant; an app with the MCP server only references Coworkee.Ai without them
            ["ai"] = Flag(Has(projects, "Coworkee.Ai") && appHost.Contains("Modules.Add(\"Coworkee.Ai\"", StringComparison.Ordinal)),
            ["mcp"] = Flag(Has(projects, "Coworkee.Ai") && !appHost.Contains("[\"Mcp.Enabled\"], false", StringComparison.Ordinal)),
            ["dynamicRegistration"] = Flag(appHost.Contains("DynamicRegistration.Enabled, true", StringComparison.Ordinal)),
            ["airworksPackages"] = Directory.Exists(Path.Combine(src, $"{name}.AirWorks", "ClientApp", "vendor")) ? "bundled" : "npm",
            ["airworksLauncher"] = File.Exists(Path.Combine(src, $"{name}.AirWorks", "appsettings.json"))
                && File.ReadAllText(Path.Combine(src, $"{name}.AirWorks", "appsettings.json")).Contains("\"overlay\"", StringComparison.Ordinal) ? "overlay" : "menu",
            ["eventBus"] = Has(projects, "Coworkee.EventBus.RabbitMq") ? "rabbitMq" : Has(projects, "Coworkee.EventBus") ? "inProcess" : "none",
            ["elasticsearch"] = Flag(Has(projects, "Coworkee.Search.Elasticsearch") || Has(projects, "Coworkee.Search.OpenSearch") || Has(projects, "Coworkee.Search.Meilisearch")),
            ["searchEngine"] = Has(projects, "Coworkee.Search.Meilisearch") ? "meilisearch" : Has(projects, "Coworkee.Search.OpenSearch") ? "openSearch" : "elasticsearch",
            ["storage"] = appHost.Contains("AddAzureStorage(", StringComparison.Ordinal) ? "azureBlob" : "fileSystem",
            ["keycloak"] = Flag(appHost.Contains("options.UseKeycloak(", StringComparison.Ordinal)),
            ["redis"] = Flag(!appHost.Contains("options.WithoutRedis();", StringComparison.Ordinal)),
            ["antivirus"] = Flag(appHost.Contains("options.UseAntivirus(", StringComparison.Ordinal)),
            ["calls"] = Flag(appHost.Contains("options.UseChatCalls(", StringComparison.Ordinal)),
            ["ocr"] = Flag(appHost.Contains("options.UseTextExtraction(", StringComparison.Ordinal)),
            ["grafana"] = Flag(appHost.Contains("options.UseGrafana();", StringComparison.Ordinal)),
            ["signoz"] = Flag(appHost.Contains("options.UseSigNoz();", StringComparison.Ordinal)),
            ["webDataStudio"] = Flag(appHost.Contains("options.UseWebDataStudio();", StringComparison.Ordinal)),
            ["redisCommander"] = Flag(appHost.Contains("options.UseRedisCommander(", StringComparison.Ordinal)),
            ["redisInsight"] = Flag(appHost.Contains("options.UseRedisInsight(", StringComparison.Ordinal)),
            ["kibana"] = Flag(appHost.Contains("options.UseKibana();", StringComparison.Ordinal)),
            ["aspireUI"] = Flag(appHost.Contains("AddAspireUI()", StringComparison.Ordinal)),
            ["n8n"] = Flag(appHost.Contains("options.UseN8n(", StringComparison.Ordinal)),
            ["midway"] = Flag(appHost.Contains("options.UseMidway(", StringComparison.Ordinal)),
            ["uptimeKuma"] = Flag(appHost.Contains("options.UseUptimeKuma(", StringComparison.Ordinal)),
            ["stirlingPdf"] = Flag(appHost.Contains("options.UseStirlingPdf(", StringComparison.Ordinal)),
            ["database"] = appHost.Contains("options.UseSqlServer();", StringComparison.Ordinal) ? "sqlServer" : appHost.Contains("options.UseSqlite();", StringComparison.Ordinal) ? "sqlite" : "postgres",
            ["title"] = Match(appHost, @"options\.DisplayName = ""([^""]*)"";"),
            ["logo"] = Match(appHost, @"options\.LogoUrl = ""/([^""]*)"";"),
            ["aiProvider"] = Match(appHost, @"Defaults\[""Ai\.Provider""\], ""(\w+)""\)"),
            ["aiModel"] = Match(appHost, @"string aiModel = ""([^""]*)"""),
            ["aiEndpoint"] = Match(appHost, @"aiEndpoint = ""([^""]*)"";"),
            ["translationProvider"] = appHost.Contains("UseLibreTranslate(", StringComparison.Ordinal) ? "libreTranslate" : Match(appHost, @"UseTranslation\(""(\w+)"""),
            ["translationSource"] = Match(appHost, @"options\.TranslationSource = ""([^""]*)"";"),
            ["signInProviders"] = SignInProviders(appHost),
            ["signInLayout"] = Match(appHost, @"options\.SignIn\.Layout = ""(\w+)"";"),
            ["signInMediaSide"] = Match(appHost, @"SignInMediaSide\.(\w+);"),
            ["signInMedia"] = Match(appHost, @"options\.SignIn\.MediaUrl = ""([^""]*)"";"),
            ["signInBackgroundVideo"] = Match(appHost, @"options\.SignIn\.BackgroundVideoUrl = ""([^""]*)"";"),
            ["signInProviderButtons"] = Match(appHost, @"ProviderButtons\.(\w+);"),
            ["signInFieldStyle"] = design("FieldStyle"),
            ["signInFont"] = design("Font"),
            ["signInCorners"] = design("Corners"),
            ["signInLanguageSwitch"] = design("LanguageSwitch"),
            ["loadingScreen"] = Match(appHost, @"LoadingScreenBackground\.(\w+);"),
            ["primaryColor"] = Match(infrastructure, @"\[""Primary""\] = ""(#\w+)"""),
            ["secondaryColor"] = Match(infrastructure, @"\[""Secondary""\] = ""(#\w+)"""),
            ["theme"] = Match(infrastructure, @"new Coworkee\.Theming\.AppTheme\(""[^""]*"", ""(\w+)""") ?? Match(infrastructure, @"themes\.DefaultTheme = ""(\w+)"";"),
            ["languages"] = Match(infrastructure, @"localization\.Languages = \[([^\]]*)\];")?.Replace("\"", string.Empty).Replace(" ", string.Empty),
            ["defaultLanguage"] = Match(infrastructure, @"localization\.DefaultLanguage = ""([^""]*)"";"),
            ["apiDocs"] = Match(apiSettings, @"""Uis"": ""([^""]*)"""),
            ["apiDocsDefault"] = Match(apiSettings, @"""DefaultUi"": ""(\w+)"""),
            ["colorMode"] = Match(seed, @"Settings\[""Theme\.Mode""\] = ""(\w+)"";"),
            ["registration"] = Flag(seed.Contains("Account.AllowRegistration", StringComparison.Ordinal)),
            ["repository"] = Match(Text(Path.Combine(root, "README.md")), @"quickrun\.org/run\?repo=([^)\s]+)\)"),
            ["deployWorkflow"] = File.Exists(Path.Combine(root, DeployWorkflowSettings.RelativePath)) ? "azure" : "none",
            ["deployResourceGroupPrefix"] = Match(deployWorkflow, @"RESOURCE_GROUP_PREFIX: (\S+)"),
            ["deployLocation"] = Match(deployWorkflow, @"(?m)^  LOCATION: (\S+)"),
            ["deployBranches"] = Match(deployWorkflow, @"branches: \[([^\]]*)\]")?.Replace("'", "", StringComparison.Ordinal).Replace(" ", "", StringComparison.Ordinal),
            ["deployTeardown"] = Flag(Match(deployWorkflow, @"(?m)^  (teardown):") is not null),
        };

        foreach (var option in OptionCatalog.All.Where(o => o is { Kind: OptionKind.Bool, Package: not null } && !values.ContainsKey(o.Id)))
        {
            values[option.Id] = Flag(Has(projects, option.Package!));
        }

        // the samples bring the extended attributes anyway, so their package says nothing then
        if (hasSamples)
        {
            values["extendedAttributes"] = "false";
        }

        values["clientEntities"] = Flag(Has(projects, "Coworkee.Client.Blazor.ClientEntities"));
        if (values["title"] == name)
        {
            values["title"] = null;
        }

        var spec = new AppSpec { Name = name };
        foreach (var option in OptionCatalog.All)
        {
            if (values.GetValueOrDefault(option.Id) is { } value && value != option.Default)
            {
                spec.Options[option.Id] = option.Kind == OptionKind.Bool ? JsonValue.Create(value == "true") : JsonValue.Create(value);
            }
        }

        return spec;
    }

    private static string Flag(bool value) => value ? "true" : "false";

    // Coworkee:Auth:Design of the auth server's appsettings.json, where the CLI writes the sign-in options the app host does not set
    private static Func<string, string?> Design(string settings)
    {
        JsonNode? root = null;
        try
        {
            root = settings.Length > 0 ? JsonNode.Parse(settings, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip }) : null;
        }
        catch (JsonException)
        {
        }

        return key => root?["Coworkee"]?["Auth"]?["Design"]?[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    }

    // options.UseGoogleSignIn(), ... in the order of the catalog
    private static string? SignInProviders(string appHost)
    {
        var used = Regex.Matches(appHost, @"options\.Use(\w+)SignIn\(").Select(m => m.Groups[1].Value.ToLowerInvariant()).ToHashSet();
        var providers = OptionCatalog.Find("signInProviders")!.Choices!.Select(c => c.Value).Where(used.Contains).ToList();
        return providers.Count > 0 ? string.Join(',', providers) : null;
    }

    private static bool Has(string projects, string package) => projects.Contains($"Include=\"{package}\"", StringComparison.Ordinal);

    private static string? Match(string text, string pattern) => Regex.Match(text, pattern) is { Success: true } match && match.Groups[1].Length > 0 ? match.Groups[1].Value : null;

    private static string Text(string path) => File.Exists(path) ? File.ReadAllText(path) : string.Empty;
}
