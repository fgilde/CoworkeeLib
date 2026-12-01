using Coworkee.Bff;
using MyApp.Web;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddCoworkeeBff();
builder.Services.AddRazorComponents().AddInteractiveWebAssemblyComponents();

var app = builder.Build();
if (app.Environment.IsDevelopment())
{
    // the debug proxy of WebAssembly: Visual Studio and VS Code attach to the browser through /_framework/debug
    app.UseWebAssemblyDebugging();
}

app.UseCoworkeeSecurityHeaders();
app.MapDefaultEndpoints();
app.UseStaticFiles();
app.UseAntiforgery();
app.MapCoworkeeBff();
app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveWebAssemblyRenderMode()
#if (reports && cms)
    .AddAdditionalAssemblies(typeof(MyApp.Web.Client._Imports).Assembly, typeof(Coworkee.Client.Blazor.CoworkeeClientOptions).Assembly, typeof(Coworkee.Client.Blazor.Reporting.ReportingOptions).Assembly, typeof(Coworkee.Client.Blazor.Cms.CmsOptions).Assembly);
#elseif (reports)
    .AddAdditionalAssemblies(typeof(MyApp.Web.Client._Imports).Assembly, typeof(Coworkee.Client.Blazor.CoworkeeClientOptions).Assembly, typeof(Coworkee.Client.Blazor.Reporting.ReportingOptions).Assembly);
#elseif (cms)
    .AddAdditionalAssemblies(typeof(MyApp.Web.Client._Imports).Assembly, typeof(Coworkee.Client.Blazor.CoworkeeClientOptions).Assembly, typeof(Coworkee.Client.Blazor.Cms.CmsOptions).Assembly);
#else
    .AddAdditionalAssemblies(typeof(MyApp.Web.Client._Imports).Assembly, typeof(Coworkee.Client.Blazor.CoworkeeClientOptions).Assembly);
#endif
app.Run();
