using System.Text.Json;
using Coworkee.Client.Blazor.Components.Mail;
using Microsoft.Playwright;

namespace Coworkee.Widgets.E2E.Tests;

/// <summary>
/// The visual editor of CMS pages in a real browser: MudExRichTextEditor's TipTap with the library's tiptap-layout.js, the markup from and back to
/// MailMentionHtml in layout mode. Served by routes (no app): the page of Pages/editor, the module of the library, the editor's files from the package.
/// </summary>
public sealed class RichTextLayoutTests(E2EHost fixture)
{
    private const string Origin = "http://editor.test";

    private const string Page =
        """<div class="ac-page" lang="en"><header class="ac-header" role="banner"><p class="ac-eyebrow">Help</p><h1 class="ac-title">Getting started</h1>""" +
        """<p class="ac-intro">Read <a class="ac-link" href="/help">the guide</a> first.</p></header>""" +
        """<main class="ac-body"><section class="ac-card"><acme-product product-id="7"></acme-product></section>""" +
        """<section class="ac-steps"><h2>How it works</h2><ol class="ac-step-list"><li class="ac-step"><strong class="ac-step-title">Pick</strong>""" +
        """<span class="ac-step-text">Choose a product.</span></li><li class="ac-step"><b>Order</b> <i>online</i></li></ol></section>""" +
        """<div class="ac-bar"><a class="ac-brand" href="/"><img src="/icon.png" alt="" width="32" height="32"><span>Acme</span></a></div></main>""" +
        """<footer class="ac-footer" role="contentinfo"><nav class="ac-links" aria-label="Services"><small aria-hidden="true">Services</small>""" +
        """<a class="ac-link" href="/help" aria-current="page">Help</a></nav></footer></div>""";

    [Fact]
    public async Task A_layout_page_keeps_its_structure_when_a_heading_is_edited()
    {
        fixture.RequireBrowser();
        await using var host = await OpenAsync();

        var shown = await host.Page.EvaluateAsync<string>("html => start(html)", MailMentionHtml.ToMentions(Page, [], layout: true));
        MailMentionHtml.ToScriban(shown, []).ShouldBe(Page);
        // the page's styles reach the text area
        (await host.Page.EvalOnSelectorAsync<string>(".ProseMirror section.ac-card", "e => getComputedStyle(e).borderTopColor")).ShouldBe("rgb(1, 2, 3)");

        await host.Page.Locator(".ProseMirror h1.ac-title").ClickAsync();
        await host.Page.Keyboard.PressAsync("End");
        await host.Page.Keyboard.TypeAsync(" today");
        // Enter in a list item makes the next item
        await host.Page.Locator(".ProseMirror li.ac-step i").ClickAsync();
        // ProseMirror reads the selection a moment after the click
        await host.Page.WaitForFunctionAsync("() => edit.editor.state.selection.$from.parent.attrs.tag === 'li'");
        await host.Page.Keyboard.PressAsync("End");
        await host.Page.WaitForFunctionAsync("() => { const $from = edit.editor.state.selection.$from; return $from.parentOffset === $from.parent.content.size; }");
        await host.Page.Keyboard.PressAsync("Enter");
        await host.Page.Keyboard.TypeAsync("Enjoy");

        var edited = await host.Page.EvaluateAsync<string>("() => changes.at(-1)");
        MailMentionHtml.ToScriban(edited, []).ShouldBe(Page.Replace("Getting started", "Getting started today")
            .Replace("<i>online</i></li>", """<i>online</i></li><li class="ac-step">Enjoy</li>"""));
        host.Errors.ShouldBeEmpty();
    }

    private const string List = """<ol class="ac-list" aria-label="Steps"><li class="ac-a">One</li><li class="ac-b">Two</li><li class="ac-c">Three</li></ol>""";

    [Fact]
    public async Task The_list_button_takes_an_item_out_of_a_kept_list()
    {
        fixture.RequireBrowser();
        await using var host = await OpenAsync();
        await StartAsync(host, List);

        await CaretAsync(host, "Two");
        (await host.Page.EvaluateAsync<bool>("() => edit.editor.isActive('orderedList')")).ShouldBeTrue();
        await host.Page.EvaluateAsync("() => edit.editor.chain().focus().toggleOrderedList().run()");

        (await HtmlAsync(host)).ShouldBe("""<ol class="ac-list" aria-label="Steps"><li class="ac-a">One</li></ol><p>Two</p><ol class="ac-list" aria-label="Steps"><li class="ac-c">Three</li></ol>""");
        host.Errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_other_list_button_switches_a_kept_list_and_keeps_its_attributes()
    {
        fixture.RequireBrowser();
        await using var host = await OpenAsync();
        await StartAsync(host, List);

        await CaretAsync(host, "Three");
        await host.Page.EvaluateAsync("() => edit.editor.chain().focus().toggleBulletList().run()");

        (await HtmlAsync(host)).ShouldBe(List.Replace("<ol", "<ul").Replace("</ol>", "</ul>"));
        (await host.Page.EvaluateAsync<bool>("() => edit.editor.isActive('bulletList')")).ShouldBeTrue();
    }

    [Fact]
    public async Task The_link_button_edits_and_removes_a_kept_link()
    {
        fixture.RequireBrowser();
        await using var host = await OpenAsync();
        const string body = """<p class="ac-intro">Read <a class="ac-link" href="/old" title="Guide">the guide</a> first.</p>""";
        await StartAsync(host, body);
        var answers = new Queue<string>(["/new", ""]);
        var defaults = new List<string>();
        host.Page.Dialog += async (_, dialog) =>
        {
            defaults.Add(dialog.DefaultValue);
            await dialog.AcceptAsync(answers.Dequeue());
        };

        // the link button of the toolbar: a prompt with the current address, then the editor's link commands
        await CaretAsync(host, "guide");
        await host.Page.EvaluateAsync("() => edit.promptLink()");
        (await HtmlAsync(host)).ShouldBe(body.Replace("/old", "/new"));

        await CaretAsync(host, "guide");
        await host.Page.EvaluateAsync("() => edit.promptLink()");
        (await HtmlAsync(host)).ShouldBe("""<p class="ac-intro">Read the guide first.</p>""");
        defaults.ShouldBe(["/old", "/new"]);
    }

    [Fact]
    public async Task Outside_kept_lists_and_links_the_buttons_run_the_editors_own_commands()
    {
        fixture.RequireBrowser();
        await using var host = await OpenAsync();
        await StartAsync(host, "<p>Plain</p>");

        await CaretAsync(host, "Plain");
        await host.Page.EvaluateAsync("() => edit.editor.chain().focus().toggleBulletList().run()");
        (await HtmlAsync(host)).ShouldBe("<ul><li><p>Plain</p></li></ul>");

        await host.Page.EvaluateAsync("() => edit.editor.chain().focus().selectAll().setLink({ href: '/x' }).run()");
        (await HtmlAsync(host)).ShouldContain("href=\"/x\"");
    }

    [Fact]
    public async Task Two_equal_spans_side_by_side_stay_two()
    {
        fixture.RequireBrowser();
        await using var host = await OpenAsync();
        const string body = """<p><span class="ac-tag">New</span><span class="ac-tag">Sale</span></p>""";

        (await StartAsync(host, body)).ShouldBe(body);

        await CaretAsync(host, "ale");
        await host.Page.EvaluateAsync("() => edit.editor.commands.insertContent('x')");
        (await HtmlAsync(host)).ShouldBe(body.Replace("Sale", "Saxle"));
    }

    private static async Task<string> StartAsync(HostPage host, string body) =>
        MailMentionHtml.ToScriban(await host.Page.EvaluateAsync<string>("html => start(html)", MailMentionHtml.ToMentions(body, [], layout: true)), []);

    private static async Task<string> HtmlAsync(HostPage host) => MailMentionHtml.ToScriban(await host.Page.EvaluateAsync<string>("() => edit.getHtml()"), []);

    // the caret after the first letter of the first text containing it
    private static Task CaretAsync(HostPage host, string text) => host.Page.EvaluateAsync("""
        text => {
          let at = -1;
          edit.editor.state.doc.descendants((node, pos) => { if (at < 0 && node.isText && node.text.includes(text)) at = pos + node.text.indexOf(text) + 1; });
          edit.editor.chain().focus().setTextSelection(at).run();
        }
        """, text);

    private async Task<HostPage> OpenAsync()
    {
        var host = await fixture.OpenAsync();
        var package = PackageAssets("MudExRichTextEditor");
        await host.Context.RouteAsync($"{Origin}/**", route =>
        {
            var path = new Uri(route.Request.Url).AbsolutePath;
            if (path == "/icon.png")
            {
                return route.FulfillAsync(new() { ContentType = "image/svg+xml", Body = """<svg xmlns="http://www.w3.org/2000/svg" width="32" height="32"/>""" });
            }

            var file = path switch
            {
                "/rich-text-layout.html" => Path.Combine(AppContext.BaseDirectory, "Pages", "editor", "rich-text-layout.html"),
                "/_content/Coworkee.Client.Blazor/tiptap-layout.js" => Path.Combine(AppContext.BaseDirectory, "Pages", "editor", "tiptap-layout.js"),
                _ when path.StartsWith("/_content/MudExRichTextEditor/", StringComparison.Ordinal) => Path.Combine(package, path["/_content/MudExRichTextEditor/".Length..]),
                _ => null,
            };
            return file is not null && File.Exists(file) ? route.FulfillAsync(new() { Path = file }) : route.FulfillAsync(new() { Status = 404 });
        });
        await host.Page.GotoAsync($"{Origin}/rich-text-layout.html");
        await host.Page.WaitForFunctionAsync("() => window.start");
        return host;
    }

    // the static web assets of a package in the NuGet folder, at the version this project restored (deps.json)
    private static string PackageAssets(string package)
    {
        using var deps = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, typeof(RichTextLayoutTests).Assembly.GetName().Name + ".deps.json")));
        var library = deps.RootElement.GetProperty("libraries").EnumerateObject().First(l => l.Name.StartsWith(package + "/", StringComparison.Ordinal));
        var root = Environment.GetEnvironmentVariable("NUGET_PACKAGES") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
        return Path.Combine(root, library.Value.GetProperty("path").GetString()!, "staticwebassets");
    }
}
