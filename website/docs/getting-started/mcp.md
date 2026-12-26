# MCP server of the CLI

`coworkee mcp` runs a [Model Context Protocol](https://modelcontextprotocol.io) server over stdio. An AI agent such as Claude Code or Claude Desktop can then plan an app with you, write its spec, create it and add modules and entities, with the same commands you would type.

This MCP server belongs to the command line and runs on your machine. A generated app has an MCP endpoint of its own under `/mcp` with the app's tools, see [AI assistant and MCP](../modules/ai.md).

## Register it

The CLI must be installed as a global tool (`dotnet tool install -g Coworkee.Cli`).

=== "Claude Code"

    ```bash
    claude mcp add coworkee -- coworkee mcp
    ```

=== "Claude Desktop"

    ```json title="claude_desktop_config.json"
    {
      "mcpServers": {
        "coworkee": { "command": "coworkee", "args": ["mcp"] }
      }
    }
    ```

=== "VS Code"

    ```json title=".vscode/mcp.json"
    {
      "servers": {
        "coworkee": { "type": "stdio", "command": "coworkee", "args": ["mcp"] }
      }
    }
    ```

Other clients take the same command: `coworkee` with the argument `mcp`. `coworkee mcp --help` prints these snippets.

`coworkee mcp --read-only` offers only the tools that change nothing: `list_options`, `get_spec_schema`, `get_spec_example`, `validate_spec`, `run_doctor` and `search_docs`. The others are not listed and cannot be called. Use it for a client that may give advice but must not change the app; the [assistant](assistant.md) starts the server this way while *May change the app* is off. Every tool declares whether it only reads (`ReadOnly` of its `McpServerTool` attribute, which clients see as `readOnlyHint`), and a test fails when a tool leaves that out.

## Tools

| Tool | What it does |
|---|---|
| `list_options` | The [options](cli.md#options) with id, kind, default, choices, pros, cons and when to use them; optionally one group |
| `get_spec_schema` | JSON Schema of an [app spec](cli.md#app-specs) |
| `get_spec_example` | A complete example spec |
| `validate_spec` | Checks a spec and, when a folder is given, its logo and media files; `warn` lines name options that are ignored because the option they need is off |
| `create_app` | `coworkee new` from a spec, or from a name and options, in a folder; `users` adds development users (`email[:role,role][:admin]`), the answer lists them with their passwords |
| `add_module` | `coworkee module add` with entity, properties, client entity and mapping |
| `add_entity` | `coworkee entity add` |
| `remove_module` | `coworkee module remove`: a module made with `add_module`, with its wiring; `dryRun` lists what would change |
| `remove_entity` | `coworkee entity remove` |
| `add_property`, `change_property`, `remove_property` | `coworkee entity property add`, `change`, `remove`: a property of a generated entity in every file; places not in the generated shape are listed, not changed |
| `import_entities` | `coworkee entity import` (database, OpenAPI or CSV) |
| `add_migration` | `coworkee migrations add` |
| `add_seed` | `coworkee seed add`: a [seed contributor](../fundamentals/persistence.md#seed-contributors) in the migrations project or a module; it only writes the code, the migrations run it |
| `add_option` | `coworkee add` or, with `remove`, `coworkee remove`: options of an existing app such as `reports`, `eventBus rabbitMq` or `languages=fr,it`; `dryRun` returns the plan |
| `run_doctor` | `coworkee doctor` |
| `update_packages` | `coworkee update` |
| `search_docs` | Searches this documentation (the published search index; when offline, only the page titles) |

The tools that change something run the CLI as a child process in the given folder and return its exit code and output, so they behave exactly like the commands. Cancelling a call ends the process and everything it started. `create_app` resolves the files of a spec in the given folder and refuses paths outside it. Creating an app takes a few minutes for the template, the restore and, when needed, the first migration.

## A session

> Create a shop app in C:\work: no samples, no chat, with files and the Forest theme in our green #0a7d5a. It needs customers (name, email) and orders (number, total, order date) that users filter all day.

The agent reads `list_options` and `get_spec_schema`, writes a spec with a `Sales` module, marks `Order` as client entity, checks it with `validate_spec` and calls `create_app`. Afterwards `add_entity` and `add_migration` extend the app the same way.

When an agent connects, the server tells it to work in this order, so a plain request is enough.
