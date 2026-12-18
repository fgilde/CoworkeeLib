namespace Coworkee.Contracts.DynamicEntities;

public static class DynamicEntitiesTopics
{
    /// <summary>
    /// A payload-free signal to every signed-in user of every tenant whenever a schema or one of its versions changed: schemas belong to the
    /// installation, so the schema pages and the clients' schema store reload on it.
    /// </summary>
    public const string Schemas = "global:dynamic-schemas";
}
