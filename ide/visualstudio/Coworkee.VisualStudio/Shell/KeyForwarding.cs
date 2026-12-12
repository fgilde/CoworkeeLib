using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Coworkee.VisualStudio.Core;
using Microsoft.VisualStudio;
using MSG = Microsoft.VisualStudio.OLE.Interop.MSG;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace Coworkee.VisualStudio.Shell
{
    /// <summary>
    /// WebView2 has its own window: VS never sees its keys. Keys that do not edit text (F5, Ctrl+Shift+B, ...) go to VS's key bindings;
    /// typing, clipboard and navigation keys stay in the page.
    /// </summary>
    internal static class KeyForwarding
    {
        private const uint KeyDown = 0x0100, SystemKeyDown = 0x0104;

        /// <summary>For the WebView2 control's PreviewKeyDown (it raises the accelerator keys of the page as WPF key events).</summary>
        public static void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftShift || key == Key.RightShift || key == Key.LeftAlt || key == Key.RightAlt)
            {
                return;
            }

            var modifiers = Keyboard.Modifiers;
            var alt = (modifiers & ModifierKeys.Alt) != 0;
            var virtualKey = KeyInterop.VirtualKeyFromKey(key);
            if (KeyRouting.StaysInWebView(virtualKey, (modifiers & ModifierKeys.Control) != 0, (modifiers & ModifierKeys.Shift) != 0, alt))
            {
                return;
            }

            if (!(Package.GetGlobalService(typeof(SVsFilterKeys)) is IVsFilterKeys2 keys) || Application.Current?.MainWindow is null)
            {
                return;
            }

            var message = new MSG
            {
                hwnd = new WindowInteropHelper(Application.Current.MainWindow).Handle,
                message = alt ? SystemKeyDown : KeyDown,
                wParam = (IntPtr)virtualKey,
                lParam = (IntPtr)1,
            };
            var result = keys.TranslateAcceleratorEx(new[] { message }, (uint)__VSTRANSACCELEXFLAGS.VSTAEXF_Default, 0, new Guid[0], out _, out _, out var translated, out var chord);
            e.Handled = result == VSConstants.S_OK && (translated != 0 || chord != 0);
        }
    }
}
