using Coworkee.Cli.Spec.Assistant;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Coworkee.Ide.Pages;

/// <summary>
/// The assistant: a chat with an AI coding tool of this machine (Claude Code, Codex, Gemini CLI) in the solution, with <c>coworkee mcp</c> attached.
/// The conversation lives in <see cref="AssistantSession"/>, so it goes on while another page is open.
/// </summary>
public partial class Assistant
{
    private string? _prompt;

    [Inject] private AssistantSession Session { get; set; } = null!;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        Session.Updated += OnUpdated;
    }

    private void Refresh() => Session.Refresh();

    private void Choose(string id) => Session.Tool = Session.Installed.FirstOrDefault(t => t.Tool.Id == id);

    private async Task SendAsync()
    {
        var prompt = _prompt;
        _prompt = null;
        if (!await Session.SendAsync(prompt ?? string.Empty))
        {
            _prompt = prompt;
        }
    }

    private Task KeyAsync(KeyboardEventArgs e) => e is { Key: "Enter", CtrlKey: true } && !string.IsNullOrWhiteSpace(_prompt) ? SendAsync() : Task.CompletedTask;

    private void OnUpdated() => _ = InvokeAsync(StateHasChanged);

    protected override void OnClosed() => Session.Updated -= OnUpdated;
}
