using Coworkee.Client.Blazor.Realtime;
using Coworkee.Widgets;

namespace Coworkee.Client.Blazor.Cms.Widgets;

/// <summary>
/// Realtime of web components inside the app: the app's own hub connection (<see cref="RealtimeClient"/>), for a signed-in user only, like the loader's
/// realtime on other sites. The hub decides which topics the user may follow.
/// </summary>
internal sealed class AppWidgetRealtime(RealtimeClient realtime, IWidgetSession session) : IWidgetRealtime
{
    public async Task<IAsyncDisposable?> SubscribeAsync(string topic, Func<Task> changed) =>
        session.IsSignedIn ? await realtime.SubscribeAsync(topic, _ => changed()) : null;
}
