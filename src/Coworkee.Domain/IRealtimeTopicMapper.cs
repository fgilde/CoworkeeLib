namespace Coworkee.Domain;

public interface IRealtimeTopicMapper
{
    IEnumerable<string> TopicsFor(object entity);

    /// <summary>Payload-free signals like <see cref="IHasRealtimeSignals"/>, for entities that cannot carry the interface (e.g. ASP.NET Identity types).</summary>
    IEnumerable<string> SignalsFor(object entity) => [];
}
