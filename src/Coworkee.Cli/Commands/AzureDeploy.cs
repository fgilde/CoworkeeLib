using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Coworkee.Cli.Spec;

namespace Coworkee.Cli.Commands;

/// <summary>
/// <c>coworkee deploy azure --resource-group rg --location l --apply</c>: checks the signed-in Azure CLI account, fills the parameters the app needs
/// (kept per deployment in <c>.coworkee/deployments</c>), lets Aspire's deploy step build, push and deploy into that one resource group (deployments
/// scoped to it, nothing at the subscription), runs the migrations job and writes down where the app lives.
/// </summary>
internal static partial class AzureDeploy
{
    public static readonly string Az = Deployments.AzureCli;

    /// <param name="OwnSignIn">The app's own Azure CLI sign-in (true), the global one (false), or what the record of the deployment says (null).</param>
    public sealed record Target(string ResourceGroup, string Location, string? Subscription, string Name, bool? OwnSignIn = null);

    public sealed record Account(string User, string SubscriptionId, string SubscriptionName, string TenantId);

    public static string RecordPath(Solution solution, string name) => Deployments.RecordPath(solution.Root, name);

    public static string SecretsPath(Solution solution, string name) => Deployments.SecretsPath(solution.Root, name);

    public static async Task<int> ApplyAsync(Solution solution, string published, Target target, bool yes, string? adminEmail, IReadOnlyDictionary<string, bool> tools,
        CancellationToken cancellationToken)
    {
        if (await SignedInAsync(target.Subscription) is not { } account)
        {
            throw new CliException(target.OwnSignIn == true
                ? $"The app's own Azure CLI sign-in is not signed in (or does not see the subscription): run az login with {Deployments.AzureConfigDirVariable}={Deployments.AzureConfigDir(solution.Root)}, or sign in from the Studio, then try again."
                : "The Azure CLI is not signed in (or the subscription is unknown): run az login, then try again.");
        }

        Console.WriteLine($"Azure: {account.User}, subscription {account.SubscriptionName} ({account.SubscriptionId}), resource group {target.ResourceGroup} in {target.Location}");
        Console.WriteLine("Everything is created in that resource group only; nothing at the subscription.");
        if (!yes && (Console.IsInputRedirected || !Confirm("Deploy there? [y/N] ")))
        {
            Console.WriteLine("Nothing deployed (pass --yes to skip the question).");
            return 1;
        }

        // a service principal (a GitHub workflow) signs in with its client id, which is no administrator's email
        var parameters = await ParametersAsync(solution, published, target, adminEmail ?? (account.User.Contains('@') ? account.User : null), cancellationToken);
        await PrepareStateAsync(solution, parameters, cancellationToken);
        var environment = new Dictionary<string, string>
        {
            ["Azure__SubscriptionId"] = account.SubscriptionId,
            ["Azure__TenantId"] = account.TenantId,
            ["Azure__ResourceGroup"] = target.ResourceGroup,
            ["Azure__Location"] = target.Location,
            ["Azure__CredentialSource"] = "AzureCli",
            ["Azure__AllowResourceGroupCreation"] = "true",
        };
        foreach (var (name, value) in parameters.Where(p => p.Value.Length > 0))
        {
            environment[$"Parameters__{name}"] = value;
        }

        // the app host exits with 0 when a pipeline step fails; its output tells
        var failed = false;
        if (await Shell.RunAsync(DeployArgs(solution, tools), solution.Root, cancellationToken, environment,
                line => failed |= line.Contains("Pipeline execution failed", StringComparison.Ordinal)) != 0 || failed)
        {
            Console.Error.WriteLine("The deployment failed; see the output above.");
            return 1;
        }

        await HandOverAsync(target, account);
        if (!await MigrateAsync(solution, target, account, cancellationToken))
        {
            return 1;
        }

        var urls = await AddressesAsync(target, account);
        AddDashboard(urls, published);
        await Deployments.WriteAsync(solution.Root,
            new DeploymentRecord(target.Name, "azure", account.SubscriptionId, account.TenantId, target.ResourceGroup, target.Location, account.User, DateTimeOffset.Now, urls)
            {
                Tools = tools.ToDictionary(),
                OwnAzureSignIn = target.OwnSignIn == true,
            },
            cancellationToken);
        Console.WriteLine();
        Console.WriteLine($"Deployed {solution.Name} to {target.ResourceGroup}:");
        foreach (var (app, url) in urls)
        {
            Console.WriteLine($"  {app,-22} {url}");
        }

        Console.WriteLine($"Sign in as {parameters.GetValueOrDefault($"{solution.Name.ToLowerInvariant()}-admin-email")}; the password is in {SecretsPath(solution, target.Name)}.");
        return 0;
    }

    /// <summary>
    /// The sign-in of the deployment: <c>--own-azure-sign-in</c>, else the record of an earlier deployment of that name. With the app's own sign-in this process
    /// points <c>AZURE_CONFIG_DIR</c> at the app's folder, and every process it starts inherits it: az, the app host and Aspire's AzureCliCredential.
    /// </summary>
    public static Target UseSignIn(Solution solution, Target target)
    {
        var own = target.OwnSignIn ?? Deployments.Read(RecordPath(solution, target.Name))?.OwnAzureSignIn == true;
        if (own)
        {
            Environment.SetEnvironmentVariable(Deployments.AzureConfigDirVariable, Deployments.AzureConfigDir(solution.Root));
        }

        return target with { OwnSignIn = own };
    }

    /// <summary>Aspire's deployment state of the app host (environment Production): ~/.aspire/deployments/{SHA-256 of the lower-cased project path}/production.json.</summary>
    public static string StatePath(Solution solution) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".aspire", "deployments",
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(solution.Project("AppHost")).ToLowerInvariant()))),
            "production.json");

    /// <summary>
    /// Aspire remembers what it provisioned (Azure:Deployments:*) and skips it next time, without checking it still exists: after the resource group
    /// was emptied, a failed run, or another group, it would use resources that are gone. The provisioning runs again on every deployment (Azure
    /// leaves what matches unchanged); generated parameter values stay, an update must keep the database passwords.
    /// </summary>
    public static async Task ForgetProvisioningAsync(Solution solution, CancellationToken cancellationToken) =>
        await PrepareStateAsync(solution, new Dictionary<string, string>(), cancellationToken);

    /// <summary>
    /// Writes the deployment's parameter values into Aspire's state, the input its deploy step reads them from (and keeps for the next update), and
    /// forgets the remembered provisioning. Both files: the flat legacy production.json and, since Aspire 13, production.json.migration whose
    /// CurrentState (a JSON string, sections nested) the legacy file is restored from.
    /// </summary>
    public static async Task PrepareStateAsync(Solution solution, IReadOnlyDictionary<string, string> parameters, CancellationToken cancellationToken)
    {
        var path = StatePath(solution);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var flat = File.Exists(path) && JsonNode.Parse(await File.ReadAllTextAsync(path, cancellationToken)) is JsonObject existing ? existing : new JsonObject();
        foreach (var key in flat.Where(p => p.Key.StartsWith("Azure:Deployments:", StringComparison.Ordinal) || (p.Key.StartsWith("Parameters:", StringComparison.Ordinal) && p.Value?.ToString() == ""))
                     .Select(p => p.Key).ToList())
        {
            flat.Remove(key);
        }

        // an empty value counts as missing for Aspire and the publish would wait for it; without one the parameter starts empty (AddAzureEnvironment)
        foreach (var (name, value) in parameters)
        {
            if (value.Length == 0)
            {
                flat.Remove($"Parameters:{name}");
            }
            else
            {
                flat[$"Parameters:{name}"] = value;
            }
        }

        await File.WriteAllTextAsync(path, flat.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), cancellationToken);

        var migration = path + ".migration";
        if (File.Exists(migration) && JsonNode.Parse(await File.ReadAllTextAsync(migration, cancellationToken)) is JsonObject wrapper
            && wrapper["CurrentState"]?.GetValue<string>() is { } text && JsonNode.Parse(text) is JsonObject current)
        {
            (current["Azure"] as JsonObject)?.Remove("Deployments");
            var section = current["Parameters"] as JsonObject ?? (JsonObject)(current["Parameters"] = new JsonObject());
            foreach (var key in section.Where(p => p.Value?.ToString() == "").Select(p => p.Key).ToList())
            {
                section.Remove(key);
            }

            foreach (var (name, value) in parameters)
            {
                if (value.Length == 0)
                {
                    section.Remove(name);
                }
                else
                {
                    section[name] = value;
                }
            }

            wrapper["CurrentState"] = current.ToJsonString();
            await File.WriteAllTextAsync(migration, wrapper.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), cancellationToken);
        }
    }

    public static string[] DeployArgs(Solution solution, IReadOnlyDictionary<string, bool> tools) =>
    [
        "dotnet", "run", "--project", solution.Project("AppHost"), "--no-launch-profile", "-p:_AspireSuppressCliRunHook=true", "--",
        "--operation", "publish", "--step", "deploy", "--environment", "Production", "--Coworkee:Deploy:Target=azure",
        .. tools.Select(t => $"--Coworkee:Deploy:Tools:{t.Key}={(t.Value ? "true" : "false")}"),
    ];

    /// <summary>The account the Azure CLI uses for <paramref name="subscription"/> (or its default); null when it is not signed in.</summary>
    public static async Task<Account?> SignedInAsync(string? subscription)
    {
        var (exit, output) = await Shell.CaptureAsync([Az, "account", "show", "-o", "json", .. subscription is null ? Array.Empty<string>() : ["--subscription", subscription]]);
        if (exit != 0 || output.Length == 0)
        {
            return null;
        }

        // az account show answers from its cache; only a token proves the sign-in still holds (the cache drops it after a while)
        var json = JsonNode.Parse(output)!;
        var token = await Shell.CaptureAsync(Az, "account", "get-access-token", "--subscription", json["id"]!.GetValue<string>(), "--query", "expiresOn", "-o", "tsv");
        if (token.ExitCode != 0)
        {
            return null;
        }

        return new Account(json["user"]?["name"]?.GetValue<string>() ?? "?", json["id"]!.GetValue<string>(), json["name"]?.GetValue<string>() ?? "?", json["tenantId"]!.GetValue<string>());
    }

    /// <summary>
    /// The parameters of the published Bicep the deployment generates (administrator, certificates, push keys, secrets, mail): kept from the last
    /// deployment, else from the environment or asked for, else generated. Parameters the app host's own configuration has stay with it.
    /// </summary>
    public static async Task<Dictionary<string, string>> ParametersAsync(Solution solution, string published, Target target, string? adminEmail, CancellationToken cancellationToken)
    {
        var app = solution.Name.ToLowerInvariant();
        var names = Directory.EnumerateFiles(published, "*.bicep", SearchOption.AllDirectories)
            .SelectMany(f => ParameterLine().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value.Replace('_', '-')))
            .Where(n => n.StartsWith($"{app}-", StringComparison.Ordinal) && Generated(n))
            .Distinct().ToList();
        var path = SecretsPath(solution, target.Name);
        var kept = File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<string, string>>(await File.ReadAllTextAsync(path, cancellationToken)) ?? [] : [];

        // the keys of the compose .env (SHOP_ADMIN_EMAIL, ...): the same environment variables and questions as coworkee deploy compose
        static string Key(string name) => name.ToUpperInvariant().Replace('-', '_');
        var known = DeploySummary.Known(names.Select(Key), kept.ToDictionary(k => Key(k.Key), k => k.Value), Environment.GetEnvironmentVariable, adminEmail,
            Console.IsInputRedirected ? null : Ask);
        var generated = ComposeEnv.Generate(names.Select(Key).Where(k => known.GetValueOrDefault(k) is not { Length: > 0 }), solution.Name);
        var values = names.ToDictionary(n => n, n => known.GetValueOrDefault(Key(n)) is { Length: > 0 } value ? value : generated.GetValueOrDefault(Key(n), string.Empty));

        // a Container Apps secret cannot be empty: without a mail server the password is a placeholder and no mail is sent
        foreach (var name in values.Keys.Where(n => n.EndsWith("-smtp-password", StringComparison.Ordinal) && values[n].Length == 0).ToList())
        {
            values[name] = "none";
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(values, new JsonSerializerOptions { WriteIndented = true }), cancellationToken);
        await IgnoreSecretsAsync(solution, cancellationToken);
        return values;
    }

    // -key: n8n's encryption and API key, Open WebUI's secret key (Container Apps refuses an empty secret)
    internal static bool Generated(string name) =>
        name.EndsWith("-admin-email", StringComparison.Ordinal) || name.EndsWith("-password", StringComparison.Ordinal) || name.EndsWith("-secret", StringComparison.Ordinal)
        || name.EndsWith("-key", StringComparison.Ordinal)
        || name.EndsWith("-token", StringComparison.Ordinal) || name.EndsWith("-certificate", StringComparison.Ordinal) || name.Contains("-push-", StringComparison.Ordinal)
        || name.Contains("-smtp-", StringComparison.Ordinal);

    // the generated values never go into the repository
    private static async Task IgnoreSecretsAsync(Solution solution, CancellationToken cancellationToken)
    {
        const string Line = ".coworkee/deployments/*.secrets.json";
        var gitignore = Path.Combine(solution.Root, ".gitignore");
        var text = File.Exists(gitignore) ? await File.ReadAllTextAsync(gitignore, cancellationToken) : string.Empty;
        if (!text.Contains(Line, StringComparison.Ordinal))
        {
            await File.AppendAllTextAsync(gitignore, $"{(text.Length == 0 || text.EndsWith('\n') ? string.Empty : "\n")}{Line}\n", cancellationToken);
        }
    }

    // Container Apps keeps an app's old revision until its new one is ready. A one-replica app with files on a share (Loki, SigNoz) never gets ready
    // while the old revision still writes them (Loki fails removing the WAL the old one holds), so the old revisions stop and the newest starts again
    private static async Task HandOverAsync(Target target, Account account)
    {
        var (_, apps) = await Shell.CaptureAsync(Az, "containerapp", "list", "-g", target.ResourceGroup, "--subscription", account.SubscriptionId,
            "--query", "[?properties.template.scale.maxReplicas==`1` && properties.template.volumes].name", "-o", "tsv");
        foreach (var app in apps.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var (_, revisions) = await Shell.CaptureAsync(Az, "containerapp", "revision", "list", "-n", app, "-g", target.ResourceGroup, "--subscription", account.SubscriptionId,
                "--query", "[?properties.active].{name:name, created:properties.createdTime}", "-o", "json");
            if (Superseded(revisions) is not { Old.Length: > 0, Newest: { } newest } superseded)
            {
                continue;
            }

            Console.WriteLine($"{app}: stopping {string.Join(", ", superseded.Old)}, then starting {newest} again");
            foreach (var revision in superseded.Old.Append(newest))
            {
                await Revision("deactivate", revision);
            }

            await Revision("activate", newest);

            Task Revision(string action, string revision) => Shell.CaptureAsync(Az, "containerapp", "revision", action, "-n", app, "--revision", revision,
                "-g", target.ResourceGroup, "--subscription", account.SubscriptionId);
        }
    }

    /// <summary>The active revisions (az's name and created) other than the newest, and the newest.</summary>
    internal static (string[] Old, string? Newest) Superseded(string activeRevisions)
    {
        var revisions = (JsonNode.Parse(activeRevisions.Length == 0 ? "[]" : activeRevisions)?.AsArray() ?? [])
            .Select(r => (Name: r!["name"]!.GetValue<string>(), Created: DateTimeOffset.Parse(r["created"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture)))
            .OrderByDescending(r => r.Created).ToList();
        return revisions.Count == 0 ? ([], null) : ([.. revisions.Skip(1).Select(r => r.Name)], revisions[0].Name);
    }

    // the migrations are a Container Apps job; the services wait for the schema (the auth server keeps trying to seed its clients)
    private static async Task<bool> MigrateAsync(Solution solution, Target target, Account account, CancellationToken cancellationToken)
    {
        var job = $"{solution.Name.ToLowerInvariant()}-migrations";
        var (exit, execution) = await Shell.CaptureAsync(Az, "containerapp", "job", "start", "-n", job, "-g", target.ResourceGroup, "--subscription", account.SubscriptionId,
            "--query", "name", "-o", "tsv");
        if (exit != 0 || execution.Length == 0)
        {
            Console.Error.WriteLine($"The migrations job {job} could not be started: az containerapp job start -n {job} -g {target.ResourceGroup}");
            return false;
        }

        Console.WriteLine($"Migrations: {execution}");
        for (var waited = TimeSpan.Zero; waited < TimeSpan.FromMinutes(20); waited += TimeSpan.FromSeconds(15))
        {
            var (_, status) = await Shell.CaptureAsync(Az, "containerapp", "job", "execution", "show", "-n", job, "-g", target.ResourceGroup, "--subscription", account.SubscriptionId,
                "--job-execution-name", execution, "--query", "properties.status", "-o", "tsv");
            switch (status)
            {
                case "Succeeded":
                    Console.WriteLine("Migrations done.");
                    return true;
                case "Failed" or "Stopped" or "Degraded":
                    Console.Error.WriteLine($"The migrations ended {status}: az containerapp logs show -n {job} -g {target.ResourceGroup} --type console");
                    return false;
            }

            await Task.Delay(TimeSpan.FromSeconds(15), cancellationToken);
        }

        Console.Error.WriteLine("The migrations did not finish within 20 minutes.");
        return false;
    }

    private static async Task<SortedDictionary<string, string>> AddressesAsync(Target target, Account account)
    {
        var (_, output) = await Shell.CaptureAsync(Az, "containerapp", "list", "-g", target.ResourceGroup, "--subscription", account.SubscriptionId,
            "--query", "[?properties.configuration.ingress.external].{name:name, fqdn:properties.configuration.ingress.fqdn}", "-o", "json");
        var urls = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var app in JsonNode.Parse(output.Length == 0 ? "[]" : output)!.AsArray())
        {
            urls[app!["name"]!.GetValue<string>()] = $"https://{app["fqdn"]!.GetValue<string>()}";
        }

        return urls;
    }

    /// <summary>
    /// The Aspire dashboard, when the published Bicep deploys it (Aspire's environment component <c>aspire-dashboard</c>, on unless <c>WithDashboard(false)</c>):
    /// <c>https://aspire-dashboard.ext.{default domain}</c>, the domain every external app's address ends with.
    /// </summary>
    internal static void AddDashboard(IDictionary<string, string> urls, string published)
    {
        var deployed = Directory.Exists(published) && Directory.EnumerateFiles(published, "*.bicep", SearchOption.AllDirectories)
            .Any(f => File.ReadAllText(f).Contains("componentType: 'AspireDashboard'", StringComparison.Ordinal));
        if (deployed && urls.Values.Select(u => new Uri(u).Host).FirstOrDefault(h => h.Contains('.')) is { } host)
        {
            urls[Deployments.DashboardKey] = $"https://aspire-dashboard.ext.{host[(host.IndexOf('.') + 1)..]}";
        }
    }

    private static bool Confirm(string question)
    {
        Console.Write(question);
        return Console.ReadLine()?.Trim().ToLowerInvariant() is "y" or "yes" or "j" or "ja";
    }

    private static string? Ask(string key)
    {
        Console.Write($"{key} (empty to skip): ");
        return Console.ReadLine()?.Trim();
    }

    [GeneratedRegex(@"^param ([a-z0-9_]+?)_value string", RegexOptions.Multiline)]
    private static partial Regex ParameterLine();
}
