namespace Coworkee.VisualStudio.Core.Tests;

public sealed class KeyRoutingTests
{
    [Theory]
    [InlineData(0x41, false, false, false, true)] // a
    [InlineData(0x41, false, true, false, true)] // A
    [InlineData(0x43, true, false, false, true)] // Ctrl+C
    [InlineData(0x56, true, false, false, true)] // Ctrl+V
    [InlineData(0x5A, true, false, false, true)] // Ctrl+Z
    [InlineData(0x74, false, false, false, false)] // F5
    [InlineData(0x74, true, false, false, false)] // Ctrl+F5
    [InlineData(0x42, true, true, false, false)] // Ctrl+Shift+B
    [InlineData(0x53, true, false, false, false)] // Ctrl+S
    [InlineData(0x43, true, true, false, false)] // Ctrl+Shift+C
    [InlineData(0x25, true, true, false, true)] // Ctrl+Shift+Left: select a word
    [InlineData(0x24, false, true, false, true)] // Shift+Home
    [InlineData(0x08, true, false, false, true)] // Ctrl+Backspace
    [InlineData(0x2E, true, false, false, true)] // Ctrl+Delete
    [InlineData(0x0D, false, false, false, true)] // Enter
    [InlineData(0x1B, false, false, false, true)] // Escape
    [InlineData(0x09, false, true, false, true)] // Shift+Tab
    [InlineData(0xBE, false, false, false, true)] // .
    [InlineData(0x20, false, false, false, true)] // space
    [InlineData(0x46, false, false, true, false)] // Alt+F: VS's File menu
    [InlineData(0x25, false, false, true, false)] // Alt+Left
    public void Text_editing_keys_stay_in_the_web_view(int key, bool ctrl, bool shift, bool alt, bool stays) =>
        KeyRouting.StaysInWebView(key, ctrl, shift, alt).ShouldBe(stays);
}
