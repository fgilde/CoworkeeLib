# Assistant

The assistant lets an AI coding tool that is already installed on your computer work on a Coworkee app: Claude Code, OpenAI Codex CLI or Gemini CLI. Each run connects the tool to the [MCP server of the CLI](mcp.md), so it adds modules, entities, properties, options and migrations with the same commands you would type, and looks things up with `search_docs`.

!!! note "Your own account and quota"
    The assistant brings no AI of its own and no subscription. It starts the tool you installed, signed in with your account, and every answer counts against that tool's plan or API quota.

It is in three places:

| Where | How |
|---|---|
| Command line | `coworkee assistant` starts the tool in its own terminal UI in the app's folder |
| [Coworkee Studio](studio.md#assistant) | The robot in the title bar opens a chat panel, while you design a new app and with an app open |
| [IDE extensions](ide-extensions.md#assistant) | The page *Assistant* in the tool window of Visual Studio and Rider |

## Supported tools

The CLI and the Studio find a tool by its program on the `PATH` (on Windows as `.exe`, `.cmd` or `.bat`) and in the folders its installers use (`~/.local/bin`, `~/.claude/local`, the npm folder, `/opt/homebrew/bin`, `/usr/local/bin`). Finding it never starts it. Install one and sign in to it once in a terminal:

| Tool | Install | How the assistant runs it |
|---|---|---|
| [Claude Code](https://code.claude.com/docs/en/setup) | Native installer or npm | `claude -p --output-format stream-json`, the MCP server from a temporary file with `--mcp-config` and `--strict-mcp-config`, the note on Coworkee with `--append-system-prompt`, the allowed tools with `--allowedTools`, the next turn with `--resume` |
| [OpenAI Codex CLI](https://developers.openai.com/codex/cli) | npm or Homebrew | `codex exec --json` with the sandbox `read-only`, the MCP server and the note as `-c` overrides of this run, the next turn with `codex exec resume` |
| [Gemini CLI](https://geminicli.com/docs/get-started/installation/) | npm or Homebrew | headless with `--output-format stream-json`; Gemini CLI reads MCP servers only from settings files, so the run gets a temporary copy of the machine's system settings with the Coworkee server added (`GEMINI_CLI_SYSTEM_SETTINGS_PATH`) and `--allowed-mcp-server-names coworkee`; the next turn with `--resume` |

The configuration exists for the one run: nothing is written into the tool's own settings, your other MCP servers stay as they are, and the temporary files are deleted afterwards. The prompt goes to the tool's standard input, never into a command line. No key or password goes to the tool; it uses its own sign-in.

Ollama is not offered: it runs models but has no agent of its own that reads files and calls MCP tools step by step, and such a loop does not belong into the CLI.

## What the tool may do

In the Studio and the IDE the tool runs headless, without anybody to answer its questions. Without **May change the app** (the default) it may only read the app's files and call the Coworkee tools that change nothing: the server runs as `coworkee mcp --read-only` and offers only `list_options`, `get_spec_schema`, `get_spec_example`, `validate_spec`, `run_doctor` and `search_docs`, so `add_module`, `remove_entity`, `add_migration`, `update_packages`, `create_app` and the others do not exist for the tool. Anything else is refused and the answer lists it as *Not allowed*. The switch covers files and Coworkee commands alike. With **May change the app** on, the tool gets every Coworkee tool and:

| Tool | Additionally |
|---|---|
| Claude Code | Edit and write files, run `dotnet` and `coworkee` commands (`--permission-mode acceptEdits`) |
| Codex | Write in the app's folder and run commands in its sandbox (`--sandbox workspace-write`) |
| Gemini CLI | Edit files (`--approval-mode auto_edit`) |

The assistant never uses the switches that turn a tool's permission checks off as a whole (`--dangerously-skip-permissions`, `bypassPermissions`, `danger-full-access`, `yolo`). With `coworkee assistant` the tool asks you itself, as in any other terminal session.

## Command line

```bash
cd Shop
coworkee assistant              # the only installed tool, or a choice
coworkee assistant --tool codex
```

It starts in the folder of the app (the folder with the `.slnx` at or above the current one). Ctrl+C belongs to the tool while it runs. Without any tool installed it prints where to get one and exits with 1; with several and no terminal to ask (scripts, CI) it needs `--tool`.

`coworkee` without arguments at a terminal shows the logo and a short menu: the assistant first, then a new app, running the app, Coworkee Studio and the help. Redirected, in CI (`CI` set) or without a terminal it prints the help exactly as before; the logo never appears in redirected output, with `coworkee mcp` or with `--json`. `NO_COLOR` turns its colors off, terminals narrower than 60 columns get a small one.

![coworkee without arguments in a terminal: the logo, the menu and the prompt](../assets/screenshots/cli-menu-wide.webp){ width=620 }

In a terminal narrower than 60 columns the logo is the small one:

![The same in a terminal of 50 columns](../assets/screenshots/cli-menu-narrow.webp){ width=360 }

Without an installed tool:

![coworkee assistant without an installed tool: where to get one](../assets/screenshots/cli-assistant-none.webp){ width=620 }

## Studio and IDE

![The assistant panel in Coworkee Studio: the answer with the tool calls above it](../assets/screenshots/studio-assistant-dark.webp)

![The assistant page of the Visual Studio and Rider tool window](../assets/screenshots/ide-assistant-light.webp)

A run shows the answer as it streams in, with every tool call above it (`list_options Modules`, `add_module Sales`, a file read). **Cancel** stops the tool with everything it started, **New conversation** starts over; otherwise each question continues the conversation.

- With an app open, the tool works in the app's folder. When the run changed the app's files and the app is still shown, Studio reads it again, so its overview or the wizard shows the modules and options as they are now; when the wizard holds changes of its own that are not applied yet, Studio asks first (**Read the app again** or **Keep my changes**). In the IDE, projects the run added or changed are reloaded. One run goes at a time, also with the IDE open in several windows.
- While you design a new app in the Studio, the tool gets the current spec as `spec.json` in a new temporary folder of its own per conversation (readable only by you on Linux and macOS, deleted with a new conversation and when Studio closes) and answers with a changed spec as a `json` block; the wizard takes it over. It can not create the app or change files then, whatever the switch says (read-only server, no file tools): that stays the Studio's **Create the app**.
- Closing Studio ends a running tool with everything it started (`coworkee mcp` among it) and removes its temporary files.
