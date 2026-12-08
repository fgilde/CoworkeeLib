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
        .cw-chat-call { align-self: center; display: inline-flex; align-items: center; gap: 6px; max-width: 92%; margin: 4px 0; padding: 3px 12px; border-radius: 14px; font-size: .8rem;
          background: var(--mud-palette-background-gray); color: var(--mud-palette-text-primary); }
        .cw-chat-call .mud-icon-root { color: var(--mud-palette-success); }
        .cw-chat-call.missed .mud-icon-root { color: var(--mud-palette-error); }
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

    /// <summary>The ring and the stage of calls: the stage is dark in every theme (video reads best on it), its accents are the theme's.</summary>
    public const string CallCss = """
        .cw-call-live { flex: none; display: inline-block; width: 8px; height: 8px; border-radius: 50%; background: var(--mud-palette-success); animation: cw-call-blink 1.4s ease-in-out infinite; }
        .cw-call-join .cw-call-live { background: currentColor; margin-inline-start: 6px; }
        .cw-call-join .mud-button-label { white-space: nowrap; }
        @keyframes cw-call-blink { 0%, 100% { opacity: 1; } 50% { opacity: .35; } }
        @keyframes cw-call-pulse { 0% { box-shadow: 0 0 0 0 color-mix(in srgb, var(--mud-palette-success) 60%, transparent); } 70% { box-shadow: 0 0 0 14px transparent; } 100% { box-shadow: 0 0 0 0 transparent; } }
        @keyframes cw-call-in { from { transform: translateY(-12px); opacity: 0; } to { transform: none; opacity: 1; } }
        .cw-call-ring { position: fixed; top: calc(16px + env(safe-area-inset-top, 0px)); inset-inline-end: 16px; z-index: 1500; display: flex; align-items: center; gap: 12px;
          width: 400px; max-width: calc(100vw - 32px); padding: 12px 14px; border-radius: 14px; background: var(--mud-palette-surface); color: var(--mud-palette-text-primary);
          box-shadow: var(--mud-elevation-16); border-inline-start: 4px solid var(--mud-palette-success); animation: cw-call-in .25s ease-out; }
        .cw-call-ring > .mud-avatar { flex: none; animation: cw-call-pulse 1.6s infinite; }
        .cw-call-ring-text { flex: 1; min-width: 0; display: flex; flex-direction: column; }
        .cw-call-ring-actions { flex: none; display: flex; gap: 6px; }
        .cw-call-outcome { flex-wrap: wrap; border-inline-start-color: var(--mud-palette-warning); }
        .cw-call-outcome.busy, .cw-call-outcome.declined { border-inline-start-color: var(--mud-palette-error); }
        .cw-call-outcome > .mud-avatar { animation: none; }
        .cw-call-outcome-actions { flex-basis: 100%; display: flex; gap: 8px; justify-content: flex-end; flex-wrap: wrap; }
        .cw-call-stage { position: fixed; z-index: 1450; bottom: calc(16px + var(--cw-edge-bottom, 0px)); inset-inline-start: calc(16px + var(--cw-edge-start, 0px));
          width: 420px; max-width: calc(100vw - 32px); display: flex; flex-direction: column; overflow: hidden; border-radius: 14px; background: #18181b; color: #f4f4f5;
          box-shadow: 0 12px 40px rgba(0,0,0,.45); animation: cw-call-in .2s ease-out; }
        .cw-call-stage.expanded { inset: calc(12px + env(safe-area-inset-top, 0px)) 12px 12px 12px; width: auto; max-width: none; }
        .cw-call-stage.minimized { width: 340px; }
        .cw-call-stage:fullscreen { inset: 0; border-radius: 0; }
        .cw-call-head { display: flex; align-items: center; gap: 8px; padding: 6px 6px 6px 12px; min-height: 40px; }
        .cw-call-head .mud-icon-button, .cw-call-head .mud-typography { color: inherit; }
        .cw-call-title { min-width: 0; }
        .cw-call-time, .cw-call-count { flex: none; font-size: .75rem; opacity: .75; font-variant-numeric: tabular-nums; display: inline-flex; align-items: center; gap: 2px; }
        .cw-call-grid { display: grid; gap: 6px; padding: 0 8px; height: 250px; grid-template-columns: repeat(auto-fit, minmax(120px, 1fr)); grid-auto-rows: minmax(0, 1fr); }
        .cw-call-stage.expanded .cw-call-grid { flex: 1; height: auto; min-height: 0; grid-template-columns: repeat(auto-fit, minmax(240px, 1fr)); }
        .cw-call-grid.with-screen { grid-template-columns: repeat(auto-fill, minmax(96px, 1fr)); grid-template-rows: minmax(0, 3fr); grid-auto-rows: minmax(0, 1fr); }
        .cw-call-stage.expanded .cw-call-grid.with-screen { grid-template-columns: repeat(auto-fill, minmax(180px, 1fr)); grid-template-rows: minmax(0, 4fr); }
        .cw-call-grid.with-screen .cw-call-tile.screen { grid-column: 1 / -1; }
        .cw-call-tile { position: relative; min-height: 0; overflow: hidden; border-radius: 10px; background: #27272a; display: flex; align-items: center; justify-content: center;
          outline: 2px solid transparent; outline-offset: -2px; transition: outline-color .15s; }
        .cw-call-tile.speaking { outline-color: var(--mud-palette-success); }
        .cw-call-video { position: absolute; inset: 0; }
        .cw-call-video video { width: 100%; height: 100%; object-fit: cover; display: block; }
        .cw-call-video.mirror video { transform: scaleX(-1); }
        .cw-call-tile.screen { background: #000; }
        .cw-call-tile.screen .cw-call-video video { object-fit: contain; }
        .cw-call-avatar { position: relative; display: flex; }
        .cw-call-tile.speaking .cw-call-avatar .mud-avatar { animation: cw-call-pulse 1.2s infinite; }
        .cw-call-name { position: absolute; inset-inline-start: 6px; bottom: 6px; max-width: calc(100% - 12px); display: flex; align-items: center; gap: 4px; padding: 1px 8px;
          border-radius: 10px; font-size: .75rem; background: rgba(0,0,0,.6); color: #fff; }
        .cw-call-status { display: flex; align-items: center; justify-content: center; gap: 8px; min-height: 28px; padding: 4px 8px 0; font-size: .8rem; opacity: .85; }
        .cw-call-controls { display: flex; justify-content: center; align-items: center; gap: 10px; padding: 8px; }
        .cw-call-controls .mud-icon-button { color: #fff; background: rgba(255,255,255,.12); }
        .cw-call-controls .mud-icon-button:hover { background: rgba(255,255,255,.22); }
        .cw-call-controls .mud-icon-button.off { background: var(--mud-palette-error); }
        .cw-call-controls .mud-icon-button.on { background: var(--mud-palette-primary); }
        .cw-call-controls .mud-icon-button.leave { background: var(--mud-palette-error); padding-inline: 18px; border-radius: 24px; }
        @media (max-width: 600px) {
          .cw-call-stage, .cw-call-stage.expanded { inset: env(safe-area-inset-top, 0px) 0 0 0; width: auto; max-width: none; border-radius: 0; }
          .cw-call-stage .cw-call-grid { flex: 1; height: auto; min-height: 0; }
          .cw-call-stage.minimized { inset: auto 8px calc(8px + env(safe-area-inset-bottom, 0px)) 8px; border-radius: 14px; }
          .cw-call-screen-button { display: none !important; }
          .cw-call-ring { inset-inline: 8px; width: auto; max-width: none; }
        }
        """;
}
