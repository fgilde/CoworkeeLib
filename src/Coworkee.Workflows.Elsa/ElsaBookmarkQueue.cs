using Coworkee.Workflows.Elsa.Activities;
using Elsa.Common;
using Elsa.Workflows.Helpers;
using Elsa.Workflows.Runtime;
using Elsa.Workflows.Runtime.Filters;
using Elsa.Workflows.Runtime.Messages;
using Elsa.Workflows.Runtime.Options;

namespace Coworkee.Workflows.Elsa;

/// <summary>
/// A transition, change, decision or signal that no wait matched stays in Elsa's bookmark queue only for a wait that began before it but was not stored
/// yet (its run had not committed), and resumes only such waits. Elsa kept the stimulus for ten minutes and resumed every wait stored meanwhile with the
/// same stimulus, so a workflow that began to wait for "Review" went on at once with a document that had reached Review minutes before. The stimulus
/// carries the time it was sent: <see cref="ElsaQueuedStimulusResumer"/> resumes only waits created until then and <see cref="ElsaBookmarkQueueProcessor"/>
/// drops it after <see cref="Lifetime"/>. Stimuli for one instance or bookmark stay queued as Elsa queues them.
/// </summary>
internal sealed class ElsaBookmarkQueue(IBookmarkQueue inner, ISystemClock clock) : IBookmarkQueue
{
    // ponytail: a run that takes longer than this from the wait to its commit misses a stimulus sent meanwhile; raise it if workflows run that long
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(1);

    private const string SentAtProperty = "Coworkee.StimulusSentAt";

    private static readonly HashSet<string> Broadcasts =
    [
        ActivityTypeNameHelper.GenerateTypeName<WorkflowStateReached>(), ActivityTypeNameHelper.GenerateTypeName<EntityChangedTrigger>(),
        ActivityTypeNameHelper.GenerateTypeName<WaitForApproval>(), ActivityTypeNameHelper.GenerateTypeName<SignalReceived>(),
    ];

    public Task EnqueueAsync(NewBookmarkQueueItem item, CancellationToken cancellationToken = default)
    {
        if (item is { WorkflowInstanceId: null, BookmarkId: null, ActivityInstanceId: null } && Broadcasts.Contains(item.ActivityTypeName ?? ""))
        {
            item.Options = new ResumeBookmarkOptions
            {
                Input = item.Options?.Input,
                Properties = new Dictionary<string, object>(item.Options?.Properties ?? new Dictionary<string, object>()) { [SentAtProperty] = clock.UtcNow.ToString("O") },
            };
        }

        return inner.EnqueueAsync(item, cancellationToken);
    }

    /// <summary>When a queued broadcast stimulus was sent; <c>null</c> for everything else.</summary>
    public static DateTimeOffset? SentAt(ResumeBookmarkOptions? options) =>
        options?.Properties?.TryGetValue(SentAtProperty, out var value) == true
        && DateTimeOffset.TryParse(value?.ToString(), null, System.Globalization.DateTimeStyles.RoundtripKind, out var sentAt) ? sentAt : null;

    /// <summary>The options without the time, as the resumed instance gets them.</summary>
    public static ResumeBookmarkOptions WithoutSentAt(ResumeBookmarkOptions options) => new()
    {
        Input = options.Input,
        Properties = options.Properties?.Where(p => p.Key != SentAtProperty).ToDictionary(p => p.Key, p => p.Value),
    };
}

/// <summary>A queued broadcast stimulus resumes only waits created until it was sent; everything else resumes as in Elsa.</summary>
internal sealed class ElsaQueuedStimulusResumer(IWorkflowResumer inner, IBookmarkStore bookmarks) : IWorkflowResumer
{
    public async Task<IEnumerable<RunWorkflowInstanceResponse>> ResumeAsync(BookmarkFilter filter, ResumeBookmarkOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (ElsaBookmarkQueue.SentAt(options) is not { } sentAt)
        {
            return await inner.ResumeAsync(filter, options, cancellationToken);
        }

        var earlier = (await bookmarks.FindManyAsync(filter, cancellationToken)).Where(b => b.CreatedAt <= sentAt).Select(b => b.Id).ToList();
        return earlier.Count == 0 ? [] : await inner.ResumeAsync(new BookmarkFilter { BookmarkIds = earlier }, ElsaBookmarkQueue.WithoutSentAt(options!), cancellationToken);
    }

    public Task<IEnumerable<RunWorkflowInstanceResponse>> ResumeAsync<TActivity>(object stimulus, ResumeBookmarkOptions? options = null, CancellationToken cancellationToken = default)
        where TActivity : global::Elsa.Workflows.IActivity => inner.ResumeAsync<TActivity>(stimulus, options, cancellationToken);

    public Task<RunWorkflowInstanceResponse?> ResumeAsync(string bookmarkId, IDictionary<string, object> input, CancellationToken cancellationToken = default) =>
        inner.ResumeAsync(bookmarkId, input, cancellationToken);

    public Task<IEnumerable<RunWorkflowInstanceResponse>> ResumeAsync<TActivity>(object stimulus, string? workflowInstanceId, ResumeBookmarkOptions? options = null,
        CancellationToken cancellationToken = default)
        where TActivity : global::Elsa.Workflows.IActivity => inner.ResumeAsync<TActivity>(stimulus, workflowInstanceId, options, cancellationToken);

    public Task<RunWorkflowInstanceResponse?> ResumeAsync<TActivity>(string bookmarkId, ResumeBookmarkOptions? options = null, CancellationToken cancellationToken = default)
        where TActivity : global::Elsa.Workflows.IActivity => inner.ResumeAsync<TActivity>(bookmarkId, options, cancellationToken);

    public Task<IEnumerable<RunWorkflowInstanceResponse>> ResumeAsync(ResumeBookmarkRequest request, CancellationToken cancellationToken = default) =>
        inner.ResumeAsync(request, cancellationToken);
}

/// <summary>Removes queued broadcast stimuli older than <see cref="ElsaBookmarkQueue.Lifetime"/> before each pass of Elsa's queue worker.</summary>
internal sealed class ElsaBookmarkQueueProcessor(IBookmarkQueueProcessor inner, IBookmarkQueueStore store, ISystemClock clock) : IBookmarkQueueProcessor
{
    public async Task ProcessAsync(CancellationToken cancellationToken = default)
    {
        var expired = (await store.FindManyAsync(new BookmarkQueueFilter { CreatedAtLessThan = clock.UtcNow - ElsaBookmarkQueue.Lifetime }, cancellationToken))
            .Where(item => ElsaBookmarkQueue.SentAt(item.Options) is not null).Select(item => item.Id).ToList();
        if (expired.Count > 0)
        {
            await store.DeleteAsync(new BookmarkQueueFilter { Ids = expired }, cancellationToken);
        }

        await inner.ProcessAsync(cancellationToken);
    }
}
