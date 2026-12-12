using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Coworkee.VisualStudio.Core;
using Coworkee.VisualStudio.Host;
using Coworkee.VisualStudio.Shell;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;
using Microsoft.Web.WebView2.Core;

namespace Coworkee.VisualStudio.ToolWindow
{
    /// <summary>Shows the host's page in WebView2, or a panel that says why not (starting, host ended, WebView2 missing).</summary>
    public partial class CoworkeeToolWindowControl : UserControl
    {
        private HostProcess? _host;
        private string? _shown;
        private bool _webViewReady;
        private bool _pageShown;
        private string? _pending;

        public CoworkeeToolWindowControl()
        {
            InitializeComponent();
            Loaded += (_, __) =>
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                Attach();
            };
            Browser.PreviewKeyDown += KeyForwarding.OnPreviewKeyDown;

            // the page recolours through the host's theme message; the web view's own background (before and between pages) here
            VSColorTheme.ThemeChanged += _ =>
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                Browser.DefaultBackgroundColor = ToDrawing(VsTheme.Background());
            };
        }

        /// <summary>Shows an app page: through the host when the page is up, else the first load opens it.</summary>
        internal void Open(string path)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (_pageShown && _host != null)
            {
                _host.Send(Protocol.Navigate(path));
            }
            else
            {
                _pending = path;
            }
        }

        private CoworkeePackage? Package => CoworkeePackage.Instance;

        private void Attach()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (Package == null)
            {
                return;
            }

            Package.HostChanged -= Refresh;
            Package.HostChanged += Refresh;

            // Loaded comes again on every tab switch: the page stays as it is
            if (_host == null || _host != Package.Host)
            {
                Refresh();
            }
        }

        private void Refresh()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (_host != null)
            {
                _host.Message -= OnMessage;
                _host.Exited -= OnExited;
            }

            _host = Package?.Host;
            _shown = null;
            _pageShown = false;
            if (_host == null)
            {
                ShowPanel(Text("NoSolution"), null, actions: false);
                return;
            }

            _host.Message += OnMessage;
            _host.Exited += OnExited;
            if (_host.Url is string url)
            {
                OnUiThread(() => ShowAsync(url));
            }
            else if (!_host.Ended)
            {
                ShowPanel(Text("Starting"), null, actions: false);
            }
            else
            {
                OnExited();
            }
        }

        private void OnMessage(HostMessage message)
        {
            if (message is UrlMessage url)
            {
                OnUiThread(() => ShowAsync(url.Url));
            }
        }

        private void OnExited()
        {
            var host = _host;
            if (host == null)
            {
                return;
            }

            OnUiThread(() =>
            {
                if (host == _host)
                {
                    _shown = null;
                    _pageShown = false;
                    ShowPanel(Text("HostStopped"), string.Join(Environment.NewLine, host.Errors), actions: true);
                }

                return System.Threading.Tasks.Task.CompletedTask;
            });
        }

        private async System.Threading.Tasks.Task ShowAsync(string url)
        {
            if (_shown == url)
            {
                return;
            }

            _shown = url;
            try
            {
                if (!_webViewReady)
                {
                    await InitializeWebViewAsync();
                }

                Browser.Source = new Uri(_pending == null ? url : Protocol.PageUrl(url, _pending));
                _pending = null;
                _pageShown = true;
                Browser.Visibility = Visibility.Visible;
                Panel.Visibility = Visibility.Collapsed;
            }
            catch (Exception exception) when (exception is WebView2RuntimeNotFoundException || exception is InvalidOperationException || exception is System.Runtime.InteropServices.COMException || exception is IOException)
            {
                _shown = null;
                ShowPanel(Text("WebViewMissing"), exception.Message, actions: true);
            }
        }

        /// <summary>Host events come on background threads.</summary>
        private void OnUiThread(Func<System.Threading.Tasks.Task> action) => Package?.JoinableTaskFactory.RunAsync(async () =>
        {
            await Package.JoinableTaskFactory.SwitchToMainThreadAsync();
            await action();
        }).FileAndForget("coworkee/toolwindow");

        private async System.Threading.Tasks.Task InitializeWebViewAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            try
            {
                // our loader, unless VS loaded one already (then that one serves)
                CoreWebView2Environment.SetLoaderDllFolderPath(Path.Combine(Path.GetDirectoryName(typeof(CoworkeeToolWindowControl).Assembly.Location)!, "runtimes", "win-x64", "native"));
            }
            catch (InvalidOperationException)
            {
            }

            var profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Coworkee", "VisualStudio", "WebView2",
                SolutionHash.Of(_host?.SolutionDirectory ?? "none"));
            var environment = await CoreWebView2Environment.CreateAsync(null, profile);
            Browser.DefaultBackgroundColor = ToDrawing(VsTheme.Background());
            await Browser.EnsureCoreWebView2Async(environment);
            Browser.CoreWebView2.Settings.IsStatusBarEnabled = false;

            // F5 and Ctrl+R would reload the page, Ctrl+P print it: those keys belong to VS (KeyForwarding)
            Browser.CoreWebView2.Settings.AreBrowserAcceleratorKeysEnabled = false;

            // links away from the host (docs, marketplace) open in the browser, never inside the tool window
            Browser.CoreWebView2.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                OpenExternal(e.Uri);
            };
            Browser.CoreWebView2.NavigationStarting += (_, e) =>
            {
                // the page's "Restart" when the host is gone (its reconnect dialog)
                if (e.Uri.StartsWith("coworkee-ide://restart", StringComparison.OrdinalIgnoreCase))
                {
                    e.Cancel = true;
                    OnRestart(this, new RoutedEventArgs());
                    return;
                }

                // nothing loads here while no host page is shown (a stopped host's page reloading itself)
                if (!Protocol.SameOrigin(e.Uri, _shown))
                {
                    e.Cancel = true;
                    if (_shown != null)
                    {
                        OpenExternal(e.Uri);
                    }
                }
            };
            _webViewReady = true;
        }

        private static string Text(string key) => ShellTexts.Get(VsTheme.Language, key);

        private void ShowPanel(string status, string? details, bool actions)
        {
            Restart.Content = Text("Restart");
            OpenInBrowser.Content = Text("OpenInBrowser");
            Status.Text = status;
            Details.Text = details ?? string.Empty;
            Details.Visibility = string.IsNullOrWhiteSpace(details) ? Visibility.Collapsed : Visibility.Visible;
            Actions.Visibility = actions ? Visibility.Visible : Visibility.Collapsed;
            OpenInBrowser.Visibility = _host?.Url != null ? Visibility.Visible : Visibility.Collapsed;
            Browser.Visibility = Visibility.Collapsed;
            Panel.Visibility = Visibility.Visible;
        }

        private void OnRestart(object sender, RoutedEventArgs e)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            ShowPanel(Text("Starting"), null, actions: false);
            Package?.RestartHost();
        }

        private void OnOpenInBrowser(object sender, RoutedEventArgs e)
        {
            if (_host?.Url is string url)
            {
                OpenExternal(url);
            }
        }

        private static void OpenExternal(string url)
        {
            if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
        }

        private static System.Drawing.Color ToDrawing(System.Windows.Media.Color color) => System.Drawing.Color.FromArgb(255, color.R, color.G, color.B);
    }
}
