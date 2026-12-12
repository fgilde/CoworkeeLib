using System.Runtime.InteropServices;
using Microsoft.VisualStudio.Shell;

namespace Coworkee.VisualStudio.ToolWindow
{
    /// <summary>The "Coworkee" tool window: the host's page in WebView2.</summary>
    [Guid("c7be599c-9f2f-417f-ace6-9ed7e0d7ee9b")]
    public sealed class CoworkeeToolWindow : ToolWindowPane
    {
        public CoworkeeToolWindow()
            : base(null)
        {
            Caption = "Coworkee";
            BitmapImageMoniker = CoworkeeImages.Icon;
            Content = new CoworkeeToolWindowControl();
        }
    }
}
