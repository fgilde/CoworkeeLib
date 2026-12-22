using Coworkee.Contracts.Identity;
using Coworkee.Domain;
using OpenIddict.EntityFrameworkCore.Models;

namespace Coworkee.AuthServer.Clients;

/// <summary><see cref="ClientEvents.Topic"/> for every saved application: edits, deletes, self-registrations and the retention's cleanup.</summary>
internal sealed class ClientRealtimeSignals : IRealtimeTopicMapper
{
    public IEnumerable<string> TopicsFor(object entity) => [];

    public IEnumerable<string> SignalsFor(object entity) => entity is OpenIddictEntityFrameworkCoreApplication<Guid> ? [ClientEvents.Topic] : [];
}
