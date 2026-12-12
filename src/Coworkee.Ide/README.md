# Coworkee.Ide

The UI of the Visual Studio and Rider extensions: a Blazor Server app with MudBlazor that `coworkee ide` hosts on 127.0.0.1 for one
solution. The IDE shells show its page in WebView2 or JCEF and talk to the host over a line-based JSON protocol on stdin/stdout.
Travels inside the `coworkee.cli` tool, not as a package of its own.
