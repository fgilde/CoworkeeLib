namespace Coworkee.VisualStudio.Core
{
    /// <summary>Which keys the web view keeps (typing, editing in a field) and which go to VS (F5, Ctrl+Shift+B, ...).</summary>
    public static class KeyRouting
    {
        private const int Backspace = 0x08, Tab = 0x09, Enter = 0x0D, Escape = 0x1B, Space = 0x20, PageUp = 0x21, Down = 0x28, Insert = 0x2D, Delete = 0x2E;
        private const int F1 = 0x70, F24 = 0x87;

        /// <param name="virtualKey">The Windows virtual key code.</param>
        public static bool StaysInWebView(int virtualKey, bool ctrl, bool shift, bool alt)
        {
            if (virtualKey >= F1 && virtualKey <= F24)
            {
                return false;
            }

            // navigation and deletion, also selecting with Shift and jumping words with Ctrl
            if (virtualKey == Backspace || virtualKey == Delete || (virtualKey >= PageUp && virtualKey <= Down))
            {
                return !alt;
            }

            if (alt)
            {
                return false;
            }

            if (ctrl)
            {
                // Ctrl+A/C/V/X/Z/Y without Shift: select all, clipboard, undo, redo
                return !shift && (virtualKey == 'A' || virtualKey == 'C' || virtualKey == 'V' || virtualKey == 'X' || virtualKey == 'Z' || virtualKey == 'Y');
            }

            return virtualKey == Enter || virtualKey == Escape || virtualKey == Tab || virtualKey == Insert || IsPrintable(virtualKey);
        }

        // space, digits, letters, numpad and the OEM keys (punctuation)
        private static bool IsPrintable(int key) => key == Space || (key >= 0x30 && key <= 0x5A) || (key >= 0x60 && key <= 0x6F) || (key >= 0xBA && key <= 0xE2);
    }
}
