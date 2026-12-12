using System.Security.Claims;
using System.Text.Json;
using Bunit;
using Coworkee.Client.Blazor.Ai;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Pages.Admin;
using Coworkee.Client.Blazor.Pdf;
using Coworkee.Contracts.Chat;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Mailing;
using Coworkee.Contracts.Pdf;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using NSubstitute;
using Gadget = Coworkee.Client.Blazor.Tests.DataTableStateTests.Gadget;

namespace Coworkee.Client.Blazor.Tests;

// the assistant's steps one after the other, as a turn runs them: each next call works on the page the one before opened
public sealed class AssistantChainTests : ClientTestBase
{
    private const string ProductsView = "Catalog.Products.View";
    private static readonly FacetOptionDto Tools = new(JsonSerializer.SerializeToElement("Tools"), "Tools", true, 1, "Category eq 'Tools'");
    private static readonly FacetGroupDto Category = new("Category", "Category", "Category", FacetKind.CheckboxList, FacetOperator.Or, [Tools], true, 0);
    private readonly IPdfApi _pdf = Substitute.For<IPdfApi>();
    private readonly BunitJSModuleInterop _guide;
    private readonly IRenderedComponent<MudDialogProvider> _dialogs;

    public AssistantChainTests()
    {
        foreach (var page in LibraryPages.All)
        {
            Services.AddSingleton(page);
        }

        Services.AddSingleton<INavigationContributor>(new LayoutCustomizationTests.StaticNavigation(
            new CoworkeeNavItem("Products", "/catalog/products", Icons.Material.Outlined.Inventory, ProductsView, Group: "Catalog")));
        Services.AddOptions<NavigationMenuOptions>();
        Services.AddSingleton<IODataClient>(new SlowFacets(new FakeODataClient()
            .With("Gadgets", new Gadget(Guid.CreateVersion7(), "Drill", "Tools"), new Gadget(Guid.CreateVersion7(), "Lamp", "Light")).WithFacets(Category)));
        var views = Substitute.For<ITableViewStore>();
        views.GetAsync(default!).ReturnsForAnyArgs([]);
        Services.AddSingleton(views);
        Services.AddSingleton(_pdf);
        Services.AddScoped<PdfExports>();
        _pdf.GetStatusAsync(default).ReturnsForAnyArgs(new PdfStatusDto(true, []));
        _pdf.GetTemplatesAsync(default).ReturnsForAnyArgs([new PdfTemplateSummaryDto("Ops.Note", "Delivery note", PdfTemplateKind.Document, false, false, DateTimeOffset.UtcNow)]);
        _pdf.GetTemplateAsync(default!, default).ReturnsForAnyArgs(new PdfTemplateDto("Ops.Note", "Delivery note", PdfTemplateKind.Document, "<h1>{{ number }}</h1>", null, null,
            PdfPageSettings.Default, "{}", false, false, [new MailVariableDto("number", "string", "R-1", false)]));
        AddAuthorization().SetAuthorized("Ada").SetClaims(new Claim("sub", Guid.NewGuid().ToString())).SetPolicies(
            Security.PermissionPolicy.For(ProductsView), Security.PermissionPolicy.For(PdfPermissions.Templates.Manage), Security.PermissionPolicy.For(ChatPermissions.Use));
        _guide = JSInterop.SetupModule(GuideSpotlight.Module);
        Render<MudPopoverProvider>();
        _dialogs = Render<MudDialogProvider>();
    }

    private static CancellationToken Ct => Xunit.TestContext.Current.CancellationToken;

    private async Task<JsonElement> RunAsync(string name, string arguments)
    {
        var result = await Services.GetServices<IAssistantClientAction>().Single(a => a.Name == name).RunAsync(JsonDocument.Parse(arguments).RootElement, Ct);
        return JsonSerializer.SerializeToElement(result.Answer, Contracts.CoworkeeJson.Web);
    }

    private string Address => "/" + Services.GetRequiredService<NavigationManager>().ToBaseRelativePath(Services.GetRequiredService<NavigationManager>().Uri);

    [Fact]
    public async Task Navigate_then_set_table_state_by_facet_label_on_the_page_just_opened()
    {
        Render<Pages>();

        (await RunAsync("navigate", """{"href":"/catalog/products"}""")).GetProperty("status").GetString().ShouldBe("opened");
        // the list registers and loads its facets a moment after the page opened
        var answer = await RunAsync("set_table_state", """{"facets":[{"group":"category","values":["tools"]}]}""");

        answer.GetProperty("status").GetString().ShouldBe("applied");
        Services.GetRequiredService<AssistantSurface>().Tables.ShouldHaveSingleItem().State.Facets.ShouldHaveSingleItem().Label.ShouldBe("Tools");
    }

    [Fact]
    public async Task The_link_of_a_direct_chat_opens_that_chat()
    {
        // the server answers open_direct_chat with the link of the conversation ([EntityPage] of ChatConversationDto)
        var id = Guid.NewGuid();
        var link = typeof(ChatConversationDto).GetCustomAttributes(typeof(Contracts.EntityPageAttribute), false).Cast<Contracts.EntityPageAttribute>().Single().Template
            .Replace("{Id}", id.ToString(), StringComparison.Ordinal);

        var answer = await RunAsync("navigate", JsonSerializer.Serialize(new { href = link }));

        answer.GetProperty("status").GetString().ShouldBe("opened");
        Address.ShouldBe($"/chat?c={id}");
    }

    [Fact]
    public async Task A_saved_document_template_opens_from_its_link_and_is_highlighted_in_the_list_and_on_its_page()
    {
        var pages = Render<Pages>();
        var show = _guide.Setup<bool>("show", _ => true);
        show.SetResult(true);
        // the link the server gives save_pdf_template ([EntityPage("/admin/pdf/templates/{Key}")], checked in Coworkee.Pdf.Tests)
        const string link = "/admin/pdf/templates/Ops.Note";

        // in the list: the user is there and did not ask to go, so the row is shown
        (await RunAsync("navigate", """{"href":"/admin/pdf/templates"}""")).GetProperty("status").GetString().ShouldBe("opened");
        pages.WaitForAssertion(() => pages.Find("[data-guide-table='pdf-templates'] tr.cw-guide-row-Ops-Note"));
        (await RunAsync("highlight", """{"target":"row:pdf-templates:Ops.Note","text":"Your new template"}""")).GetProperty("status").GetString().ShouldBe("shown");
        // then its own page
        (await RunAsync("navigate", JsonSerializer.Serialize(new { href = link }))).GetProperty("status").GetString().ShouldBe("opened");
        Address.ShouldEndWith("/admin/pdf/templates/Ops.Note");
        pages.WaitForAssertion(() => pages.Find("[data-guide='record:pdf-templates:Ops.Note']"));
        (await RunAsync("highlight", """{"target":"record:pdf-templates:Ops.Note","text":"Here it is"}""")).GetProperty("status").GetString().ShouldBe("shown");
        (await RunAsync("read_page", "{}")).GetProperty("record").GetProperty("id").GetString().ShouldBe("Ops.Note");
        show.Invocations.Select(i => i.Arguments[0]).ShouldBe(["row:pdf-templates:Ops.Note", "record:pdf-templates:Ops.Note"]);
    }

    [Fact]
    public async Task Show_me_how_opens_the_prefilled_create_dialog_of_the_document_templates()
    {
        Render<Pages>();

        (await RunAsync("navigate", """{"href":"/admin/pdf/templates"}""")).GetProperty("status").GetString().ShouldBe("opened");
        var answer = await RunAsync("open_create", """{"values":{"Key":"Ops.Receipt","DisplayName":"Receipt"}}""");

        answer.GetProperty("status").GetString().ShouldBe("opened");
        _dialogs.WaitForAssertion(() => InputByLabel(_dialogs.Find("form"), "Key").GetAttribute("value").ShouldBe("Ops.Receipt"));
        await _pdf.DidNotReceiveWithAnyArgs().SaveTemplateAsync(default!, default!, default);
    }

    // the pages of the app by address, as the router renders them
    private sealed class Pages : ComponentBase, IDisposable
    {
        [Inject] private NavigationManager Nav { get; set; } = null!;

        protected override void OnInitialized() => Nav.LocationChanged += Changed;

        public void Dispose() => Nav.LocationChanged -= Changed;

        private void Changed(object? sender, LocationChangedEventArgs e) => InvokeAsync(StateHasChanged);

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            var path = new Uri(Nav.Uri).AbsolutePath.TrimEnd('/');
            if (path == "/catalog/products")
            {
                builder.OpenComponent<CoworkeeDataTable<Gadget>>(0);
                builder.AddAttribute(1, nameof(CoworkeeDataTable<Gadget>.EntitySet), "Gadgets");
                builder.AddAttribute(2, nameof(CoworkeeDataTable<Gadget>.Columns), DataTableStateTests.Columns());
                builder.CloseComponent();
            }
            else if (path.EndsWith("/admin/pdf/templates", StringComparison.Ordinal))
            {
                builder.OpenComponent<PdfTemplates>(3);
                builder.CloseComponent();
            }
            else if (path.Contains("/admin/pdf/templates/", StringComparison.Ordinal))
            {
                builder.OpenComponent<PdfTemplateDetail>(4);
                builder.SetKey(path);
                builder.AddAttribute(5, nameof(PdfTemplateDetail.Key), Uri.UnescapeDataString(path[(path.LastIndexOf('/') + 1)..]));
                builder.CloseComponent();
            }
        }
    }

    // the facets come a moment after the rows, as from a server
    private sealed class SlowFacets(IODataClient inner) : IODataClient
    {
        public async Task<ODataPage<T>> QueryAsync<T>(string entitySet, ODataQuery query, CancellationToken cancellationToken = default)
        {
            if (query.Facets)
            {
                await Task.Delay(300, cancellationToken);
            }

            return await inner.QueryAsync<T>(entitySet, query, cancellationToken);
        }
    }
}
