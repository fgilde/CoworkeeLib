using Coworkee.Contracts.Chat;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Coworkee.Chat;

/// <summary>
/// At start answers the mentions of the assistant whose answer was lost when the server stopped (<see cref="ChatAiAnswers"/> answers in process):
/// a note to ask again, so no chat keeps showing the assistant thinking. Mentions older than <see cref="MaxAge"/> stay as they are, and so do answers
/// another instance writes right now (it holds <see cref="ChatAiAnswers.Lock"/>).
/// </summary>
// ponytail: a mention saved in the milliseconds before its instance takes the lock gets the note instead of the answer; a row per started answer if that ever shows
internal sealed class ChatAiAborted(IServiceScopeFactory scopes, TimeProvider clock, ILogger<ChatAiAborted> logger) : IHostedService
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);

    // what the saved HTML of a mention of the assistant holds, to narrow the query; the parsed mentions decide (the same words may be typed text)
    private const string AiMention = "data-id=\"ai\"";

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await AnswerAsync(scopes, clock, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // the database may not exist yet (tests, a first start before the migrations); the next start tries again
            logger.LogDebug(exception, "Unanswered mentions of the assistant were not looked at");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public static async Task AnswerAsync(IServiceScopeFactory scopes, TimeProvider clock, CancellationToken cancellationToken)
    {
        List<Open> open;
        await using (var scope = scopes.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>();
            var since = clock.GetUtcNow() - MaxAge;
            var messages = db.Set<ChatMessage>().IgnoreQueryFilters();
            open = await messages
                .Where(m => m.DeletedAt == null && m.FromUserId != ChatAi.UserId && m.SentAt >= since && m.Html != null && m.Html.Contains(AiMention)
                    && !messages.Any(a => a.ReplyToId == m.Id && a.FromUserId == ChatAi.UserId))
                .Select(m => new Open(m.Id, m.ConversationId, m.TenantId, m.FromUserId, m.Html!)).ToListAsync(cancellationToken);
        }

        foreach (var mention in open.Where(m => ChatHtml.Mentions(m.Html).Any(x => x.Kind == ChatMentionItem.Ai)))
        {
            using var acting = CurrentUserScope.Begin(new Asker(mention.UserId, mention.TenantId));
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ChatAiAnswers>().AbortedAsync(mention.ConversationId, mention.Id, cancellationToken);
        }
    }

    private sealed record Open(Guid Id, Guid ConversationId, Guid TenantId, Guid UserId, string Html);

    // the one who asked, for the answer's way into the chat: it posts and publishes as for him, no rights needed
    private sealed record Asker(Guid? UserId, Guid? TenantId) : ICurrentUser
    {
        public bool IsAuthenticated => true;

        public IReadOnlyCollection<string> Roles => [];
    }
}
