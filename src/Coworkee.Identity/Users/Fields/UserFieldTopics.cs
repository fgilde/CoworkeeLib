using Coworkee.Contracts.Settings;
using Coworkee.Domain;
using Microsoft.Extensions.DependencyInjection;
using Nextended.Core.Attributes;

namespace Coworkee.Identity.Users.Fields;

/// <summary>A changed user field reaches every client through the global settings topic, so profiles, forms and tables reload the definitions.</summary>
[RegisterAs(typeof(IRealtimeTopicMapper), ServiceLifetime = ServiceLifetime.Singleton)]
public sealed class UserFieldTopics : IRealtimeTopicMapper
{
    public IEnumerable<string> TopicsFor(object entity) => entity is UserField ? [SettingTopics.Global] : [];
}
