using Coworkee.Widgets;
using Coworkee.Widgets.Sample;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.AddCoworkeeWidgets(SampleWidgets.Register);
await builder.Build().RunCoworkeeWidgetsAsync();
