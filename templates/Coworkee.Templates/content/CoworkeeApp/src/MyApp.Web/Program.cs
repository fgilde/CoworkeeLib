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
    .AddAdditionalAssemblies([typeof(MyApp.Web.Client._Imports).Assembly, .. MyApp.Web.Client.Routes.Assemblies]);
app.Run();
