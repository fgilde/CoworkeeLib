using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Data;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components.Fields;

/// <summary>
/// The input for a formula wherever one is written. After <c>{</c> it lists the names the formula may read with their types (a reference continues with
/// its members, a collection puts in <c>children("Set")</c>), while a word is typed the functions with their signatures, inside <c>children("</c> the
/// collections; arrows choose, Enter or Tab insert, Esc closes, Ctrl+Space opens. It checks the formula as it is typed (with the nearest name when one
/// does not exist), can show its value on a sample record below it, and <see cref="InsertAsync"/> puts a text in at the cursor (a field explorer).
/// </summary>
public partial class FormulaField : IAsyncDisposable
{
    private const string Module = "./_content/Coworkee.Client.Blazor/coworkee.js";

    private ElementReference _element;
    private IJSObjectReference? _module;
    private IJSObjectReference? _keys;
    private DotNetObjectReference<FormulaField>? _self;
    private FormulaCompletion? _completion;
    private IReadOnlyList<FormulaSuggestion> _items = [];
    private int _selected;
    private int _caret;
    private bool _explorerOpen;
    private CancellationTokenSource? _settle;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IJSRuntime JS { get; set; } = null!;

    [Parameter] public string? Value { get; set; }

    [Parameter] public EventCallback<string?> ValueChanged { get; set; }

    /// <summary>What the formula may name; empty: only functions are completed and names are not checked.</summary>
    [Parameter] public IReadOnlyList<FormulaFieldDto> Fields { get; set; } = [];

    [Parameter] public string? Label { get; set; }

    [Parameter] public string? Placeholder { get; set; }

    [Parameter] public string? HelperText { get; set; }

    [Parameter] public int Lines { get; set; } = 1;

    [Parameter] public int MaxLength { get; set; } = 2000;

    [Parameter] public Variant Variant { get; set; } = Variant.Outlined;

    [Parameter] public bool Disabled { get; set; }

    /// <summary>A problem from elsewhere (the server, the preview); shown before the check of the text.</summary>
    [Parameter] public string? Error { get; set; }

    /// <summary>The value on the sample record, as text; null shows no line (with <see cref="LiveError"/>).</summary>
    [Parameter] public string? LiveValue { get; set; }

    /// <summary>Why the formula has no value on the sample record.</summary>
    [Parameter] public string? LiveError { get; set; }

    /// <summary>What the value line says before the value (default "Live value").</summary>
    [Parameter] public string? LiveLabel { get; set; }

    /// <summary>A button at the end of the input opens the field explorer for this formula.</summary>
    [Parameter] public bool Explorer { get; set; }

    /// <summary>The input got the focus: a field explorer beside it puts its names in here.</summary>
    [Parameter] public EventCallback<FormulaField> OnFocus { get; set; }

    /// <summary>Half a second after the last change: time for a preview.</summary>
    [Parameter] public EventCallback<string?> OnSettled { get; set; }

    [Parameter] public string? Class { get; set; }

    [Parameter] public string TestId { get; set; } = "formula-field";

    private bool Open => _items.Count > 0 && !Disabled;

    private FormulaSuggestion? Current => Open ? _items[Math.Clamp(_selected, 0, _items.Count - 1)] : null;

    // what the text itself gets wrong first (with the nearest name), then what the server or the preview says;
    // none while the list is open: the formula is half typed there, "cannot be read" would only shout at every key
    private string? Problem => Open ? null : FormulaAssist.Check(Value, Fields, L) ?? Error;

    /// <summary>Puts <paramref name="text"/> in at the cursor (or the end) and the cursor after it.</summary>
    public async Task InsertAsync(string text)
    {
        var value = Value ?? string.Empty;
        var at = Math.Clamp(await CaretAsync(value.Length), 0, value.Length);
        await SetAsync(value[..at] + text + value[at..], at + text.Length);
        Close();
    }

    /// <summary>A key of the open list, or Open (Ctrl+Space) and Moved (the cursor moved), from the script.</summary>
    [JSInvokable]
    public Task Key(string key) => InvokeAsync(async () =>
    {
        switch (key)
        {
            case "ArrowDown" when Open:
                _selected = (_selected + 1) % _items.Count;
                break;
            case "ArrowUp" when Open:
                _selected = (_selected - 1 + _items.Count) % _items.Count;
                break;
            case "Enter" or "Tab" when Current is { } item:
                await PickAsync(item);
                return;
            case "Escape":
                Close();
                break;
            case "Open":
                _caret = await CaretAsync((Value ?? string.Empty).Length);
                Complete(force: true);
                break;
            case "Moved":
                _caret = await CaretAsync((Value ?? string.Empty).Length);
                if (Open)
                {
                    Complete(force: false);
                }

                break;
        }

        StateHasChanged();
    });

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
        {
            return;
        }

        try
        {
            _module = await JS.InvokeAsync<IJSObjectReference>("import", Module);
            _self = DotNetObjectReference.Create(this);
            _keys = _module is null ? null : await _module.InvokeAsync<IJSObjectReference>("formulaKeys", _element, _self);
        }
        catch (JSException)
        {
            // ponytail: without the script the list opens at the end of the text and is used with the mouse
        }
    }

    private async Task ChangedAsync(string? value)
    {
        Value = value;
        await ValueChanged.InvokeAsync(value);
        _caret = await CaretAsync((value ?? string.Empty).Length);
        Complete(force: false);
        Settle(value);
    }

    private async Task FocusedAsync() => await OnFocus.InvokeAsync(this);

    private void Complete(bool force)
    {
        var completion = FormulaAssist.At(Value, _caret);
        if (completion is null && force)
        {
            completion = new FormulaCompletion(Fields.Count > 0 ? FormulaCompletionKind.Field : FormulaCompletionKind.Function, _caret, string.Empty);
        }

        var items = completion is null || (completion.Kind != FormulaCompletionKind.Function && Fields.Count == 0)
            ? []
            : FormulaAssist.Suggest(completion, Fields, text => L[text]);
        // a word that starts no function is a word (and, or, a name in a text): no list for it unless asked
        if (completion is { Kind: FormulaCompletionKind.Function } && !force && !items.Any(i => i.Label.StartsWith(completion.Prefix, StringComparison.OrdinalIgnoreCase)))
        {
            items = [];
        }

        if (force && completion is { Kind: FormulaCompletionKind.Field, Prefix.Length: 0 } && FormulaAssist.At(Value, _caret) is null)
        {
            // nothing typed yet: a name is put in with its braces
            items = [.. items.Select(i => i with { Insert = i.Kind == FormulaFieldKind.Collection ? i.Insert : "{" + i.Insert, Replace = _caret })];
        }

        (_completion, _items, _selected) = (completion, items, 0);
    }

    private async Task PickAsync(FormulaSuggestion item)
    {
        if (_completion is null)
        {
            return;
        }

        var (text, caret) = FormulaAssist.Apply(Value, _caret, _completion, item);
        await SetAsync(text, caret);
        if (item.Continues)
        {
            Complete(force: false);
        }
        else
        {
            Close();
        }

        StateHasChanged();
    }

    private async Task SetAsync(string text, int caret)
    {
        (Value, _caret) = (text, caret);
        await ValueChanged.InvokeAsync(text);
        if (_module is not null)
        {
            try
            {
                await _module.InvokeVoidAsync("formulaSet", _element, text, caret);
            }
            catch (JSException)
            {
                // the input shows the value at its next render
            }
        }

        Settle(text);
    }

    private void Close() => (_completion, _items, _selected) = (null, [], 0);

    private async Task<int> CaretAsync(int fallback)
    {
        try
        {
            return _module is null ? fallback : await _module.InvokeAsync<int>("formulaCaret", _element) is var caret and >= 0 ? caret : fallback;
        }
        catch (JSException)
        {
            return fallback;
        }
    }

    private void Settle(string? value)
    {
        if (!OnSettled.HasDelegate)
        {
            return;
        }

        _settle?.Cancel();
        _settle = new CancellationTokenSource();
        _ = SettleAsync(value, _settle.Token);
    }

    // closed within the half second (the dialog gone): nothing to tell, and no exception in a task nobody awaits
    private async Task SettleAsync(string? value, CancellationToken token)
    {
        try
        {
            await Task.Delay(500, token);
            await InvokeAsync(() => token.IsCancellationRequested ? Task.CompletedTask : OnSettled.InvokeAsync(value));
        }
        catch (OperationCanceledException)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private static string IconOf(FormulaSuggestion item) => item.Kind switch
    {
        FormulaFieldKind.Reference => Icons.Material.Outlined.Link,
        FormulaFieldKind.Collection => Icons.Material.Outlined.ViewList,
        FormulaFieldKind.Value => Icons.Material.Outlined.Label,
        _ => Icons.Material.Outlined.Functions,
    };

    public async ValueTask DisposeAsync()
    {
        _settle?.Cancel();
        try
        {
            if (_keys is not null)
            {
                await _keys.InvokeVoidAsync("stop");
                await _keys.DisposeAsync();
            }

            if (_module is not null)
            {
                await _module.DisposeAsync();
            }
        }
        catch (JSDisconnectedException)
        {
        }
        catch (JSException)
        {
        }

        _self?.Dispose();
        GC.SuppressFinalize(this);
    }
}
