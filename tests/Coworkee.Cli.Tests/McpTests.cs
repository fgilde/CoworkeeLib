using System.IO.Pipelines;
using System.Text.Json;
using System.Text.RegularExpressions;
using Coworkee.Cli.Mcp;
using Coworkee.Cli.Spec;
using Microsoft.Extensions.Hosting;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Coworkee.Cli.Tests;

public sealed class McpTests : IAsyncLifetime
{
    private readonly List<(string[] Args, string Directory)> _runs = [];
    private IHost _server = null!;
    private McpClient _client = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var toServer = new Pipe();
        var toClient = new Pipe();
        _server = McpServerHost.Build((args, directory, _) =>
        {
            _runs.Add(([.. args], directory));
            return Task.FromResult(new CliRun(0, "done"));
        }, toServer.Reader.AsStream(), toClient.Writer.AsStream());
        await _server.StartAsync(Ct);
        _client = await McpClient.CreateAsync(new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream()), cancellationToken: Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await _client.DisposeAsync();
        await _server.StopAsync();
        _server.Dispose();
    }

    [Fact]
    public async Task Lists_every_tool_with_a_description_and_the_instructions()
    {
        var tools = await _client.ListToolsAsync(cancellationToken: Ct);

        tools.Select(t => t.Name).ShouldBe(
            ["list_options", "get_spec_schema", "get_spec_example", "validate_spec", "create_app", "add_module", "add_entity", "remove_module", "remove_entity", "add_property", "change_property", "remove_property", "import_entities", "add_migration", "add_seed", "add_option", "run_doctor", "update_packages", "search_docs"],
            ignoreOrder: true);
        tools.ShouldAllBe(t => !string.IsNullOrWhiteSpace(t.Description));
        // coworkee mcp --help names every tool, and list_options every group it may filter by
        tools.ShouldAllBe(t => Commands.McpCommand.Help.Contains(t.Name));
        var group = tools.Single(t => t.Name == "list_options").JsonSchema.GetProperty("properties").GetProperty("group").GetProperty("description").GetString()!;
        OptionCatalog.All.Select(o => o.Group).Distinct().ShouldAllBe(g => group.Contains(g));
        tools.Single(t => t.Name == "create_app").JsonSchema.GetRawText().ShouldNotContain("templateSource");
        _client.ServerInfo.Name.ShouldBe("coworkee");
        _client.ServerInstructions!.ShouldContain("create_app");
        _client.ServerInstructions!.ShouldContain("remove_property");
        tools.Where(t => t.Name.StartsWith("remove_", StringComparison.Ordinal)).ShouldAllBe(t => t.ProtocolTool.Annotations!.DestructiveHint == true);
        tools.Where(t => t.Name.EndsWith("_property", StringComparison.Ordinal) || t.Name.StartsWith("remove_", StringComparison.Ordinal))
            .ShouldAllBe(t => t.Description!.Contains("dryRun") && t.Description.Contains("migration"));
    }

    [Fact]
    public async Task Read_tools_answer_with_the_catalog_schema_example_and_validation()
    {
        JsonDocument.Parse(await CallAsync("list_options", new() { ["group"] = "Modules" })).RootElement.EnumerateArray()
            .ShouldAllBe(o => o.GetProperty("group").GetString() == "Modules");
        (await CallAsync("get_spec_schema")).ShouldContain("\"eventBus\"");
        SpecValidator.Validate(SpecJson.Read(await CallAsync("get_spec_example"))).ShouldBeEmpty();
        (await CallAsync("validate_spec", new() { ["spec"] = SpecJson.Write(SpecJson.Example()) })).ShouldBe("ok");
        (await CallAsync("validate_spec", new() { ["spec"] = """{ "name": "1" }""" })).ShouldStartWith("name:");
        (await CallAsync("validate_spec", new() { ["spec"] = "{" })).ShouldStartWith("The spec is not valid JSON");
        _runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task Create_app_runs_coworkee_new_with_a_spec_whose_files_are_absolute()
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.File("logo.svg"), "<svg/>");

        var result = await CallAsync("create_app", new()
        {
            ["directory"] = folder.Path,
            ["name"] = "Crm",
            ["options"] = new Dictionary<string, string> { ["chat"] = "false", ["logo"] = "logo.svg" },
        });

        result.ShouldBe("exit code 0\ndone");
        var (args, directory) = _runs.Single();
        directory.ShouldBe(folder.Path);
        args[..2].ShouldBe(["new", "--spec"]);
        args[3..].ShouldBe(["-o", Path.Combine(folder.Path, "Crm")]);
        Path.GetDirectoryName(args[2]).ShouldBe(folder.Path);
        File.Exists(args[2]).ShouldBeFalse();
        (await CallAsync("create_app", new() { ["directory"] = folder.Path, ["name"] = "Crm", ["options"] = new Dictionary<string, string> { ["logo"] = "../logo.svg" } })).ShouldContain("inside the folder");
        (await CallAsync("create_app", new() { ["directory"] = folder.Path, ["spec"] = """{ "name": "Crm", "output": "../elsewhere" }""" })).ShouldStartWith("output:");
        (await CallAsync("create_app", new() { ["directory"] = folder.Path, ["name"] = "1x" })).ShouldStartWith("name:");
        _runs.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Change_tools_run_the_matching_commands_in_the_app_folder()
    {
        await CallAsync("add_module", new() { ["directory"] = "app", ["module"] = "Sales", ["entity"] = "Order", ["properties"] = new[] { "Number:string:required:50", "Total:decimal" }, ["clientEntity"] = true, ["mapping"] = "Mapperly" });
        await CallAsync("add_entity", new() { ["directory"] = "app", ["module"] = "Sales", ["entity"] = "Invoice", ["plural"] = "Invoices", ["codegen"] = true });
        await CallAsync("import_entities", new() { ["directory"] = "app", ["from"] = "db", ["source"] = "shop.db", ["module"] = "Legacy", ["tables"] = new[] { "orders", "customers" }, ["dryRun"] = true, ["codegen"] = true });
        await CallAsync("add_migration", new() { ["directory"] = "app", ["name"] = "AddSales" });
        await CallAsync("add_seed", new() { ["directory"] = "app", ["name"] = "StandardTags", ["module"] = "Sales", ["host"] = true, ["environment"] = "Deployment" });
        await CallAsync("add_option", new() { ["directory"] = "app", ["options"] = new[] { "eventBus", "rabbitMq" }, ["dryRun"] = true });
        await CallAsync("add_option", new() { ["directory"] = "app", ["options"] = new[] { "chat" }, ["remove"] = true });
        await CallAsync("update_packages", new() { ["directory"] = "app", ["prerelease"] = true });
        await CallAsync("run_doctor", new() { ["directory"] = "app" });
        await CallAsync("remove_module", new() { ["directory"] = "app", ["module"] = "Legacy", ["dryRun"] = true });
        await CallAsync("remove_entity", new() { ["directory"] = "app", ["module"] = "Sales", ["entity"] = "Invoice" });
        await CallAsync("add_property", new() { ["directory"] = "app", ["module"] = "Sales", ["entity"] = "Order", ["property"] = "Status:enum=OrderStatus", ["enums"] = new[] { "OrderStatus=Open,Paid" }, ["dryRun"] = true });
        await CallAsync("change_property", new() { ["directory"] = "app", ["module"] = "Sales", ["entity"] = "Order", ["property"] = "Total:money:required" });
        await CallAsync("remove_property", new() { ["directory"] = "app", ["module"] = "Sales", ["entity"] = "Order", ["name"] = "Total", ["dryRun"] = true });

        _runs.Select(r => r.Directory).ShouldAllBe(d => d == "app");
        _runs.Select(r => string.Join(' ', r.Args)).ShouldBe(
        [
            "module add Sales --entity Order --property Number:string:required:50 --property Total:decimal --client-entity --mapping Mapperly",
            "entity add Sales Invoice --plural Invoices --codegen",
            "entity import shop.db --from db --module Legacy --tables orders,customers --dry-run --codegen",
            "migrations add AddSales",
            "seed add StandardTags --module Sales --host --deployment",
            "add eventBus rabbitMq --dry-run",
            "remove chat",
            "update --prerelease",
            "doctor",
            "module remove Legacy --dry-run",
            "entity remove Sales Invoice",
            "entity property add Sales Order Status:enum=OrderStatus --enum OrderStatus=Open,Paid --dry-run",
            "entity property change Sales Order Total:money:required",
            "entity property remove Sales Order Total --dry-run",
        ]);
        _runs.Select(r => r.Args).ShouldAllBe(args => CliApp.Build().Parse(args).Errors.Count == 0);
    }

    [Fact]
    public void Offline_docs_list_the_pages_of_the_navigation()
    {
        var nav = File.ReadAllText(Path.Combine(Dotnet.RepositoryRoot(), "website", "mkdocs.yml")).ReplaceLineEndings("\n").Split("\nnav:\n")[1];
        var pages = Regex.Matches(nav, @"-\s+[^:\n]+:\s+(\S+)\.md").Select(m => m.Groups[1].Value == "index" ? string.Empty : m.Groups[1].Value + "/");

        DocsSearch.Pages.Select(p => p.Path).ShouldBe(pages);
        DocsSearch.Offline(["entities"]).ShouldContain("ui/client-entities/");
    }

    [Fact]
    public async Task Docs_search_ranks_the_page_about_the_query_first_and_falls_back_to_titles_offline()
    {
        const string Index = """
            { "docs": [
              { "location": "reference/packages/", "title": "Packages", "text": "<code>client</code> client client entities entities entities client" },
              { "location": "ui/client-entities/", "title": "Client entities", "text": "A client entity is an OData set the browser keeps." },
              { "location": "de/ui/client-entities/", "title": "Client-Entities", "text": "client entities" }
            ] }
            """;
        using var online = new HttpClient(new Answer(_ => new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(Index) }));
        using var offline = new HttpClient(new Answer(_ => throw new HttpRequestException("offline")));

        var result = await DocsSearch.SearchAsync("client entities", online, Ct);

        result.Split('\n')[0].ShouldBe("Client entities - https://framework.coworkee.de/ui/client-entities/");
        result.ShouldNotContain("/de/ui");
        result.ShouldNotContain("<code>");
        (await DocsSearch.SearchAsync("client entities", offline, Ct)).ShouldContain("pages by title");
        (await DocsSearch.SearchAsync("   ", online, Ct)).ShouldBe("Give words to search for.");
        DocsSearch.Score("Title", "text", string.Empty, [string.Empty]).ShouldBe(0);
    }

    [Fact]
    public async Task Docs_hits_carry_title_url_and_snippet()
    {
        var requests = 0;
        using var online = new HttpClient(new Answer(_ =>
        {
            requests++;
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent("""{ "docs": [ { "location": "ui/data-table/", "title": "Data tables", "text": "<p>The data table pages, sorts and filters.</p>" } ] }"""),
            };
        }));
        using var offline = new HttpClient(new Answer(_ => throw new HttpRequestException("offline")));

        var hits = await DocsSearch.HitsAsync("data table", online, Ct);
        await DocsSearch.HitsAsync("filters", online, Ct);

        hits.ShouldBe([new Coworkee.Ide.DocsHit("Data tables", "https://framework.coworkee.de/ui/data-table/", "The data table pages, sorts and filters.")]);
        requests.ShouldBe(1);
        var pages = await DocsSearch.HitsAsync("entities", offline, Ct);
        pages.ShouldContain(new Coworkee.Ide.DocsHit("Client entities", "https://framework.coworkee.de/ui/client-entities/", string.Empty));
        pages.ShouldAllBe(h => h.Url.StartsWith(DocsSearch.Site));
        (await DocsSearch.HitsAsync("  ", offline, Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Child_processes_get_no_input_and_die_with_their_children_when_cancelled()
    {
        var reader = OperatingSystem.IsWindows() ? new[] { "cmd", "/c", "sort" } : ["cat"];
        (await McpServerHost.RunAsync(reader, Path.GetTempPath(), Ct).WaitAsync(TimeSpan.FromSeconds(20), Ct)).ExitCode.ShouldBe(0);

        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
        var sleeper = OperatingSystem.IsWindows() ? new[] { "cmd", "/c", "ping -n 30 127.0.0.1 > nul" } : ["sh", "-c", "sleep 30"];
        var started = DateTime.UtcNow;

        await Should.ThrowAsync<OperationCanceledException>(() => McpServerHost.RunAsync(sleeper, Path.GetTempPath(), cancel.Token));

        (DateTime.UtcNow - started).ShouldBeLessThan(TimeSpan.FromSeconds(15));
    }

    [Fact]
    public void Every_tool_says_whether_it_only_reads()
    {
        // a new tool without ReadOnly = true or false fails here: --read-only must never offer it by accident
        var undeclared = typeof(CoworkeeMcpTools).GetMethods()
            .Select(m => m.GetCustomAttributesData().SingleOrDefault(a => a.AttributeType == typeof(ModelContextProtocol.Server.McpServerToolAttribute)))
            .OfType<System.Reflection.CustomAttributeData>()
            .Where(a => !a.NamedArguments.Any(n => n.MemberName == nameof(ModelContextProtocol.Server.McpServerToolAttribute.ReadOnly)))
            .Select(a => a.NamedArguments.Single(n => n.MemberName == "Name").TypedValue.Value);
        undeclared.ShouldBeEmpty();
        Commands.McpCommand.ReadOnlyTools.ShouldBe(["list_options", "get_spec_schema", "get_spec_example", "validate_spec", "run_doctor", "search_docs"], ignoreOrder: true);
        Commands.McpCommand.Help.ShouldContain("--read-only");
    }

    [Fact]
    public async Task The_read_only_server_offers_and_runs_only_the_tools_that_write_nothing()
    {
        var toServer = new Pipe();
        var toClient = new Pipe();
        var runs = new List<string[]>();
        using var server = McpServerHost.Build((args, _, _) =>
        {
            runs.Add([.. args]);
            return Task.FromResult(new CliRun(0, "done"));
        }, toServer.Reader.AsStream(), toClient.Writer.AsStream(), readOnly: true);
        await server.StartAsync(Ct);
        await using var client = await McpClient.CreateAsync(new StreamClientTransport(toServer.Writer.AsStream(), toClient.Reader.AsStream()), cancellationToken: Ct);

        (await client.ListToolsAsync(cancellationToken: Ct)).Select(t => t.Name).ShouldBe(Commands.McpCommand.ReadOnlyTools, ignoreOrder: true);
        client.ServerInstructions!.ShouldNotContain("create_app");
        await Should.ThrowAsync<ModelContextProtocol.McpException>(() =>
            client.CallToolAsync("remove_module", new Dictionary<string, object?> { ["directory"] = "C:/apps/Shop", ["module"] = "Sales" }, cancellationToken: Ct).AsTask());
        await Should.ThrowAsync<ModelContextProtocol.McpException>(() =>
            client.CallToolAsync("create_app", new Dictionary<string, object?> { ["directory"] = "C:/apps", ["name"] = "Shop" }, cancellationToken: Ct).AsTask());
        runs.ShouldBeEmpty();
        (await client.CallToolAsync("run_doctor", cancellationToken: Ct)).IsError.ShouldNotBe(true);
        runs.ShouldBe([["doctor"]]);
        await server.StopAsync(Ct);
    }

    private sealed class Answer(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(answer(request));
    }

    private async Task<string> CallAsync(string tool, Dictionary<string, object?>? arguments = null)
    {
        var result = await _client.CallToolAsync(tool, arguments, cancellationToken: Ct);
        return string.Concat(result.Content.OfType<TextContentBlock>().Select(c => c.Text));
    }
}
