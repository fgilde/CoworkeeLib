using Coworkee.Client.Blazor.Components.Editors;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Mailing;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using MudExRichTextEditor.Extensibility;
using MudExRichTextEditor.Types;

namespace Coworkee.Client.Blazor.Components.Mail;

/// <summary>
/// Edits a mail body visually (placeholders as chips: <c>{</c>, <c>{{</c>, Ctrl+Space or the toolbar button open the list) or as source
/// (suggestions after <c>{{</c> and on Ctrl+Space, placeholders highlighted); the value is always plain Scriban/HTML. Without
/// <see cref="Placeholders"/> it edits plain HTML (CMS pages): no placeholder list, trigger or suggestions; layout stays editable (TipTap with
/// <see cref="TiptapLayoutModule"/>), only what it cannot hold (web components, scripts, forms, tables) opens as protected chips.
/// </summary>
public partial class MailBodyEditor : IAsyncDisposable
{
    private const int MaxSuggestions = 20;

    /// <summary>What <see cref="CodeEditor.Highlight"/> marks in the source: every <c>{{ ... }}</c> of one line.</summary>
    internal const string PlaceholderPattern = @"\{\{.*?\}\}";

    private enum EditorMode
    {
        Visual,
        Source,
    }

    private object[] _modules = [];
    private EditorMode _mode;
    private bool _modeChosen;
    private string _html = string.Empty;
    private string? _seen;
    private IReadOnlyList<string> _known = [];
    private IReadOnlyList<CodeCompletion> _completions = [];
    private IReadOnlyList<MailVariableDto>? _variables;
    private RichTextEditor? _visual;
    private CodeEditor? _source;
    private ElementReference _visualHost;
    private IJSObjectReference? _module;
    private QuillTool[] _tools = [];
    private bool _hooked;
    private DotNetObjectReference<MailBodyEditor>? _self;
    private bool _touched;

    protected override void OnInitialized()
    {
        // without placeholders the module still keeps the protected chips (a mention node), it only opens no list: no trigger character
        _modules = Placeholders
            ? [new MentionModule<MailPlaceholder>(SearchAsync, '{')]
            : [new MentionModule<MailPlaceholder>(SearchAsync, Array.Empty<char>()), new TiptapLayoutModule(ContentClass)];
        // what mail clients render: no images (data URLs), no alignment or indent (Quill writes them as classes), no code blocks
        _tools =
        [
            QuillTools.Header(), QuillTools.Bold(), QuillTools.Italic(), QuillTools.Underline(), QuillTools.Strike(), QuillTools.Color(), QuillTools.Background(),
            QuillTools.OrderedList(), QuillTools.BulletList(), QuillTools.Blockquote(), QuillTools.Link(), new QuillTool("ql-clean", group: 6),
            .. Placeholders
                ? new QuillTool[] { new CustomTool((_, _) => OpenPlaceholdersAsync(), Icons.Material.Outlined.DataObject, L["Insert placeholder"], Color.Inherit, 7, "cw-insert-placeholder") }
                : [],
        ];
    }

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IJSRuntime JS { get; set; } = null!;

    [Parameter] public string Value { get; set; } = string.Empty;

    [Parameter] public EventCallback<string> ValueChanged { get; set; }

    [Parameter] public IReadOnlyList<MailVariableDto> Variables { get; set; } = [];

    /// <summary>
    /// The visual editor rewrote the body on its own (Quill turns a line break inside a paragraph into a new paragraph);
    /// raised before <see cref="ValueChanged"/>, so a caller can treat it as unchanged.
    /// </summary>
    [Parameter] public EventCallback<string> Normalized { get; set; }

    /// <summary>Height of the editor and the placeholder list, any CSS length.</summary>
    [Parameter] public string Height { get; set; } = "360px";

    /// <summary>
    /// False edits HTML without placeholders: no variables panel (the editor takes the full width), no <c>{</c> list, no Scriban suggestions and no
    /// placeholder hints. Layout markup (containers with classes, role, aria-*) stays editable in the visual mode, which then always runs on TipTap
    /// (<see cref="TiptapLayoutModule"/>). Set once, at the first render.
    /// </summary>
    [Parameter] public bool Placeholders { get; set; } = true;

    /// <summary>
    /// A click on a protected chip of the visual editor (e.g. a web component's tag): gets the chip's source and returns what replaces it, null to keep it.
    /// </summary>
    [Parameter] public Func<string, Task<string?>>? EditChip { get; set; }

    /// <summary>CSS classes of the visual editor's text area without <see cref="Placeholders"/>, e.g. the page content's, so its styles apply while writing. Set once.</summary>
    [Parameter] public string? ContentClass { get; set; }

    /// <summary>The label of the source editor; "Body" when not set.</summary>
    [Parameter] public string? Label { get; set; }

    private bool VisualAllowed => MailVisualMode.Allowed(Value, Layout);

    // plain HTML (CMS pages) keeps its layout: containers stay containers on TipTap, only what it cannot hold becomes a chip
    private bool Layout => !Placeholders;

    protected override void OnParametersSet()
    {
        if (!ReferenceEquals(Variables, _variables))
        {
            _variables = Variables;
            _known = [.. Variables.Where(v => !v.IsList && !v.IsItem()).Select(v => v.Name)];
            _completions =
            [
                .. Variables.Where(v => !v.IsList).Select(v => new CodeCompletion(v.Name, $"{{{{ {v.Expression()} }}}}", v.Type)),
                new("if", "{{ if $1 }}", Snippet: true),
                new("else", "{{ else }}"),
                new("end", "{{ end }}"),
                new("for", "{{ for item in $1 }}", Snippet: true),
            ];
        }

        if (!_modeChosen)
        {
            _modeChosen = true;
            _mode = VisualAllowed ? EditorMode.Visual : EditorMode.Source;
        }

        if (Value != _seen)
        {
            _seen = Value;
            _touched = false;
            _html = MailMentionHtml.ToMentions(Value, _known, Localize, Layout);
            if (_mode == EditorMode.Visual && !VisualAllowed)
            {
                _mode = EditorMode.Source;
            }
        }
    }

    public async Task InsertVariableAsync(MailVariableDto variable)
    {
        Touch();
        var snippet = variable.IsList ? $"{{{{ for item in {variable.Name} }}}}\n{{{{ end }}}}" : $"{{{{ {variable.Expression()} }}}}";
        if (_mode == EditorMode.Source && _source is not null)
        {
            await _source.InsertAsync(snippet);
        }
        else if (variable.IsList || variable.IsItem() || _visual is null)
        {
            // loops and their items cannot be built visually, so they go to the end of the source
            _mode = EditorMode.Source;
            await EmitAsync(Value + snippet);
        }
        else
        {
            await _visual.InsertHtmlAsync(MailMentionHtml.ToMentions(snippet, _known, Localize, Layout));
        }
    }

    /// <summary>
    /// Inserts <paramref name="html"/> (an element such as a web component's tag) at the cursor of the source, or in the visual editor as a protected chip
    /// that keeps it as written.
    /// </summary>
    public async Task InsertHtmlAsync(string html)
    {
        Touch();
        if (_mode == EditorMode.Source && _source is not null)
        {
            await _source.InsertAsync(html);
        }
        else if (_mode == EditorMode.Visual && _visual is not null)
        {
            await _visual.InsertHtmlAsync(MailMentionHtml.ToMentions(html, _known, Localize, Layout));
        }
        else
        {
            // no editor rendered yet: at the end
            await EmitAsync(Value + html);
        }
    }

    private Task<IEnumerable<MailPlaceholder>> SearchAsync(char denotation, string term) => Task.FromResult(
        _known.Where(name => name.Contains(term.Trim(), StringComparison.OrdinalIgnoreCase)).Take(MaxSuggestions).Select(name => new MailPlaceholder(name)));

    private async Task OpenPlaceholdersAsync()
    {
        try
        {
            _module ??= await JS.InvokeAsync<IJSObjectReference>("import", "./_content/Coworkee.Client.Blazor/coworkee.js");
            await _module.InvokeVoidAsync("openPlaceholders", _visualHost);
        }
        catch (Exception e) when (e is JSException or JSDisconnectedException)
        {
        }
    }

    private Task SetModeAsync(EditorMode mode)
    {
        if (mode == EditorMode.Visual)
        {
            if (!VisualAllowed)
            {
                return Task.CompletedTask;
            }

            _html = MailMentionHtml.ToMentions(Value, _known, Localize, Layout);
            _touched = false;
        }

        _mode = mode;
        return Task.CompletedTask;
    }

    private async Task VisualChangedAsync(string html)
    {
        _html = html;
        var body = MailMentionHtml.ToScriban(html, _known);
        if (!_touched && body != Value)
        {
            await Normalized.InvokeAsync(body);
        }

        await EmitAsync(body);
    }

    private void Touch() => _touched = true;

    private string Localize(string key) => L[key];

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_mode != EditorMode.Visual || _visual is null)
        {
            _hooked = false;
            return;
        }

        if (_hooked || (!Placeholders && EditChip is null))
        {
            return;
        }

        _hooked = true;
        try
        {
            _module ??= await JS.InvokeAsync<IJSObjectReference>("import", "./_content/Coworkee.Client.Blazor/coworkee.js");
            if (EditChip is not null)
            {
                await _module.InvokeVoidAsync("chipClicks", _visualHost, _self ??= DotNetObjectReference.Create(this));
            }

            if (!Placeholders)
            {
                return;
            }

            await _module.InvokeVoidAsync("placeholderKeys", _visualHost);

            // TipTap takes any character up to the next space; only Quill's mention list needs widening
            if (_visual.Backend == RichTextBackend.Quill)
            {
                await _module.InvokeVoidAsync("widenMentionChars", _visualHost);
            }
        }
        catch (Exception e) when (e is JSException or JSDisconnectedException)
        {
        }
    }

    /// <summary>A protected chip was clicked: its place among the chips and its source; <see cref="EditChip"/> may replace it.</summary>
    [JSInvokable]
    public async Task OnChipClicked(int index, string? raw)
    {
        if (EditChip is null)
        {
            return;
        }

        if (Find(index, raw).Raw is not { } source || await EditChip(source) is not { Length: > 0 } replacement || replacement == source)
        {
            return;
        }

        // the markup may have changed while the dialog was open (typing, a save elsewhere): the chip's place now, gone means nothing to replace
        var chip = Find(index, source);
        if (chip.Raw is null)
        {
            return;
        }

        Touch();
        _html = _html[..chip.Start] + MailMentionHtml.ToMentions(replacement, _known, Localize, Layout) + _html[chip.End..];
        await EmitAsync(MailMentionHtml.ToScriban(_html, _known));
        StateHasChanged();
    }

    // the chip at its place among the chips; should the markup have moved on, the first chip with that source
    private (int Start, int End, string? Raw) Find(int index, string? raw)
    {
        var chips = MailMentionHtml.Chips(_html);
        return index >= 0 && index < chips.Count && (raw is null || chips[index].Raw == raw) ? chips[index]
            : chips.FirstOrDefault(c => c.Raw == raw) is { Raw: not null } found ? found : default;
    }

    public async ValueTask DisposeAsync()
    {
        _self?.Dispose();
        try
        {
            if (_module is not null)
            {
                await _module.DisposeAsync();
            }
        }
        catch (JSDisconnectedException)
        {
        }
    }

    private Task SourceChangedAsync(string? value) => EmitAsync(value ?? string.Empty);

    private async Task EmitAsync(string value)
    {
        _seen = Value = value;
        await ValueChanged.InvokeAsync(value);
    }
}
