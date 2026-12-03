using System.Text.Json;
using System.Text.Json.Serialization;

namespace Coworkee.Webhooks;

public sealed record WebhookEntityChanged(string EntityType, string Key, string Action)
{
    /// <summary>
    /// The row before the change, for filters: the original values of the changed properties of an update (the others are as in the database), every
    /// property of a hard delete. Null for created rows and for rows a watch found (another system wrote them, the old state is unknown).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, JsonElement>? Before { get; init; }

    /// <summary>
    /// The row as the change left it, for filters: every property of a created or updated row, so the filter reads the state of the change, not a later
    /// one of the row by the time the event is relayed (related rows are read as they are then). Null for deleted rows and rows a watch found.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, JsonElement>? After { get; init; }
}
