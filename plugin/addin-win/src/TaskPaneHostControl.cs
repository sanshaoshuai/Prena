using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Prena.Addin
{
    [ComVisible(true)]
    [Guid("E91B4C62-7A3D-4E58-91F2-6C08A43D5187")]
    [ProgId("Prena.TaskPaneHost")]
    [ClassInterface(ClassInterfaceType.AutoDual)]
    public class TaskPaneHostControl : UserControl
    {
        private readonly WebView2 _webView;
        private bool _initialized;
        private string _url;

        public TaskPaneHostControl()
        {
            BackColor = Color.FromArgb(15, 23, 42);
            Dock = DockStyle.Fill;
            _webView = new WebView2();
            _webView.Dock = DockStyle.Fill;
            _webView.DefaultBackgroundColor = Color.FromArgb(15, 23, 42);
            Controls.Add(_webView);
        }

        public async void LoadUrl(string url)
        {
            _url = url;
            try
            {
                if (!_initialized)
                {
                    CoreWebView2Environment env = await WebView2Bootstrap.GetEnvironmentAsync();
                    if (IsDisposed) return;
                    await _webView.EnsureCoreWebView2Async(env);
                    if (IsDisposed) return;
                    _webView.CoreWebView2.Settings.IsStatusBarEnabled = false;
                    _initialized = true;
                }
                if (!IsDisposed && _webView.CoreWebView2 != null && !string.IsNullOrEmpty(_url))
                {
                    _webView.CoreWebView2.Navigate(_url);
                }
            }
            catch { }
        }
    }

    internal sealed class DockedDrawerForm : Form
    {
        private readonly TaskPaneHostControl _host;
        private readonly Timer _followTimer;
        private IntPtr _targetHwnd;

        public DockedDrawerForm(IntPtr hostHwnd, string url)
        {
            _targetHwnd = hostHwnd;
            Text = "轻呈 · 侧边抽屉";
            FormBorderStyle = FormBorderStyle.SizableToolWindow;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(15, 23, 42);
            Width = 360;
            Height = 620;

            _host = new TaskPaneHostControl();
            Controls.Add(_host);
            _host.LoadUrl(url);

            SnapToHostRight();

            _followTimer = new Timer();
            _followTimer.Interval = 300;
            _followTimer.Tick += delegate { SnapToHostRight(); };
            _followTimer.Start();

            FormClosing += delegate
            {
                _followTimer.Stop();
                _followTimer.Dispose();
            };
        }

        public void SnapToHostRight()
        {
            if (IsDisposed) return;
            IntPtr h = _targetHwnd != IntPtr.Zero ? _targetHwnd : Win32Native.FindVisibleWindowByClass("PPTFrameClass");
            if (h == IntPtr.Zero) return;

            Win32Native.RECT r;
            if (!Win32Native.GetWindowRect(h, out r)) return;
            int hostH = r.Bottom - r.Top;
            if (hostH < 200) return;

            int topMargin = 140;
            int bottomMargin = 32;
            int targetX = r.Right - Width - 8;
            int targetY = r.Top + topMargin;
            int targetH = Math.Max(300, hostH - topMargin - bottomMargin);

            if (Left != targetX || Top != targetY || Height != targetH)
            {
                SetBounds(targetX, targetY, Width, targetH);
            }
        }
    }
}
