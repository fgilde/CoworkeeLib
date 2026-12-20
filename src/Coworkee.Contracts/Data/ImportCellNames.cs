namespace Coworkee.Contracts.Data;

/// <summary>The names the formula of a computed import field reads the cells of a row by (<see cref="ImportSettings.Expressions"/>).</summary>
public static class ImportCellNames
{
    /// <summary>Column1, Column2, ... for every column, and the letters and digits of each header that starts with a letter (the first column wins a name).</summary>
    public static Dictionary<string, int> Of(IReadOnlyList<string> headers)
    {
        var names = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < headers.Count; i++)
        {
            names[$"Column{i + 1}"] = i;
        }

        for (var i = 0; i < headers.Count; i++)
        {
            var name = new string([.. (headers[i] ?? string.Empty).Where(char.IsAsciiLetterOrDigit)]);
            if (name.Length > 0 && char.IsAsciiLetter(name[0]))
            {
                names.TryAdd(name, i);
            }
        }

        return names;
    }
}
