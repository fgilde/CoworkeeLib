# Assistant

The assistant lets an AI coding tool that is already installed on your computer work on a Coworkee app: Claude Code, OpenAI Codex CLI or Gemini CLI. For each run it connects the tool to the [MCP server of the CLI](mcp.md). The tool then adds modules, entities, properties, options and migrations with the same commands you would type, and looks things up in the docs with `search_docs`.

!!! note "Your own account and quota"
    The assistant brings no AI of its own and no subscription. It starts the tool you installed, signed in with your account, and every answer counts towards your plan or API quota there.

You can use it in three places:

| Where | How |
|---|---|
| Command line | `coworkee assistant` starts the tool in its own terminal UI in the app's folder |
| [Coworkee Studio](studio.md#assistant) | The robot in the title bar opens a chat panel, both while you design a new app and when an existing one is open |
| [IDE extensions](ide-extensions.md#assistant) | The page *Assistant* in the tool window of Visual Studio and Rider |

## Supported tools

The CLI and the Studio look for a tool's program on the `PATH` (on Windows as `.exe`, `.cmd` or `.bat`) and in the folders the installers use (`~/.local/bin`, `~/.claude/local`, the npm folder, `/opt/homebrew/bin`, `/usr/local/bin`). They do not start it to check. Install one and sign in to it once in a terminal:

| Tool | Install | How the assistant runs it |
|---|---|---|
| [Claude Code](https://code.claude.com/docs/en/setup) | Native installer or npm | `claude -p --output-format stream-json`, the MCP server from a temporary file with `--mcp-config` and `--strict-mcp-config`, the note on Coworkee with `--append-system-prompt`, the allowed tools with `--allowedTools`, the next turn with `--resume` |
| [OpenAI Codex CLI](https://developers.openai.com/codex/cli) | npm or Homebrew | `codex exec --json` with the sandbox `read-only`, the MCP server and the note as `-c` overrides of this run, the next turn with `codex exec resume` |
| [Gemini CLI](https://geminicli.com/docs/get-started/installation/) | npm or Homebrew | headless with `--output-format stream-json`; Gemini CLI reads MCP servers only from settings files, so the run gets a temporary copy of the machine's system settings with the Coworkee server added (`GEMINI_CLI_SYSTEM_SETTINGS_PATH`) and `--allowed-mcp-server-names coworkee`; the next turn with `--resume` |

This configuration only exists for one run: nothing is written into the tool's own settings, your other MCP servers stay as they are, and the temporary files are deleted afterwards. The prompt is passed through the tool's standard input, never on a command line. The tool gets no key or password from the assistant; it uses its own sign-in.

Ollama is not offered: it runs models but has no agent of its own that reads files and calls MCP tools step by step, and building such a loop into the CLI is out of scope.

## What the tool may do

In the Studio and the IDE the tool runs headless, so nobody is there to answer its questions. What it may do is therefore set by one switch, **May change the app**, which covers files and Coworkee commands alike.

While the switch is off (the default), the tool may only read the app's files and call the Coworkee tools that change nothing. The server then runs as `coworkee mcp --read-only` and offers only `list_options`, `get_spec_schema`, `get_spec_example`, `validate_spec`, `run_doctor` and `search_docs`; `add_module`, `remove_entity`, `add_migration`, `update_packages`, `create_app` and the others do not exist for the tool. Anything else it tries is refused, and the answer lists it as *Not allowed*.

With **May change the app** on, the tool gets every Coworkee tool and may also do this:

| Tool | Additionally |
|---|---|
| Claude Code | Edit and write files, run `dotnet` and `coworkee` commands (`--permission-mode acceptEdits`) |
| Codex | Write in the app's folder and run commands in its sandbox (`--sandbox workspace-write`) |
| Gemini CLI | Edit files (`--approval-mode auto_edit`) |

The assistant never uses the switches that turn off all of a tool's permission checks (`--dangerously-skip-permissions`, `bypassPermissions`, `danger-full-access`, `yolo`). With `coworkee assistant` the tool asks you itself, as in any other terminal session.

## Command line

```bash
cd Shop
coworkee assistant              # the only installed tool, or a choice
coworkee assistant --tool codex
```

The command starts the tool in the folder of the app (the current folder or the nearest one above it with a `.slnx`). While the tool runs, Ctrl+C goes to the tool. If no tool is installed, the command prints where to get one and exits with 1. If several are installed and there is no terminal to ask in (scripts, CI), it needs `--tool`.

`coworkee` without arguments shows the logo and a short menu in a terminal: the assistant first, then a new app, running the app, Coworkee Studio and the help. When its output is redirected, in CI (`CI` set) or without a terminal it prints the help instead. The logo never appears in redirected output, with `coworkee mcp` or with `--json`. `NO_COLOR` turns its colors off.

![coworkee without arguments in a terminal: the logo, the menu and the prompt](../assets/screenshots/cli-menu-wide.webp){ width=620 }

Terminals narrower than 60 columns get a small logo:

![The same in a terminal of 50 columns](../assets/screenshots/cli-menu-narrow.webp){ width=360 }

When no tool is installed:

![coworkee assistant without an installed tool: where to get one](../assets/screenshots/cli-assistant-none.webp){ width=620 }

## Studio and IDE

![The assistant panel in Coworkee Studio: the answer with the tool calls above it](../assets/screenshots/studio-assistant-dark.webp)

![The assistant page of the Visual Studio and Rider tool window](../assets/screenshots/ide-assistant-light.webp)

A run shows the answer as it streams in, with every tool call above it (`list_options Modules`, `add_module Sales`, a file read). **Cancel** stops the tool and everything it started. Each question continues the conversation until you choose **New conversation**.

- With an app open, the tool works in the app's folder. If the run changed the app's files and the app is still shown, the Studio reads it again, so the overview or the wizard shows the current modules and options. If the wizard holds changes you have not applied yet, the Studio asks first (**Read the app again** or **Keep my changes**). In the IDE, projects the run added or changed are reloaded. Only one run goes at a time, even with the IDE open in several windows.
- While you design a new app in the Studio, the tool gets the current spec as `spec.json` and answers with a changed spec as a `json` block, which the wizard takes over. The file lies in a new temporary folder for each conversation (readable only by you on Linux and macOS, deleted when you start a new conversation or close the Studio). In this mode the tool cannot create the app or change files, whatever the switch says (read-only server, no file tools): you create the app yourself with **Create the app**.
- Closing Studio ends a running tool and everything it started, including `coworkee mcp`, and removes its temporary files.
