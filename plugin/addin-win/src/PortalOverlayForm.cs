using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Prena.Addin
{
    internal static class WebView2Bootstrap
    {
        private static bool _loaderInitialized;
        private static readonly object _sync = new object();
        private static CoreWebView2Environment _sharedEnv;

        public static void EnsureNativeLoader()
        {
            lock (_sync)
            {
                if (_loaderInitialized) return;
                string asmDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".";
                string archSub = Environment.Is64BitProcess ? "x64" : "x86";
                string loaderDir = Path.Combine(asmDir, archSub);
                string loaderPath = Path.Combine(loaderDir, "WebView2Loader.dll");

                try
                {
                    if (Directory.Exists(loaderDir))
                    {
                        CoreWebView2Environment.SetLoaderDllFolderPath(loaderDir);
                    }
                }
                catch
                {
                    // Fallback: pre-load native DLL directly
                    if (File.Exists(loaderPath))
                    {
                        Win32Native.LoadLibraryW(loaderPath);
                    }
                }
                _loaderInitialized = true;
            }
        }

        public static async Task<CoreWebView2Environment> GetEnvironmentAsync()
        {
            EnsureNativeLoader();
            if (_sharedEnv != null) return _sharedEnv;

            string userData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Prena",
                "WebView2AddinData");
            Directory.CreateDirectory(userData);
            _sharedEnv = await CoreWebView2Environment.CreateAsync(null, userData);
            return _sharedEnv;
        }
    }

    internal sealed class PortalOverlayForm : Form
    {
        private readonly WebView2 _webView;
        private bool _initialized;
        private string _pendingUrl;

        public string WidgetId { get; private set; }
        public string WidgetTitle { get; set; }
        public int ContentHash { get; set; }
        public Rectangle NormalRect { get; set; }
        public Rectangle StageRect { get; set; }
        public bool IsFullscreen { get; set; }
        public long LastUsedTick { get; set; }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= Win32Native.WS_EX_TOOLWINDOW | Win32Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        public PortalOverlayForm(string widgetId, string title)
        {
            WidgetId = widgetId;
            WidgetTitle = title;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Color.FromArgb(15, 23, 42);

            _webView = new WebView2();
            _webView.Dock = DockStyle.Fill;
            _webView.DefaultBackgroundColor = Color.FromArgb(15, 23, 42);
            Controls.Add(_webView);
        }

        public async void NavigateTo(string url)
        {
            _pendingUrl = url;
            try
            {
                if (!_initialized)
                {
                    CoreWebView2Environment env = await WebView2Bootstrap.GetEnvironmentAsync();
                    if (IsDisposed) return;
                    await _webView.EnsureCoreWebView2Async(env);
                    if (IsDisposed) return;
                    _webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                    _webView.CoreWebView2.Settings.AreDevToolsEnabled = false;
                    _webView.CoreWebView2.Settings.IsStatusBarEnabled = false;
                    _initialized = true;
                }
                if (!IsDisposed && _webView.CoreWebView2 != null && !string.IsNullOrEmpty(_pendingUrl))
                {
                    _webView.CoreWebView2.Navigate(_pendingUrl);
                }
            }
            catch
            {
                // Keep slideshow stable even if WebView2 fails transiently
            }
        }

        public void ApplyPhysicalBounds(Rectangle rect, bool show)
        {
            if (IsDisposed) return;
            if (!IsHandleCreated) CreateHandle();

            uint flags = Win32Native.SWP_NOACTIVATE;
            if (show) flags |= Win32Native.SWP_SHOWWINDOW;

            Win32Native.SetWindowPos(
                Handle,
                Win32Native.HWND_TOPMOST,
                rect.X,
                rect.Y,
                Math.Max(60, rect.Width),
                Math.Max(60, rect.Height),
                flags);

            if (show && !Visible)
            {
                Visible = true;
            }
        }
    }
}
