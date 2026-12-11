using Bunit;
using Coworkee.Client.Blazor.Components.Editors;
using Coworkee.Client.Blazor.Components.Mail;
using Coworkee.Contracts.Mailing;
using Coworkee.Contracts.Settings;
using Microsoft.Extensions.DependencyInjection;
using MudExRichTextEditor;
using MudExRichTextEditor.Extensibility;
using NSubstitute;

namespace Coworkee.Client.Blazor.Tests;

public sealed class MailBodyEditorTests : ClientTestBase
{
    private static readonly MailVariableDto[] Variables =
    [
        new("user.first_name", "string", "Ada", false),
        new("notifications", "list", null, true),
        new("notifications[].title", "string", "Hi", false),
    ];

    // a whole document is the one thing the visual editor cannot hold
    private const string SourceOnly = "<html><body>{{ for x in y }}{{ end }}</body></html>";

    private IRenderedComponent<MailBodyEditor> Render(string value, Action<string>? changed = null) =>
        Render<MailBodyEditor>(p => p
            .Add(e => e.Value, value)
            .Add(e => e.Variables, Variables)
            .Add(e => e.ValueChanged, v => changed?.Invoke(v)));

    [Fact]
    public void Source_mode_offers_variables_as_completions()
    {
        var cut = Render(SourceOnly);

        var editor = cut.FindComponent<CodeEditor>().Instance;
        editor.CompletionTrigger.ShouldBe("{{");
        editor.Completions.ShouldNotBeNull().ShouldContain(new CodeCompletion("user.first_name", "{{ user.first_name }}", "string"));
        editor.Completions.ShouldContain(new CodeCompletion("if", "{{ if $1 }}", Snippet: true));
        editor.Completions.ShouldNotContain(c => c.Label == "notifications");
        editor.Highlight.ShouldBe(MailBodyEditor.PlaceholderPattern);
        cut.Find("[data-testid='mail-mode-visual']").HasAttribute("disabled").ShouldBeTrue();
        cut.Markup.ShouldContain("This template uses layout or logic the visual editor would change");
    }

    // the chip's place is looked up again after the edit: the body may have changed while the dialog was open
    [Fact]
    public async Task A_chip_edit_replaces_the_chip_where_it_is_now()
    {
        var answer = new TaskCompletionSource<string?>();
        string? emitted = null;
        var cut = Render<MailBodyEditor>(p => p.Add(e => e.Value, "<p>A</p><cw-a></cw-a><cw-b></cw-b>").Add(e => e.Placeholders, false)
            .Add(e => e.EditChip, _ => answer.Task).Add(e => e.ValueChanged, v => emitted = v));

        var editing = cut.InvokeAsync(() => cut.Instance.OnChipClicked(1, "<cw-b></cw-b>"));
        cut.Render(p => p.Add(e => e.Value, "<p>A longer text first</p><cw-b></cw-b><cw-a></cw-a>")); // a save elsewhere meanwhile
        answer.SetResult("<cw-b x=\"1\"></cw-b>");
        await editing;

        emitted.ShouldBe("<p>A longer text first</p><cw-b x=\"1\"></cw-b><cw-a></cw-a>");
    }

    [Fact]
    public void Simple_bodies_open_in_visual_mode()
    {
        var cut = Render("<p>Hi</p>");

        cut.FindComponents<RichTextEditor>().Count.ShouldBe(1);
        cut.FindComponents<CodeEditor>().ShouldBeEmpty();
    }

    [Fact]
    public async Task Switching_between_modes_keeps_the_body()
    {
        var cut = Render("<p>Hi {{ user.first_name }}</p>");

        await cut.Find("[data-testid='mail-mode-source']").ClickAsync(new());
        cut.FindComponent<CodeEditor>().Instance.Value.ShouldBe("<p>Hi {{ user.first_name }}</p>");

        await cut.Find("[data-testid='mail-mode-visual']").ClickAsync(new());
        cut.FindComponents<RichTextEditor>().Count.ShouldBe(1);
    }

    [Fact]
    public async Task Picking_a_variable_in_source_mode_inserts_it()
    {
        string? received = null;
        var cut = Render("<p>Hi </p>", v => received = v);
        await cut.Find("[data-testid='mail-mode-source']").ClickAsync(new());

        await cut.Find("[data-testid='mail-variable-user.first_name']").ClickAsync(new());

        received.ShouldNotBeNull().ShouldContain("{{ user.first_name }}");
    }

    [Fact]
    public async Task Picking_a_list_variable_inserts_a_loop_skeleton()
    {
        string? received = null;
        var cut = Render(SourceOnly, v => received = v);

        await cut.Find("[data-testid='mail-variable-notifications']").ClickAsync(new());

        received.ShouldNotBeNull().ShouldContain("{{ for item in notifications }}\n{{ end }}");
    }

    [Fact]
    public async Task Picking_a_list_variable_in_visual_mode_switches_to_the_source()
    {
        string? received = null;
        var cut = Render("<p>Hi</p>", v => received = v);
        cut.FindComponents<RichTextEditor>().Count.ShouldBe(1);

        await cut.Find("[data-testid='mail-variable-notifications']").ClickAsync(new());

        cut.FindComponents<RichTextEditor>().ShouldBeEmpty();
        cut.FindComponent<CodeEditor>().Instance.Value.ShouldBe("<p>Hi</p>{{ for item in notifications }}\n{{ end }}");
        received.ShouldBe("<p>Hi</p>{{ for item in notifications }}\n{{ end }}");
    }

    [Fact]
    public void TipTap_is_the_default_engine_with_the_placeholder_mentions()
    {
        var cut = Render("<p>Hi</p>");

        var tiptap = cut.FindComponent<MudExTiptapEdit>().Instance;
        tiptap.Modules.ShouldHaveSingleItem().ShouldBeOfType<MentionModule<MailPlaceholder>>();
        cut.FindComponents<MudExRichTextEdit>().ShouldBeEmpty();
    }

    [Fact]
    public async Task The_setting_switches_to_Quill_with_the_same_mentions()
    {
        await UseRichTextEditorAsync(EditorSettings.Quill);

        var cut = Render("<p>Hi</p>");

        var quill = cut.FindComponent<MudExRichTextEdit>().Instance;
        quill.Modules.ShouldHaveSingleItem().ShouldBeOfType<MentionModule<MailPlaceholder>>();
        cut.FindComponents<MudExTiptapEdit>().ShouldBeEmpty();
    }

    [Fact]
    public async Task Mentions_search_the_placeholders_with_both_engines()
    {
        foreach (var engine in new[] { EditorSettings.TipTap, EditorSettings.Quill })
        {
            await UseRichTextEditorAsync(engine);
            var cut = Render("<p>Hi</p>");
            var module = (MentionModule<MailPlaceholder>)cut.FindComponent<RichTextEditor>().Instance.Modules.Single();

            var found = await module.GetSuggestions('{', "first");

            found.Select(m => m.Value).ShouldBe(["user.first_name"]);
            found.Single().Data.ShouldBe(new MailPlaceholder("user.first_name"));
        }
    }

    [Fact]
    public async Task Picking_a_variable_in_visual_mode_inserts_a_mention_TipTap_parses()
    {
        var cut = Render("<p>Hi</p>");

        await cut.Find("[data-testid='mail-variable-user.first_name']").ClickAsync(new());

        cut.WaitForAssertion(() => JSInterop.Invocations.ShouldContain(i => i.Arguments.OfType<string>().Any(a => a.Contains($"data-__type=\"{MailPlaceholder.MentionType}\""))));
    }

    [Fact]
    public async Task The_visual_editor_widens_the_characters_the_Quill_mention_list_accepts()
    {
        await UseRichTextEditorAsync(EditorSettings.Quill);
        var module = JSInterop.SetupModule("./_content/Coworkee.Client.Blazor/coworkee.js");
        module.Mode = JSRuntimeMode.Loose;

        var cut = Render("<p>Hi</p>");

        cut.WaitForAssertion(() => module.VerifyInvoke("widenMentionChars"));
    }

    [Fact]
    public async Task Members_of_list_items_are_written_for_the_loop_variable()
    {
        string? received = null;
        var cut = Render(SourceOnly, v => received = v);

        await cut.Find("[data-testid='mail-variable-notifications[].title']").ClickAsync(new());

        received.ShouldNotBeNull().ShouldContain("{{ item.title }}");
        cut.FindComponent<CodeEditor>().Instance.Completions.ShouldNotBeNull().ShouldContain(new CodeCompletion("notifications[].title", "{{ item.title }}", "string"));
    }

    [Fact]
    public void A_body_with_logic_and_a_styled_button_opens_visually_with_protected_chips()
    {
        var cut = Render("<p>Hi</p>{{ if x }}<p style=\"margin:24px 0;\"><a href=\"{{ url }}\" style=\"background:#16140f;padding:12px 20px;\">Go</a></p>{{ end }}");

        cut.Find("[data-testid='mail-mode-visual']").HasAttribute("disabled").ShouldBeFalse();
        var html = cut.FindComponent<RichTextEditor>().Instance.Value.ShouldNotBeNull();
        html.ShouldContain("data-value=\"if x\"");
        html.ShouldContain("data-value=\"Button: Go\"");
        cut.Markup.ShouldNotContain("This template uses layout or logic the visual editor would change");
    }

    [Fact]
    public async Task Saving_visually_keeps_the_protected_fragments()
    {
        const string body = "<p>Hi</p>{{ if x }}<table><tr><td>{{ y }}</td></tr></table>{{ end }}";
        string? received = null;
        var cut = Render(body, v => received = v);
        var editor = cut.FindComponent<RichTextEditor>();

        await cut.InvokeAsync(() => editor.Instance.ValueChanged.InvokeAsync(editor.Instance.Value!.Replace("Hi", "Hello")));

        received.ShouldBe("<p>Hello</p>{{ if x }}<table><tr><td>{{ y }}</td></tr></table>{{ end }}");
    }

    [Fact]
    public void The_visual_toolbar_has_the_mail_tools_and_an_insert_placeholder_button()
    {
        var cut = Render("<p>Hi</p>");

        var tools = cut.FindComponent<MudExTiptapEdit>().Instance.Tools.ShouldNotBeNull();
        tools.Select(t => t.Class).ShouldContain("ql-bold");
        tools.Select(t => t.Class).ShouldNotContain("ql-image");
        tools.OfType<MudExRichTextEditor.Types.CustomTool>().ShouldHaveSingleItem().Class.ShouldBe("cw-insert-placeholder");
    }

    [Fact]
    public async Task The_insert_placeholder_button_opens_the_list_at_the_cursor()
    {
        var module = JSInterop.SetupModule("./_content/Coworkee.Client.Blazor/coworkee.js");
        module.Mode = JSRuntimeMode.Loose;
        var cut = Render("<p>Hi</p>");
        var tool = cut.FindComponent<MudExTiptapEdit>().Instance.Tools.OfType<MudExRichTextEditor.Types.CustomTool>().Single();

        await cut.InvokeAsync(() => tool.OnClick(tool, cut.FindComponent<MudExTiptapEdit>().Instance));

        module.VerifyInvoke("openPlaceholders");
    }

    [Fact]
    public void Both_engines_get_the_placeholder_keys()
    {
        var module = JSInterop.SetupModule("./_content/Coworkee.Client.Blazor/coworkee.js");
        module.Mode = JSRuntimeMode.Loose;

        var cut = Render("<p>Hi</p>");

        cut.WaitForAssertion(() => module.VerifyInvoke("placeholderKeys"));
        module.Invocations.ShouldNotContain(i => i.Identifier == "widenMentionChars");
    }

    [Fact]
    public async Task Without_placeholders_there_is_no_variables_panel_and_no_placeholder_trigger()
    {
        var cut = Render<MailBodyEditor>(p => p.Add(e => e.Value, "<p>Hi {{ x }}</p>").Add(e => e.Placeholders, false).Add(e => e.Label, "Content"));

        cut.FindComponents<MailVariablesPanel>().ShouldBeEmpty();
        var tools = cut.FindComponent<MudExTiptapEdit>().Instance.Tools.ShouldNotBeNull();
        tools.OfType<MudExRichTextEditor.Types.CustomTool>().ShouldBeEmpty();
        var module = cut.FindComponent<RichTextEditor>().Instance.Modules.OfType<MentionModule<MailPlaceholder>>().Single();
        (await module.GetSuggestions('{', "x")).ShouldBeEmpty();
        // braces are plain text here, not a placeholder
        cut.FindComponent<RichTextEditor>().Instance.Value.ShouldNotBeNull().ShouldContain("{{ x }}");

        await cut.Find("[data-testid='mail-mode-source']").ClickAsync(new());
        var source = cut.FindComponent<CodeEditor>().Instance;
        (source.Completions, source.CompletionTrigger, source.Highlight).ShouldBe((null, null, null));
        source.Label.ShouldBe("Content");
    }

    [Fact]
    public async Task Without_placeholders_the_layout_stays_editable_on_TipTap_also_when_the_setting_is_Quill()
    {
        await UseRichTextEditorAsync(EditorSettings.Quill);
        const string page = "<div class=\"page\" role=\"main\"><h1 class=\"title\">Hi</h1><section class=\"card\"><cw-test></cw-test></section></div>";

        var cut = Render<MailBodyEditor>(p => p.Add(e => e.Value, page).Add(e => e.Placeholders, false).Add(e => e.ContentClass, "cw-cms-content"));

        cut.FindComponents<MudExRichTextEdit>().ShouldBeEmpty();
        var tiptap = cut.FindComponent<MudExTiptapEdit>().Instance;
        tiptap.Modules.OfType<TiptapLayoutModule>().ShouldHaveSingleItem();
        // the containers reach the editor as they are, only the web component is a chip
        var html = cut.FindComponent<RichTextEditor>().Instance.Value.ShouldNotBeNull();
        html.ShouldStartWith("<div class=\"page\" role=\"main\"><h1 class=\"title\">Hi</h1><section class=\"card\"><span class=\"mention\"");
        MailMentionHtml.Chips(html).ShouldHaveSingleItem().Raw.ShouldBe("<cw-test></cw-test>");
    }

    [Fact]
    public void A_page_the_visual_editor_cannot_hold_opens_in_the_source_with_a_hint()
    {
        var cut = Render<MailBodyEditor>(p => p.Add(e => e.Value, "<div class=\"page\"><h1>Hi</h1>loose text</div>").Add(e => e.Placeholders, false));

        cut.FindComponents<RichTextEditor>().ShouldBeEmpty();
        cut.FindComponent<CodeEditor>();
        cut.Find("[data-testid='mail-visual-hint']");
    }

    [Fact]
    public async Task InsertHtmlAsync_adds_markup_in_source_mode()
    {
        string? received = null;
        var cut = Render(SourceOnly, v => received = v);

        await cut.InvokeAsync(() => cut.Instance.InsertHtmlAsync("<cw-x></cw-x>"));

        received.ShouldBe(SourceOnly + "<cw-x></cw-x>");
    }

    private Task UseRichTextEditorAsync(string engine)
    {
        Api.GetClientSettingsAsync(default).ReturnsForAnyArgs(new Dictionary<string, string?> { [EditorSettings.RichTextEditor] = engine });
        return Services.GetRequiredService<Theming.ThemeService>().LoadAsync();
    }
}
