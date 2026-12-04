using Coworkee.Workflows.Elsa.Activities;
using Elsa.Workflows.Helpers;
using Elsa.Workflows.Runtime;

namespace Coworkee.Workflows.Elsa;

/// <summary>
/// A transition, change, decision or signal that no wait matched is not kept in Elsa's bookmark queue. Elsa keeps such a stimulus for ten minutes and
/// resumes every wait stored meanwhile with the same stimulus, so a workflow that began to wait for "Review" went on at once with a document that had
/// reached Review minutes before. Waits of these activities go on only with what happens while they wait; stimuli for one instance or bookmark stay queued.
/// </summary>
internal sealed class ElsaBookmarkQueue(IBookmarkQueue inner) : IBookmarkQueue
{
    private static readonly HashSet<string> Broadcasts =
    [
        ActivityTypeNameHelper.GenerateTypeName<WorkflowStateReached>(), ActivityTypeNameHelper.GenerateTypeName<EntityChangedTrigger>(),
        ActivityTypeNameHelper.GenerateTypeName<WaitForApproval>(), ActivityTypeNameHelper.GenerateTypeName<SignalReceived>(),
    ];

    public Task EnqueueAsync(NewBookmarkQueueItem item, CancellationToken cancellationToken = default) =>
        item is { WorkflowInstanceId: null, BookmarkId: null, ActivityInstanceId: null } && Broadcasts.Contains(item.ActivityTypeName ?? "")
            ? Task.CompletedTask
            : inner.EnqueueAsync(item, cancellationToken);
}
