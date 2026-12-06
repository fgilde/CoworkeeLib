using System.Text.Json;
using Coworkee.Application.Ai;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.Ai;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;

namespace Coworkee.Ai.Sessions;

/// <summary>
/// Sends messages of a session to <see cref="AiChat"/> and saves question and answer. The answer streams as it comes; it keeps running when
/// the browser goes away, so every open tab of the user sees it once saved.
/// </summary>
internal sealed class AiSessionChat(AiChat chat, CoworkeeDbContext db, ICurrentUser currentUser, TimeProvider clock, AiPendingProtector protector)
{
    private const int MaxHistory = 40;

    private const int MaxTitleLength = 60;

    private const int MaxStoredOutput = 1_000;

    public async Task<IResult> SendAsync(Guid sessionId, AiSendRequest request, CancellationToken cancellationToken)
    {
        if (request is null || (string.IsNullOrWhiteSpace(request.Text) && request.Files is not { Count: > 0 }) || request.Text?.Length > AiChat.MaxMessageLength)
        {
            return Error.Validation(nameof(request.Text), $"Write 1 to {AiChat.MaxMessageLength} characters.").ToProblem();
        }

        if (Files(request.Files) is not { } files)
        {
            return Error.Validation(nameof(request.Files),
                $"Send at most {AiFiles.MaxFiles} files of up to {AiFiles.MaxBytes / 1024 / 1024} MB each, {AiFiles.MaxTotalBytes / 1024 / 1024} MB together.").ToProblem();
        }

        var connection = await chat.ConnectAsync(cancellationToken);
        if (connection.Error is { } unavailable)
        {
            return unavailable.ToProblem();
        }

        if (await LoadAsync(sessionId, cancellationToken) is not { } session)
        {
            return NotFound.ToProblem();
        }

        // a new question leaves an open confirmation behind
        foreach (var waiting in session.Messages.Where(m => m.Pending is not null && m.Decision is null))
        {
            waiting.Decision = AiDecisions.Declined;
        }

        var question = Add(session, "user", Question(request.Text, files));
        var first = session.Title == AiSessionHandlers.NewTitle;
        if (first)
        {
            session.Title = Title(string.IsNullOrWhiteSpace(request.Text) ? question.Text : request.Text); // the names of the files only when there is no text
        }

        await db.SaveChangesAsync(cancellationToken);
        return new AiStreamResult(async emit =>
        {
            var history = History(session, before: null);
            if (files.Count > 0 && history.Count > 0)
            {
                // the files go with this question only; the conversation keeps their names
                history[^1] = new ChatMessage(ChatRole.User, [new TextContent(history[^1].Text), .. AiFiles.Contents(files, connection.Value)]);
            }

            var turn = await chat.RunAsync(connection.Value, history, null, emit, request.Ui, CancellationToken.None, session.Id);
            if (turn.Error is not null)
            {
                session.Messages.Remove(question);
                db.Remove(question);
                // the question is gone, so is the title it gave
                if (first)
                {
                    session.Title = AiSessionHandlers.NewTitle;
                }
            }

            return await FinishAsync(session, turn);
        });
    }

    public async Task<IResult> ConfirmAsync(Guid sessionId, AiConfirmRequest request, CancellationToken cancellationToken)
    {
        var connection = await chat.ConnectAsync(cancellationToken);
        if (connection.Error is { } unavailable)
        {
            return unavailable.ToProblem();
        }

        if (await LoadAsync(sessionId, cancellationToken) is not { } session)
        {
            return NotFound.ToProblem();
        }

        var waiting = session.Messages.OrderBy(m => m.At).LastOrDefault();
        if (waiting is not { Pending: { } pending } || protector.Calls(pending) is not { } calls || calls.All(c => c.Output is not null))
        {
            return NothingToConfirm.ToProblem();
        }

        // decided once, atomically: of two clicks or tabs only one decision wins; the same decision again goes on where the first stopped
        var decision = request.Approve ? AiDecisions.Approved : AiDecisions.Declined;
        if (waiting.Decision is null)
        {
            await db.Set<AiChatMessage>().Where(m => m.Id == waiting.Id && m.Decision == null)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.Decision, decision), cancellationToken);
            await db.Entry(waiting).ReloadAsync(cancellationToken);
        }

        if (waiting.Decision != decision)
        {
            return Error.Conflict("ai.decided", "This was already decided otherwise.").ToProblem();
        }

        return new AiStreamResult(async emit =>
        {
            var turn = await chat.RunAsync(connection.Value, History(session, before: waiting), ct => DecideAsync(waiting, request.Approve, emit, ct), emit, request.Ui,
                CancellationToken.None, session.Id);
            return await FinishAsync(session, turn);
        });
    }

    private static readonly Error NothingToConfirm = Error.Conflict("ai.nothing_to_confirm", "Nothing waits for a confirmation.");

    // under the assistant's guard: the round is read fresh, so calls a parallel confirmation already ran are not run again
    private async Task<AiResume?> DecideAsync(AiChatMessage waiting, bool approve, Func<AiStreamEvent, Task> emit, CancellationToken cancellationToken)
    {
        await db.Entry(waiting).ReloadAsync(cancellationToken);
        if (protector.Calls(waiting.Pending!) is not { } calls || calls.All(c => c.Output is not null))
        {
            return null;
        }

        return await chat.DecideAsync(waiting.Text, calls, approve, emit, async () =>
        {
            waiting.Pending = protector.Update(waiting.Pending!, calls);
            await db.SaveChangesAsync(CancellationToken.None);
        }, cancellationToken);
    }

    private static readonly Error NotFound = Error.NotFound("ai.session_not_found", "The conversation does not exist.");

    private Task<AiChatSession?> LoadAsync(Guid sessionId, CancellationToken cancellationToken) =>
        AiSessionHandlers.Mine(db, currentUser).Include(s => s.Messages).SingleOrDefaultAsync(s => s.Id == sessionId, cancellationToken);

    private async Task<AiStreamEvent> FinishAsync(AiChatSession session, Result<AiTurn> turn)
    {
        if (turn.Error is { } failed)
        {
            session.UpdatedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(CancellationToken.None);
            return new AiStreamEvent(AiStreamEvent.Error, Text: failed.Message);
        }

        var answer = Add(session, "assistant", turn.Value.Text);
        // the result stays in the audit; the conversation keeps enough of it to link to what was created
        var calls = turn.Value.Calls.Select(c => c with { Output = c.Output is { Length: > MaxStoredOutput } output ? output[..MaxStoredOutput] : c.Output }).ToList();
        answer.ToolCalls = calls.Count > 0 ? JsonSerializer.Serialize(calls, JsonSerializerOptions.Web) : null;
        answer.Pending = turn.Value.Pending is { } pending ? protector.Create(pending) : null;
        await db.SaveChangesAsync(CancellationToken.None);
        return new AiStreamEvent(AiStreamEvent.Done, Message: answer.ToDto());
    }

    private AiChatMessage Add(AiChatSession session, string role, string text)
    {
        var now = clock.GetUtcNow();
        var message = new AiChatMessage { SessionId = session.Id, Role = role, Text = text, At = now };
        session.Messages.Add(message);
        db.Add(message);
        session.UpdatedAt = now;
        return message;
    }

    /// <summary>The newest turns that fit the limits, starting with a question; text only, the tool details stay in the audit.</summary>
    private static List<ChatMessage> History(AiChatSession session, AiChatMessage? before)
    {
        var history = new List<AiChatMessage>();
        var length = 0;
        foreach (var message in session.Messages.Where(m => m.Text.Length > 0 && (before is null || m.At < before.At)).OrderByDescending(m => m.At))
        {
            length += message.Text.Length;
            if (history.Count >= MaxHistory || (length > AiChat.MaxConversationLength && history.Count > 0))
            {
                break;
            }

            history.Insert(0, message);
        }

        return [.. history.SkipWhile(m => m.Role != "user").Select(m => new ChatMessage(m.Role == "user" ? ChatRole.User : ChatRole.Assistant, m.Text))];
    }

    /// <summary>The files of a message, null when there are too many, one is too large or not Base64.</summary>
    private static List<AiChatFile>? Files(IReadOnlyList<AiFileDto>? files)
    {
        if (files is not { Count: > 0 })
        {
            return [];
        }

        if (files.Count > AiFiles.MaxFiles)
        {
            return null;
        }

        var decoded = new List<AiChatFile>();
        foreach (var file in files)
        {
            if (string.IsNullOrWhiteSpace(file?.Name) || file.Name.Length > 200 || file.Data is null || file.Data.Length > (AiFiles.MaxBytes / 3 + 1) * 4)
            {
                return null;
            }

            var bytes = new byte[file.Data.Length * 3 / 4 + 3];
            if (!Convert.TryFromBase64String(file.Data, bytes, out var length) || length == 0 || length > AiFiles.MaxBytes)
            {
                return null;
            }

            decoded.Add(new AiChatFile(Path.GetFileName(file.Name.Trim()), string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType.Trim(),
                bytes.AsMemory(0, length)));
        }

        return decoded.Sum(f => (long)f.Content.Length) > AiFiles.MaxTotalBytes ? null : decoded;
    }

    private static string Question(string? text, List<AiChatFile> files)
    {
        var question = text?.Trim() ?? string.Empty;
        if (files.Count == 0)
        {
            return question;
        }

        var names = "📎 " + string.Join(", ", files.Select(f => f.Name));
        return question.Length == 0 ? names : $"{question}\n\n{names}";
    }

    private static string Title(string text)
    {
        var line = text.ReplaceLineEndings(" ").Trim();
        return line.Length > MaxTitleLength ? line[..MaxTitleLength].TrimEnd() + "…" : line;
    }
}
