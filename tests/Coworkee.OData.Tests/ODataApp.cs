using System.Net.Http.Json;
using Coworkee.Application.Messaging;
using Coworkee.AspNetCore;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Modularity;
using Coworkee.Core.Security;
using Coworkee.Identity;
using Coworkee.Identity.Setup;
using Coworkee.OData.GlobalSearch;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

[assembly: AssemblyFixture(typeof(Coworkee.OData.Tests.ODataApp))]
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]

namespace Coworkee.OData.Tests;

public sealed class ODataApp : DatabaseFixture
{
    public const string ViewGadgets = "Gadgets.View";

    public const string SeeCategories = "Gadgets.Categories";

    public const string ViewBins = "Gadgets.Bins";

    public WebApplication App { get; private set; } = null!;

    /// <summary>Takes the export mails instead of the Mailing module.</summary>
    public RecordingExportMailer Mails { get; } = new();

    public FakePdfWriter Pdf { get; } = new();

    /// <summary>Takes the invitations of imported users instead of the Account module.</summary>
    public RecordingInvitations Invitations { get; } = new();

    /// <summary>The warnings the app logged.</summary>
    public RecordingLoggerProvider Logs { get; } = new();

    /// <summary>The SQL statements the app ran.</summary>
    public CommandRecorder Commands { get; } = new();

    // the tables of sets added at runtime (RuntimeSets) come and go while the tests run; each of those tests resets its own
    protected override string[] SchemasToExclude => [RuntimeSets.SpikeDbContext.Schema];

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        App = Build();
        await using (var scope = App.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<GadgetDbContext>().Database.EnsureCreatedAsync();
            await scope.ServiceProvider.GetRequiredService<ParcelDbContext>().GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
        }

        App.UseCoworkee();
        await App.StartAsync();
    }

    /// <summary>A second app on the same database with other settings, e.g. options the shared app keeps for all tests.</summary>
    public async Task<WebApplication> StartAnotherAsync(IReadOnlyDictionary<string, string> settings)
    {
        var app = Build(settings);
        app.UseCoworkee();
        await app.StartAsync();
        return app;
    }

    private WebApplication Build(IReadOnlyDictionary<string, string>? settings = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["Coworkee:SetupToken"] = "token";
        builder.Configuration["ConnectionStrings:test"] = ConnectionString;
        builder.Configuration["Coworkee:Jobs:ConnectionStringName"] = "test";
        builder.Configuration["Coworkee:Jobs:RunServer"] = "false";
        builder.Configuration["Coworkee:OData:BackgroundExportRows"] = "5";
        builder.Configuration["Coworkee:Database:Provider"] = Provider;
        // before the modules: they read some settings while they register (Test:PumpFacetRows)
        foreach (var (key, value) in settings ?? new Dictionary<string, string>())
        {
            builder.Configuration[key] = value;
        }

        builder.AddCoworkee<GadgetModule>();
        builder.Services.AddTestAuthentication();
        builder.Logging.AddProvider(Logs);
        builder.Services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(Commands);
        builder.Services.AddSingleton(provider => new InlineBackgroundJobs.Root(provider));
        builder.Services.AddScoped<Coworkee.BackgroundJobs.IBackgroundJobs, InlineBackgroundJobs>();
        // the recorder, and what a real mailer does: it queues the mail in the context of the scope that mails
        builder.Services.AddScoped<Transfer.IExportMailer>(provider => new QueueingExportMailer(Mails, provider));
        builder.Services.AddSingleton<Transfer.IExportPdfWriter>(Pdf);
        builder.Services.AddSingleton<Coworkee.Identity.Users.IUserInvitations>(Invitations);
        builder.Services.AddSingleton<FakeGroupScope>();
        builder.Services.AddSingleton<Coworkee.Application.Groups.IGroupScope>(provider => provider.GetRequiredService<FakeGroupScope>());
        return builder.Build();
    }

    public override async ValueTask DisposeAsync()
    {
        await App.DisposeAsync();
        await base.DisposeAsync();
    }

    public async Task<SetupResultDto> SetupAsync()
    {
        await ResetAsync();
        var groups = App.Services.GetRequiredService<FakeGroupScope>();
        (groups.Stored, groups.Accessible, groups.Nodes, groups.Restriction) = ([], [FakeGroupScope.A, FakeGroupScope.B], [], null);
        CrateUnits.SeesAll = false;
        Mails.Sent.Clear();
        Mails.Fail = false;
        (Pdf.Available, Pdf.Documents, Pdf.Tables) = (false, false, new());
        (Invitations.CanSend, Invitations.Sent) = (true, new());
        Mails.During = null;
        (SleeperGate.During, SleeperGate.Closed) = (null, false);
        App.Services.GetRequiredService<SystemStateCache>().Reset();
        var response = await App.GetTestClient().PostAsJsonAsync("/api/v1/setup/complete",
            new CompleteSetupRequest("token", "Acme", "admin@acme.test", "Admin#12345", "Ada", "Admin"));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SetupResultDto>())!;
    }

    public HttpClient As(Guid userId, Guid tenantId) => App.GetTestClient().AsUser(userId, tenantId);

    /// <summary>
    /// The user's client on another OData route: <c>/odata/</c> in a request goes to <paramref name="route"/>, and the route's lower camel case names come
    /// back with an upper case first letter, so one test reads both routes alike.
    /// </summary>
    public HttpClient As(Guid userId, Guid tenantId, string route) => route == CoworkeeODataModule.RoutePrefix
        ? As(userId, tenantId)
        : new HttpClient(new OnRoute(route) { InnerHandler = App.GetTestServer().CreateHandler() }) { BaseAddress = App.GetTestClient().BaseAddress }.AsUser(userId, tenantId);

    private sealed class OnRoute(string route) : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var uri = request.RequestUri!;
            if (!uri.AbsolutePath.StartsWith("/odata/", StringComparison.Ordinal))
            {
                return await base.SendAsync(request, cancellationToken);
            }

            request.RequestUri = new UriBuilder(uri) { Path = $"/{route}/{uri.AbsolutePath["/odata/".Length..]}" }.Uri;
            var response = await base.SendAsync(request, cancellationToken);
            if (response.Content.Headers.ContentType?.MediaType != "application/json")
            {
                return response;
            }

            var body = System.Text.Json.Nodes.JsonNode.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            response.Content = new StringContent(Upper(body, top: true)?.ToJsonString() ?? "null", System.Text.Encoding.UTF8, "application/json");
            return response;
        }

        // the names of rows; annotations (@odata.count, @cn.facets) and the list's "value" stay
        private static System.Text.Json.Nodes.JsonNode? Upper(System.Text.Json.Nodes.JsonNode? node, bool top = false)
        {
            switch (node)
            {
                case System.Text.Json.Nodes.JsonObject row:
                    var copy = new System.Text.Json.Nodes.JsonObject();
                    foreach (var (key, value) in row.ToList())
                    {
                        row.Remove(key);
                        var name = key.StartsWith('@') || (top && key == "value") ? key : char.ToUpperInvariant(key[0]) + key[1..];
                        copy[name] = key.StartsWith('@') ? value : Upper(value);
                    }

                    return copy;
                case System.Text.Json.Nodes.JsonArray items:
                    var list = new System.Text.Json.Nodes.JsonArray();
                    foreach (var item in items.ToList())
                    {
                        items.Remove(item);
                        list.Add(Upper(item));
                    }

                    return list;
                default:
                    return node;
            }
        }
    }

    public async Task<T> InDbAsync<T>(Guid? tenantId, Func<GadgetDbContext, Task<T>> action)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, tenantId));
        await using var scope = App.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<GadgetDbContext>());
    }
}

public sealed class GadgetDbContext(DbContextOptions<GadgetDbContext> options, ICurrentUser currentUser, IEnumerable<IModelContributor> contributors)
    : CoworkeeDbContext(options, currentUser, contributors);

internal sealed class GadgetModelContributor : IModelContributor
{
    public void Apply(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Gadget>(gadget => gadget.ToTable("Gadgets"));
        modelBuilder.Entity<Widget>(widget => widget.ToTable("Widgets"));
        modelBuilder.Entity<HidingRow>(row => row.ToTable("HidingRows"));
        modelBuilder.Entity<Pump>(pump => pump.ToTable("Pumps"));
        modelBuilder.Entity<Part>(part => part.ToTable("Parts"));
        modelBuilder.Entity<Crate>(crate => crate.ToTable("Crates"));
        modelBuilder.Entity<Shelf>(shelf =>
        {
            shelf.ToTable("Shelves");
            shelf.HasMany(s => s.Bins).WithOne().HasForeignKey(b => b.ShelfId);
            shelf.HasOne(s => s.Featured).WithMany().HasForeignKey(s => s.FeaturedId).OnDelete(DeleteBehavior.NoAction);
        });
        modelBuilder.Entity<Bin>(bin => bin.ToTable("Bins"));
        modelBuilder.Entity<BinLabel>(label => label.ToTable("BinLabels"));
        modelBuilder.Entity<Locker>(locker => locker.ToTable("Lockers"));
        modelBuilder.Entity<Badge>(badge => badge.ToTable("Badges"));
        modelBuilder.Entity<Tray>(tray => tray.ToTable("Trays"));
        modelBuilder.Entity<Peg>(peg => peg.ToTable("Pegs"));
        modelBuilder.Entity<Sleeper>(sleeper => sleeper.ToTable("Sleepers"));
        modelBuilder.Entity<Coupon>(coupon => coupon.ToTable("Coupons").HasKey(c => c.Code));
        modelBuilder.Entity<Ticket>(ticket => ticket.ToTable("Tickets"));
        modelBuilder.Entity<Brand>(brand => brand.ToTable("Brands"));
        modelBuilder.Entity<Hook>(hook =>
        {
            hook.ToTable("Hooks");
            hook.HasOne(h => h.Spare).WithMany().HasForeignKey("SpareId").OnDelete(DeleteBehavior.NoAction);
            hook.HasOne(h => h.Main).WithMany().HasForeignKey(h => h.MainId).OnDelete(DeleteBehavior.NoAction);
            hook.OwnsOne(h => h.Front, m => m.HasOne(x => x.Bin).WithMany().HasForeignKey(x => x.BinId).OnDelete(DeleteBehavior.NoAction));
            hook.OwnsOne(h => h.Back, m => m.HasOne(x => x.Bin).WithMany().HasForeignKey(x => x.BinId).OnDelete(DeleteBehavior.NoAction));
        });
        modelBuilder.Entity<Labeled>(labeled =>
        {
            labeled.ToTable("Labeled");
            labeled.HasMany(l => l.Stickers).WithOne(s => s.Owner).HasForeignKey(s => s.OwnerId);
        });
        modelBuilder.Entity<Box>();
        modelBuilder.Entity<Bag>();
        modelBuilder.Entity<Sticker>(sticker => sticker.ToTable("Stickers"));
        modelBuilder.Entity<Country>(country => country.ToTable("Countries").HasKey(c => c.IsoCode));
        modelBuilder.Entity<Locket>(locket =>
        {
            locket.ToTable("Lockets");
            locket.Property(l => l.Note).HasField("_note");
            locket.Property(l => l.Code).HasField("_code");
        });
        modelBuilder.Entity<Ledger>(ledger => ledger.ToTable("Ledgers"));
        modelBuilder.Entity<Rank>(rank =>
        {
            rank.ToTable("Ranks").HasKey(r => r.Number);
            rank.Property(r => r.Number).ValueGeneratedNever();
        });
    }
}

internal sealed class GadgetPermissions : Coworkee.Application.Authorization.IPermissionDefinitionContributor
{
    public void Define(Coworkee.Application.Authorization.PermissionDefinitionContext context)
    {
        context.Group("Gadgets", "Gadgets").Add(ODataApp.ViewGadgets, "View gadgets").Add(ODataApp.SeeCategories, "See categories").Add(ODataApp.ViewBins, "View bins");
        // the Local copies list asks for it; the Settings module, which defines it in apps, is not part of these tests
        context.Group(Contracts.Settings.SettingsPermissions.GroupName, "Settings").Add(Contracts.Settings.SettingsPermissions.Manage, "Manage settings");
    }
}

[DependsOn(typeof(CoworkeeODataModule), typeof(CoworkeeIdentityModule))]
public sealed class GadgetModule : CoworkeeModule
{
    /// <summary>A request with this header has the parcel search start with the owner (<c>LeadFields</c>).</summary>
    public const string LeadSearchHeader = "X-Lead-Search";

    public override void ConfigureServices(ModuleServiceContext context)
    {
        context.Services.AddSingleton<IModelContributor, GadgetModelContributor>();
        // sets added while the app runs (RuntimeSets): only the hosts those tests start
        if (context.Configuration[RuntimeSets.SpikeSets.Setting] == "true")
        {
            RuntimeSets.SpikeSets.Register(context);
        }

        if (context.Configuration[RuntimeSets.RuntimeModelTests.GateSetting] == "true")
        {
            context.Services.Configure<Microsoft.AspNetCore.Mvc.MvcOptions>(o => o.Filters.Add(new RuntimeSets.RoutedGate()));
            context.Services.AddSingleton<IEntityDbContextSource, RuntimeSets.ModelBuildGate>();
        }

        if (context.Configuration[RuntimeSets.RuntimeModelTests.ComputedSetting] == "true")
        {
            context.Services.AddSingleton<Coworkee.OData.Computed.IODataComputedPropertySource, RuntimeSets.ExtraLabel>();
        }

        // the global search of sets added while the app runs (RuntimeConsumersTests): no provider until a test names one
        context.Services.AddSingleton<RuntimeSets.RuntimeSearch>();
        context.Services.AddSingleton<Coworkee.Application.GlobalSearch.IGlobalSearchProviderSource>(sp => sp.GetRequiredService<RuntimeSets.RuntimeSearch>());
        context.Services.AddSingleton<Coworkee.Application.Authorization.IPermissionDefinitionContributor, GadgetPermissions>();
        // the tests start many apps in one process (StartAnotherAsync), each with its own EF service provider
        context.Services.AddCoworkeeDbContext<GadgetDbContext>((provider, options) =>
            options.UseCoworkeeDatabase(provider.GetRequiredService<IConfiguration>(), "test")
                .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.CoreEventId.ManyServiceProvidersCreatedWarning)));
        context.Services.AddODataEntity<Gadget>("Gadgets", ODataApp.ViewGadgets, o => o.Hide(g => g.SerialCode).HideUnless(g => g.Category, ODataApp.SeeCategories).IndexedFields(g => g.Name, g => g.SerialCode));
        context.Services.AddScoped<IODataEntityFilter<Gadget>, HideSecretGadgets>();
        context.Services.AddGlobalSearch<Gadget>(s => s.Fields(g => g.Name, g => g.Category).Subtitle(g => g.Category).Page("/gadgets"));
        // a set whose clients send long filters: its own node limit (QueryLimitTests)
        context.Services.AddODataEntity<Widget>("Widgets", ODataApp.ViewGadgets, o => o.MaxNodeCount(1000));
        context.Services.ConfigureFacet<Widget>(w => w.Color, f => f.View = Contracts.Data.FacetView.Buttons);
        // a display set in code instead of [FacetDisplay] (FacetTests)
        context.Services.ConfigureFacet<Widget>(w => w.MadeAt, f => f.Display = "date-of-make");
        // a test sets the facet cap of the set itself (ODataEntityOptions.MaxFacetRows)
        context.Services.AddODataEntity<Pump>("Pumps", ODataApp.ViewGadgets, o =>
        {
            if (context.Configuration["Test:PumpFacetRows"] is { } rows)
            {
                o.MaxFacetRows(int.Parse(rows, System.Globalization.CultureInfo.InvariantCulture));
            }
        });
        context.Services.AddSingleton<Coworkee.OData.Computed.IODataComputedPropertySource, PumpSize>();
        context.Services.AddMessagingFromAssembly(typeof(GadgetModule).Assembly);
        context.Services.AddODataImport<AddGadgetCommand>("Gadgets");
        context.Services.AddODataEntity<Part>("Parts", ODataApp.ViewGadgets);
        context.Services.AddScoped<IODataEntityFilter<Widget>, HideSecretWidgets>();
        context.Services.AddODataChildFilter<Part, Widget>(p => p.Widget);
        context.Services.AddODataImport("Widgets", (Guid? id, WidgetRow row) => new SaveWidgetCommand(id, row), id => new DeleteWidgetCommand(id));
        context.Services.AddODataImport<AddPartCommand>("Parts");
        context.Services.AddODataEntity<HidingRow>("HidingRows", ODataApp.ViewGadgets);
        context.Services.AddODataEntity<Crate>("Crates", ODataApp.ViewGadgets);
        context.Services.AddScoped<IODataEntityFilter<Crate>, CratesOfActiveUnits>();
        context.Services.AddScoped<DataFilters.IGroupRowSource<Crate>, CrateUnits>();
        context.Services.AddGlobalSearch<Crate>(s => s.Fields(c => c.Name).Page("/crates"));
        context.Services.AddODataImport("Crates", (Guid? id, CrateRow row) => new SaveCrateCommand(id, row));
        context.Services.AddODataEntity<Shelf>("Shelves", ODataApp.ViewGadgets);
        context.Services.AddODataEntity<Bin>("Bins", ODataApp.ViewBins, o => o.HideUnless(b => b.Size, ODataApp.SeeCategories));
        context.Services.AddScoped<IODataEntityFilter<Bin>, HideSecretBins>();
        context.Services.AddScoped<IODataEntityFilter<BinLabel>, HideSecretLabels>();
        context.Services.AddODataEntity<Locker>("Lockers", ODataApp.ViewGadgets);
        context.Services.AddScoped<IODataEntityFilter<Locker>, FirstLockers>();
        context.Services.AddODataEntity<Badge>("Badges", ODataApp.ViewGadgets);
        context.Services.AddScoped<IODataEntityFilter<Badge>, HideSecretBadges>();
        context.Services.AddODataEntity<Tray>("Trays", ODataApp.ViewGadgets);
        context.Services.AddGlobalSearch<Tray>(s => s.Fields(t => t.Bin!.Name, t => t.Name).Page("/trays"));
        context.Services.AddODataEntity<Peg>("Pegs", ODataApp.ViewGadgets);
        context.Services.AddScoped<IODataEntityFilter<Peg>, PegsWhenAny>();
        context.Services.AddODataEntity<Sleeper>("Sleepers", ODataApp.ViewGadgets);
        context.Services.AddScoped<IODataEntityFilter<Sleeper>, SleeperGate>();
        context.Services.AddSingleton<Coworkee.OData.Computed.IODataComputedPropertySource, BinVolume>();
        context.Services.AddODataEntity<Coupon>("Coupons", ODataApp.ViewGadgets, o => o.Key(c => c.Code));
        context.Services.AddODataEntity<Hook>("Hooks", ODataApp.ViewGadgets, o => o.HideUnless(h => h.MainId, ODataApp.SeeCategories));
        context.Services.AddODataEntity<Brand>("Brands", ODataApp.ViewGadgets, o => o.Key(b => b.Code));
        context.Services.AddScoped<IODataEntityFilter<Brand>, HideSecretBrands>();
        context.Services.AddODataImport("Coupons", (Guid? code, CouponRow row) => new SaveCouponCommand(code, row));
        context.Services.AddODataEntity<Ticket>("Tickets", ODataApp.ViewGadgets);
        context.Services.AddODataImport("Tickets", (Guid? id, TicketRow row) => new SaveTicketCommand(id, row));
        context.Services.AddScoped<Transfer.IODataDynamicColumns, TicketExtras>();
        context.Services.AddODataEntity<Box>("Boxes", ODataApp.ViewGadgets, o => o.Hide(b => b.Stickers, b => b.Code).HideUnless(b => b.Note, ODataApp.SeeCategories));
        context.Services.AddScoped<IODataEntityFilter<Box>, HideSecretBoxes>();
        context.Services.AddODataEntity<Bag>("Bags", ODataApp.ViewGadgets);
        context.Services.AddODataEntity<Sticker>("Stickers", ODataApp.ViewGadgets, o => o.HideUnless(s => s.Weight, ODataApp.SeeCategories).HideUnless(s => s.CreatedBy, ODataApp.SeeCategories));
        context.Services.AddODataEntity<Country>("Countries", ODataApp.ViewGadgets, o => o.Key(c => c.IsoCode));
        context.Services.AddGlobalSearch<Country>(s => s.Fields(c => c.Name).Page("/countries"));
        context.Services.AddODataEntity<Rank>("Ranks", ODataApp.ViewGadgets, o => o.Key(r => r.Number));
        context.Services.AddDbContext<ParcelDbContext>((provider, options) =>
            options.UseCoworkeeDatabase(provider.GetRequiredService<IConfiguration>(), "test")
                .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.CoreEventId.ManyServiceProvidersCreatedWarning)));
        context.Services.AddCoworkeeExternalDbContext<ParcelDbContext>();
        context.Services.AddODataEntity<Parcel>("Parcels", ODataApp.ViewGadgets);
        context.Services.AddScoped<IODataEntityFilter<Parcel>, HideSecretParcels>();
        context.Services.AddSingleton<Coworkee.OData.Computed.IODataComputedPropertySource, ParcelLabel>();
        // the owner leads the search when a request asks for it (GlobalSearchODataTests): a stand-in for "the user sees millions of rows"
        context.Services.AddGlobalSearch<Parcel>(s => s.Fields(p => p.Name).Page("/parcels").LeadFields((services, _) => Task.FromResult(
            services.GetRequiredService<Microsoft.AspNetCore.Http.IHttpContextAccessor>().HttpContext?.Request.Headers.ContainsKey(LeadSearchHeader) == true), p => p.Owner));
        context.Services.AddODataEntity<Consignment>("Consignments", ODataApp.ViewGadgets, o => o.Hide(c => c.Memo));
        context.Services.AddODataEntity<Locket>("Lockets", ODataApp.ViewGadgets, o => o.Hide(l => l.Note).HideUnless(l => l.Code, ODataApp.SeeCategories));
        context.Services.AddSingleton<Coworkee.OData.Computed.IODataComputedPropertySource, LocketPeek>();
        context.Services.AddODataEntity<Ledger>("Ledgers", ODataApp.ViewGadgets, o => o.Hide(l => l.Summary));
        context.Services.Configure<ClientEntityOptions>(o => o.For<Parcel>(s => s.ChangedAt = [nameof(Parcel.DateCreatedUtc), nameof(Parcel.DateUpdatedUtc)]));

        // the suites run on /odata and again on rt/odata, which renames every property; alias/odata renames protected and hidden-adjacent members
        context.Services.AddCoworkeeODataRoute("rt/odata", p => p.CamelCase()
            .Alias<Parcel>(x => x.DateCreatedUtc, "creationTime")
            .Alias<Parcel>(x => x.DateUpdatedUtc, "lastModificationTime"));
        context.Services.AddCoworkeeODataRoute("alias/odata", p => p
            .Alias<Gadget>(g => g.Category, "Kind")
            .Alias<Bin>(b => b.Size, "Capacity")
            .Alias<Shelf>(s => s.Featured, "Highlight")
            .Alias<Coworkee.Domain.IAuditable>(e => e.CreatedBy, "Author")
            .FacetsOnWildcardPrefer(false));
        context.Services.AddCoworkeeODataRoute("hidden/odata", p => p.Alias<Gadget>(g => g.Name, "SerialCode"));
    }
}

internal sealed class HideSecretWidgets : IODataEntityFilter<Widget>
{
    public Task<IQueryable<Widget>> ApplyAsync(IQueryable<Widget> query, CancellationToken cancellationToken) =>
        Task.FromResult(query.Where(w => w.Color != "Secret"));
}

internal sealed class HideSecretGadgets : IODataEntityFilter<Gadget>
{
    public Task<IQueryable<Gadget>> ApplyAsync(IQueryable<Gadget> query, CancellationToken cancellationToken) =>
        Task.FromResult(query.Where(g => g.Category != "Secret"));
}

/// <summary>Records the mail and, like the mailing module, adds a row for it to the scope's context without saving it (a widget named after the file).</summary>
internal sealed class QueueingExportMailer(RecordingExportMailer recorder, IServiceProvider services) : Transfer.IExportMailer
{
    public async Task MailAsync(Transfer.DataExportMail mail, CancellationToken cancellationToken)
    {
        await recorder.MailAsync(mail, cancellationToken);
        services.GetRequiredService<Coworkee.Infrastructure.Persistence.CoworkeeDbContext>().Add(new Widget { Name = "mailed " + mail.File.Name, Color = "none" });
    }
}

public sealed class RecordingExportMailer : Transfer.IExportMailer
{
    public System.Collections.Concurrent.ConcurrentQueue<Transfer.DataExportMail> Sent { get; } = new();

    /// <summary>Mailing throws, as a broken mail server would.</summary>
    public bool Fail { get; set; }

    /// <summary>Runs while the mail is written, e.g. to change the job meanwhile.</summary>
    public Func<Task>? During { get; set; }

    public async Task MailAsync(Transfer.DataExportMail mail, CancellationToken cancellationToken)
    {
        if (During is { } during)
        {
            await during();
        }

        if (Fail)
        {
            throw new InvalidOperationException("The mail server is down.");
        }

        Sent.Enqueue(mail);
    }
}

/// <summary>What the Pdf module would render: the table and template of each export, a file that starts like a PDF.</summary>
public sealed class FakePdfWriter : Transfer.IExportPdfWriter
{
    public bool Available { get; set; }

    public System.Collections.Concurrent.ConcurrentQueue<(Transfer.ExportTable Table, string? Template)> Tables { get; set; } = new();

    /// <summary>Writes Word and HTML too, like the Pdf module; off: a writer of earlier versions (PDF only).</summary>
    public bool Documents { get; set; }

    public Task<byte[]> WriteAsync(Transfer.ExportTable table, string? template, CancellationToken cancellationToken)
    {
        Tables.Enqueue((table, template));
        return Task.FromResult("%PDF-fake"u8.ToArray());
    }

    public bool Supports(Contracts.Data.ExportFileFormat format) =>
        format == Contracts.Data.ExportFileFormat.Pdf ? Available : Documents && format is Contracts.Data.ExportFileFormat.Docx or Contracts.Data.ExportFileFormat.Html;

    public Task<byte[]> WriteAsync(Transfer.ExportTable table, string? template, Contracts.Data.ExportFileFormat format, CancellationToken cancellationToken)
    {
        Tables.Enqueue((table, template));
        return Task.FromResult(System.Text.Encoding.UTF8.GetBytes($"fake {format}"));
    }
}
