using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Coworkee.VisualStudio.Core;
using Coworkee.VisualStudio.Host;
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

        public CoworkeeToolWindowControl()
        {
            InitializeComponent();
            Loaded += (_, __) =>
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                Attach();
            };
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
            Refresh();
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
            if (_host == null)
            {
                ShowPanel("Open a Coworkee solution to use this window.", null, actions: false);
                return;
            }

            _host.Message += OnMessage;
            _host.Exited += OnExited;
            if (_host.Url is string url)
            {
                OnUiThread(() => ShowAsync(url));
            }
            else if (_host.IsRunning)
            {
                ShowPanel("Starting Coworkee…", null, actions: false);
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
                    ShowPanel("Coworkee stopped. Restart it, or look at its last messages below.", string.Join(Environment.NewLine, host.Errors), actions: true);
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

                Browser.Source = new Uri(url);
                Browser.Visibility = Visibility.Visible;
                Panel.Visibility = Visibility.Collapsed;
            }
            catch (Exception exception) when (exception is WebView2RuntimeNotFoundException || exception is InvalidOperationException || exception is System.Runtime.InteropServices.COMException || exception is IOException)
            {
                _shown = null;
                ShowPanel("The WebView2 runtime is missing or failed to start. Open Coworkee in the browser instead, or install the runtime from https://go.microsoft.com/fwlink/p/?LinkId=2124703.", exception.Message, actions: true);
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

            // links away from the host (docs, marketplace) open in the browser, never inside the tool window
            Browser.CoreWebView2.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                OpenExternal(e.Uri);
            };
            Browser.CoreWebView2.NavigationStarting += (_, e) =>
            {
                if (_shown != null && !e.Uri.StartsWith(new Uri(_shown).GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase))
                {
                    e.Cancel = true;
                    OpenExternal(e.Uri);
                }
            };
            _webViewReady = true;
        }

        private void ShowPanel(string status, string? details, bool actions)
        {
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
            ShowPanel("Starting Coworkee…", null, actions: false);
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
