using System.Text.Json.Serialization;

namespace Coworkee.Contracts.Data;

[JsonConverter(typeof(JsonStringEnumConverter<FormulaFieldKind>))]
public enum FormulaFieldKind
{
    /// <summary>A value: <c>{Path}</c>.</summary>
    Value,

    /// <summary>A record it refers to: its members follow as <c>{Path.Member}</c>.</summary>
    Reference,

    /// <summary>Records that belong to it: <c>children("Path")</c>, a member of each as <c>children("Path").Member</c>.</summary>
    Collection,
}

/// <summary>
/// A name a formula may read, for the completion and the field explorer of a formula editor: its path (<c>PortOfLoading.UnLoCode</c>; under a
/// collection <c>Containers.Weight</c>), its type for people and what it is.
/// </summary>
public sealed record FormulaFieldDto(string Path, string Type, FormulaFieldKind Kind = FormulaFieldKind.Value);
