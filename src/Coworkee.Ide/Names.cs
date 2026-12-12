using System.Text.RegularExpressions;

namespace Coworkee.Ide;

public static partial class Names
{
    /// <summary>A name the generators take for modules, entities and properties.</summary>
    public static bool IsIdentifier(string name) => Identifier().IsMatch(name);

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]*$")]
    private static partial Regex Identifier();
}
