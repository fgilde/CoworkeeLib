namespace Coworkee.Client.Blazor.Chat;

/// <summary>The look of messages, the composer and the mini chat dock; theme colors only, so every theme and dark mode fit.</summary>
internal static class ChatStyles
{
    public const string Css = """
        .cw-chat-thread { display: flex; flex-direction: column; min-height: 0; height: 100%; }
        .cw-chat-messages { flex: 1; min-height: 0; overflow-y: auto; display: flex; flex-direction: column; gap: 4px; padding: 4px 2px; }
        .cw-chat-row { display: flex; align-items: flex-end; gap: 6px; }
        .cw-chat-row.mine { flex-direction: row-reverse; }
        .cw-chat-bubble { max-width: 78%; padding: 6px 10px; border-radius: 14px; background: var(--mud-palette-background-gray); color: var(--mud-palette-text-primary); overflow-wrap: anywhere; }
        .cw-chat-row.mine .cw-chat-bubble { background: var(--mud-palette-primary); color: var(--mud-palette-primary-text); border-bottom-right-radius: 4px; }
        .cw-chat-row.theirs .cw-chat-bubble { border-bottom-left-radius: 4px; }
        .cw-chat-bubble.deleted { opacity: .7; font-style: italic; }
        .cw-chat-html p { margin: 0; }
        .cw-chat-html ul, .cw-chat-html ol { margin: 2px 0; padding-left: 20px; }
        .cw-chat-html blockquote { margin: 2px 0; padding-left: 8px; border-left: 3px solid currentColor; opacity: .85; }
        .cw-chat-html pre, .cw-chat-html code { font-family: ui-monospace, Consolas, monospace; font-size: .85em; background: rgba(127,127,127,.18); border-radius: 4px; padding: 0 3px; }
        .cw-chat-html pre { padding: 6px; white-space: pre-wrap; }
        .cw-chat-html a { color: inherit; text-decoration: underline; }
        .cw-chat-html a.cw-mention, .cw-chat-html .cw-mention { text-decoration: none; font-weight: 600; padding: 0 4px; border-radius: 8px; background: rgba(127,127,127,.2); }
        .cw-chat-html .cw-restricted { font-weight: 400; font-style: italic; opacity: .8; }
        .cw-chat-html .cw-restricted::before { content: "🔒 "; }
        .cw-chat-sender { font-size: .75rem; font-weight: 600; color: var(--mud-palette-primary); }
        .cw-chat-row.mine .cw-chat-sender { color: inherit; }
        .cw-chat-quote { font-size: .8rem; border-left: 3px solid currentColor; padding-left: 6px; margin-bottom: 4px; opacity: .8; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }
        .cw-chat-meta { font-size: .7rem; opacity: .7; display: flex; gap: 4px; justify-content: flex-end; align-items: center; }
        .cw-chat-muted { opacity: .7; }
        .cw-chat-ellipsis { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; min-width: 0; }
        .cw-chat-image { display: block; border: 0; padding: 0; background: none; cursor: zoom-in; max-width: 100%; }
        .cw-chat-image img { display: block; max-width: 100%; max-height: 220px; border-radius: 8px; margin-top: 4px; }
        .cw-chat-file { display: flex; gap: 6px; align-items: center; width: 100%; border: 0; font: inherit; text-align: start; cursor: pointer; color: inherit; text-decoration: none; margin-top: 4px; padding: 4px 6px; border-radius: 8px; background: rgba(127,127,127,.18); }
        .cw-chat-reactions { display: flex; flex-wrap: wrap; gap: 2px; margin-top: 2px; }
        .cw-chat-reaction { border: 1px solid var(--mud-palette-lines-default); background: var(--mud-palette-surface); color: var(--mud-palette-text-primary); border-radius: 10px; padding: 0 6px; font-size: .75rem; cursor: pointer; }
        .cw-chat-reaction.own { border-color: var(--mud-palette-primary); }
        .cw-chat-actions { opacity: 0; transition: opacity .15s; }
        .cw-chat-row:hover .cw-chat-actions, .cw-chat-actions:focus-within { opacity: 1; }
        @media (hover: none) { .cw-chat-actions { opacity: .6; } }
        .cw-chat-typing { font-size: .75rem; opacity: .7; padding: 0 6px; font-style: italic; }
        .cw-chat-composer { border-top: 1px solid var(--mud-palette-lines-default); padding-top: 4px; }
        .cw-chat-composer.cw-chat-drop { outline: 2px dashed var(--mud-palette-primary); outline-offset: 2px; }
        .cw-chat-context { font-size: .8rem; padding: 2px 6px; border-left: 3px solid var(--mud-palette-primary); margin-bottom: 4px; }
        .cw-chat-editor { min-width: 0; }
        .cw-chat-editor .tt-container, .cw-chat-editor .ql-container { max-height: 140px; overflow-y: auto; }
        /* the hint stays one line with an ellipsis in a narrow composer instead of being cut below the first line */
        .cw-chat-editor .ProseMirror p.is-editor-empty:first-child { position: relative; }
        .cw-chat-editor .ProseMirror p.is-editor-empty:first-child::before { position: absolute; inset-inline: 0; float: none; height: auto; pointer-events: none; }
        .cw-chat-editor .ProseMirror p.is-editor-empty:first-child::before, .cw-chat-editor .ql-editor.ql-blank::before { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
        .cw-chat-thread.compact .cw-chat-editor .ql-toolbar, .cw-chat-thread.compact .cw-chat-editor .tt-toolbar { display: none; }
        /* the assistant: its own avatar, a bubble with an accent, its mention in the AI colors; one look in messages, the editor, the list and its suggestions */
        .cw-chat-ai-avatar { flex: none; color: var(--mud-palette-primary-text) !important;
          background: linear-gradient(135deg, var(--mud-palette-primary), var(--mud-palette-secondary, var(--mud-palette-primary-darken))) !important; }
        .cw-chat-bubble.ai { background: color-mix(in srgb, var(--mud-palette-primary) 9%, var(--mud-palette-surface)); border: 1px solid color-mix(in srgb, var(--mud-palette-primary) 35%, transparent); }
        .cw-chat-bubble.ai.failed { background: color-mix(in srgb, var(--mud-palette-warning) 12%, var(--mud-palette-surface)); border-color: var(--mud-palette-warning); }
        .cw-chat-bubble.ai .cw-chat-sender { display: inline-flex; align-items: center; gap: 4px; }
        .cw-chat-bubble.ai .mud-markdown-body p:last-child { margin-bottom: 0; }
        .cw-chat-html .cw-mention.cw-ai, .cw-chat-editor span.mention[data-id="ai"], .ql-mention-list-item[data-id="ai"] { color: var(--mud-palette-primary-text);
          background: linear-gradient(135deg, var(--mud-palette-primary), var(--mud-palette-secondary, var(--mud-palette-primary-darken))); border-radius: 8px; }
        .ql-mention-list-item[data-id="ai"]::before { content: "✨ "; }
        /* MudEx: the TipTap editor's suggestion rows (.tt-mention-item) carry no data-id, so the assistant's row there looks like a person's; style it
           like the Quill row above once MudBlazor.Extensions renders the id */
        .cw-chat-ai-chip { font-size: .65rem; font-weight: 700; letter-spacing: .04em; padding: 0 5px; border-radius: 6px; color: var(--mud-palette-primary-text);
          background: linear-gradient(135deg, var(--mud-palette-primary), var(--mud-palette-secondary, var(--mud-palette-primary-darken))); }
        .cw-chat-ai-working .cw-ai-typing span { display: inline-block; width: 6px; height: 6px; margin-right: 3px; border-radius: 50%; background: currentColor; animation: cw-chat-ai-dot 1.2s infinite; }
        .cw-chat-ai-working .cw-ai-typing span:nth-child(2) { animation-delay: .2s; }
        .cw-chat-ai-working .cw-ai-typing span:nth-child(3) { animation-delay: .4s; }
        @keyframes cw-chat-ai-dot { 0%, 80%, 100% { opacity: .25; } 40% { opacity: 1; } }
        .cw-chat-person { cursor: pointer; border-radius: 6px; }
        .cw-chat-person:hover { background: var(--mud-palette-action-default-hover); }
        .cw-chat-dock { position: fixed; bottom: var(--cw-edge-bottom, 0px); inset-inline-end: calc(96px + var(--cw-edge-end, 0px)); z-index: 1140; display: flex; flex-direction: row-reverse; align-items: flex-end; gap: 8px; pointer-events: none; }
        .cw-chat-window { pointer-events: auto; width: 328px; background: var(--mud-palette-surface); color: var(--mud-palette-text-primary); border: 1px solid var(--mud-palette-lines-default);
          border-bottom: 0; border-radius: 10px 10px 0 0; box-shadow: var(--mud-elevation-8); display: flex; flex-direction: column; }
        .cw-chat-window.open { height: 440px; }
        .cw-chat-window-head { display: flex; align-items: center; gap: 6px; padding: 4px 4px 4px 8px; cursor: pointer; border-bottom: 1px solid var(--mud-palette-lines-default); min-height: 44px; }
        .cw-chat-window-head .mud-icon-button { padding: 4px; }
        .cw-chat-window-body { flex: 1; min-height: 0; padding: 0 6px 6px; }
        @media (max-width: 600px) {
          .cw-chat-dock { right: 8px; left: 8px; justify-content: flex-start; flex-wrap: wrap-reverse; }
          .cw-chat-window { width: auto; flex: 1 1 140px; }
          .cw-chat-window.open { position: fixed; inset: 0; height: auto; width: auto; border-radius: 0; z-index: 1400; }
        }
        """;
}
