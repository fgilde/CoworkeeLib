using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Chat;
using Coworkee.Core.Results;

namespace Coworkee.Chat;

[RequiresPermission(ChatPermissions.Use)]
[Description("Finds people to chat with, a page at a time: those with a direct chat first (newest first), then the others by name; Search keeps the people whose name or email contains every word.")]
public sealed record GetChatContactsQuery(string? Search = null, int Skip = 0, int Take = 50) : IQuery<Result<IReadOnlyList<ChatContactDto>>>;
