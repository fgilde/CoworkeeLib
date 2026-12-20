namespace Coworkee.Contracts.DynamicEntities;

public static class DynamicEntitiesPermissions
{
    public const string GroupName = "DynamicEntities";

    public static class Schemas
    {
        /// <summary>Define, publish, archive, import and export schemas; one set of schemas per installation.</summary>
        public const string Manage = "DynamicEntities.Schemas.Manage";
    }

    public static class Mappings
    {
        /// <summary>Define, change and delete mappings between sets; one set of mappings per installation.</summary>
        public const string Manage = "DynamicEntities.Mappings.Manage";
    }

    /// <summary>The group of a schema's own permissions (<see cref="DynamicPermissionMode.Own"/>).</summary>
    public static string Group(string key) => $"Dynamic.{key}";

    /// <summary>See the records of the schema <paramref name="key"/>.</summary>
    public static string View(string key) => $"Dynamic.{key}.View";

    public static string Create(string key) => $"Dynamic.{key}.Create";

    public static string Edit(string key) => $"Dynamic.{key}.Edit";

    public static string Delete(string key) => $"Dynamic.{key}.Delete";

    public static string Import(string key) => $"Dynamic.{key}.Import";

    public static string Export(string key) => $"Dynamic.{key}.Export";
}
