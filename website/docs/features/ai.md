---
title: "AI assistant and MCP server for .NET business apps"
description: "An AI assistant inside your ASP.NET Core and Blazor app that works through tools with the user's permissions, 14 model providers and an MCP server at /mcp."
---

# AI assistant and MCP

![Assistant window with the list of conversations and an answer with tool chips](../assets/screenshots/mcp-ai-window-dark.png){ .shot loading=lazy }

The assistant opens from a button at the bottom right (or `Ctrl+I`) for users with `Ai.Chat`. It answers as the signed-in user, through the same requests the UI sends, so it sees and changes exactly what that person may see and change. The chips under an answer list the tools it called.

## Tools are the requests you already have

There is no separate tool layer to maintain. Every module request that returns a `Result` and carries `[RequiresPermission]` or `[AiTool]` becomes a tool. Its `[Description]` tells the model what it does, and the request type is the input schema:

```csharp
[RequiresPermission(CatalogPermissions.Brands.View)]
[Description("Lists brands, optionally filtered by name.")]
public sealed record GetBrandsQuery(string? Search) : IQuery<Result<IReadOnlyList<BrandDto>>>;
```

`[AiTool(Exclude = true)]` keeps a request out, which makes sense for anything that changes permissions. With the OData module the assistant also gets `list_data_sets` and `query_data`, which read any registered entity set under the same row filters as the tables. In the demo it can therefore answer questions about the 100,000 sales orders without a tool written for it.

If a request has several `[RequiresPermission]` attributes, the user needs all of them to use the tool. Modules bring tools of their own the same way, such as `global_search` over the [global search](../web/global-search.md) and `generate_report`, which builds a [report from a description](../modules/reporting.md#create-a-report-with-ai).

Queries run right away. Commands wait for your confirmation:

![The assistant waits for confirmation before running a destructive command](../assets/screenshots/mcp-ai-confirm-light.png){ .shot loading=lazy }

The window shows what the assistant wants to run, with secrets masked, and nothing happens until you click *Run*. Text planted in a record or in the chat therefore cannot change anything by itself. A waiting call is stored encrypted and runs at most once, even if two tabs click at the same moment.

Answers stream in as Markdown, made safe for display: raw HTML shows as text, images become links, and external links lose their query string so they cannot carry data out.

**Status:** with several API instances, pending assistant calls need a shared Data Protection key ring, and the guard that keeps one user from running two answers at once works per instance.

## The assistant guides you through the app

Ask "where do I change the colors?" and the assistant opens the menu and puts a coach mark on *Themes*, with a short explanation and *Got it*. "Only the products of Werkbank" sets the facets of the open list. "Show me how to add a product" opens the create dialog prefilled, and you save it yourself. "Add a product" creates it (after your confirmation) and opens the result.

The assistant finds every page you may open, including detail pages. It only goes to another page when you asked for that; otherwise it offers a *Go there* button.

![Coach mark of the assistant on a menu entry](../assets/screenshots/ai-guide-coach-mark-light.webp){ .shot loading=lazy }

This works in every app without code. With `[EntityPage]` on a DTO, created records link to their page, and `GuideAnchor` marks places of your own ([guiding the user](../modules/ai.md#guiding-the-user)).

## In chats

Type `@AI` in a chat with other people to ask the assistant there. It answers in the chat for everyone, with the permissions of the person who mentioned it. Your own AI chats are in the chat list next to the chats with people. They open as panels too, and you can attach files ([chat](../modules/chat.md#the-assistant-in-a-chat)).

![The assistant answers in a chat of people](../assets/screenshots/chat-ai-mention-light.webp){ .shot }

## 14 providers, switched at runtime

The model sits behind `IChatClient` from `Microsoft.Extensions.AI`. Host admins pick it under **Administration > System > AI**. The next message already uses it, without a restart.

| Provider | Id | | Provider | Id |
|---|---|---|---|---|
| Anthropic (default) | `anthropic` | | Groq | `groq` |
| OpenAI | `openAI` | | DeepSeek | `deepSeek` |
| Azure OpenAI | `azureOpenAI` | | xAI Grok | `xai` |
| Google Gemini | `gemini` | | Together AI | `together` |
| OpenRouter | `openRouter` | | Fireworks AI | `fireworks` |
| Mistral | `mistral` | | Ollama (local) | `ollama` |
| Custom, OpenAI-compatible | `openAICompatible` | | LM Studio (local) | `lmStudio` |

The key is stored encrypted and never sent back to the browser. *Test connection* sends a short prompt plus a tool call probe, which is worth doing before you blame the framework: small local models call tools less reliably. Your own features (a summary button, say) get a client on the same connection from `AiConnections.CreateClientAsync`.

## The app as an MCP server

Every app also serves its tools at `/mcp` over Streamable HTTP. Claude Desktop, Claude Code, VS Code or Cursor connect with a personal API key and act as its owner; no AI provider is involved.

```bash
claude mcp add --transport http myapp https://myapp.example/mcp --header "Authorization: Bearer cwk_..."
```

Keys are created under *Account > API keys* with an expiry of 7 to 365 days and a subset of the user's own permissions. The server stores only a SHA-256 hash and re-checks the user's current permissions on every request. `tools/list` shows only what the caller may use, commands are flagged destructive so the client asks first, and every call ends up in the AI tool call audit.

The CLI has an MCP server of its own, `coworkee mcp`, for the step before: an agent on your machine writes and validates an app spec, creates the app and adds modules and entities with the same commands you would type.

Reference: [AI assistant and MCP](../modules/ai.md), [MCP server of the app](../modules/mcp.md), [API keys](../security/api-keys.md), [MCP server of the CLI](../getting-started/mcp.md).
