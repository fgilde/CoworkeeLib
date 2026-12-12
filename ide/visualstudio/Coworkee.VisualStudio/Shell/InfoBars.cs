using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.Imaging.Interop;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace Coworkee.VisualStudio.Shell
{
    /// <summary>Info bars at the top of the VS main window, one per id (showing an id again replaces its bar); UI thread only.</summary>
    internal sealed class InfoBars : IVsInfoBarUIEvents
    {
        private readonly IServiceProvider _services;
        private readonly Dictionary<string, (IVsInfoBarUIElement Element, uint Cookie)> _shown = new Dictionary<string, (IVsInfoBarUIElement, uint)>();

        public InfoBars(IServiceProvider services) => _services = services;

        public void Warning(string id, string text, params (string Text, Action Run)[] actions)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            Show(id, text, KnownMonikers.StatusWarning, actions);
        }

        public void Error(string id, string text, params (string Text, Action Run)[] actions)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            Show(id, text, KnownMonikers.StatusError, actions);
        }

        public void Info(string id, string text, params (string Text, Action Run)[] actions)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            Show(id, text, KnownMonikers.StatusInformation, actions);
        }

        public void Close(string id)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (_shown.TryGetValue(id, out var shown))
            {
                shown.Element.Close();
            }
        }

        public void CloseAll()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            foreach (var id in _shown.Keys.ToList())
            {
                Close(id);
            }
        }

        public void OnClosed(IVsInfoBarUIElement infoBarUIElement)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            foreach (var pair in _shown.Where(p => p.Value.Element == infoBarUIElement).ToList())
            {
                pair.Value.Element.Unadvise(pair.Value.Cookie);
                _shown.Remove(pair.Key);
            }
        }

        public void OnActionItemClicked(IVsInfoBarUIElement infoBarUIElement, IVsInfoBarActionItem actionItem)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            infoBarUIElement.Close();
            (actionItem.ActionContext as Action)?.Invoke();
        }

        private void Show(string id, string text, ImageMoniker icon, (string Text, Action Run)[] actions)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            Close(id);
            if (!(_services.GetService(typeof(SVsInfoBarUIFactory)) is IVsInfoBarUIFactory factory)
                || !(_services.GetService(typeof(SVsShell)) is IVsShell shell)
                || shell.GetProperty((int)__VSSPROPID7.VSSPROPID_MainWindowInfoBarHost, out var value) != 0
                || !(value is IVsInfoBarHost host))
            {
                return;
            }

            // InfoBarButton is a plain model object; the analyzer takes every interop type for a COM object
#pragma warning disable VSTHRD010
            var model = new InfoBarModel(new[] { new InfoBarTextSpan(text) }, actions.Select(a => (IVsInfoBarActionItem)new InfoBarButton(a.Text, a.Run)), icon, isCloseButtonVisible: true);
#pragma warning restore VSTHRD010
            var element = factory.CreateInfoBar(model);
            element.Advise(this, out var cookie);
            _shown[id] = (element, cookie);
            host.AddInfoBar(element);
        }
    }
}
