namespace Coworkee.DynamicEntities.Runtime;

/// <summary>
/// The schemas changed while the work was under way: it asked for a record type of another generation than the one it began with, or for a
/// version this host has not read yet. Nothing was written; the same request succeeds when it is sent again.
/// </summary>
public sealed class DynamicSchemaChangedException() : Exception("The schemas changed meanwhile. Send the request again.")
{
    public const string Code = "dynamic.schema_changed";
}
