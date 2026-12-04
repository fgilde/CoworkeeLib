namespace Coworkee.Workflows.Elsa;

/// <summary>Elsa's clock is the app's <see cref="TimeProvider"/>: delays and timers follow a fake time in tests.</summary>
internal sealed class ElsaClock(TimeProvider time) : global::Elsa.Common.ISystemClock
{
    public DateTimeOffset UtcNow => time.GetUtcNow();
}
