using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Coworkee.Widgets.Build;

/// <summary>Writes the guard sheet followed by every input scoped under the widget root; the file is only touched when its content changes.</summary>
public sealed class ScopeWidgetsCss : Microsoft.Build.Utilities.Task
{
    [Required] public ITaskItem[] Inputs { get; set; } = [];
    [Required] public string Output { get; set; } = "";

    public override bool Execute()
    {
        var parts = new List<string> { CssScoper.Guard };
        foreach (var input in Inputs)
        {
            if (!File.Exists(input.ItemSpec)) { Log.LogError("Stylesheet not found: {0}", input.ItemSpec); return false; }
            parts.Add(CssScoper.Scope(File.ReadAllText(input.ItemSpec)));
        }
        var content = string.Join("\n", parts);
        if (File.Exists(Output) && File.ReadAllText(Output) == content) return true;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(Output))!);
        File.WriteAllText(Output, content);
        return true;
    }
}
