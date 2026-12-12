# Coworkee.Testing

Database fixture (Postgres or SQL Server container, SQLite file), test users and a web application factory for Coworkee apps.

Part of [Coworkee](https://framework.coworkee.de/), a modular application framework for .NET 10, Blazor and Aspire. Start a new app with the CLI:

```bash
dotnet tool install -g Coworkee.Cli
coworkee new MyApp
```

Or add the package to an existing one:

```bash
dotnet add package Coworkee.Testing
```

## A fake Claude for assistant tests

`FakeClaude` stands in for the Claude API: queue what the model answers (`Text`, `ToolUse`, `Refuse`), hand it to the HTTP client of the Anthropic provider and read what your app sent (`Requests`, `FakeClaude.ToolResults(request)`). Tests of the assistant and of your tools run without a key and without network.

## Documentation

- [Coworkee.Testing](https://framework.coworkee.de/testing/)
- [All packages](https://framework.coworkee.de/reference/packages/)
- [Getting started](https://framework.coworkee.de/getting-started/installation/)

Source: [github.com/fgilde/CoworkeeLib](https://github.com/fgilde/CoworkeeLib) · License: MIT
