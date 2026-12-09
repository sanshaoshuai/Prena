using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Prena.Addin
{
    internal sealed class InsertDialogResultData
    {
        public string Title;
        public string Html;
        public string CoverImagePath;
        public bool DeleteTempImage;
        public bool StoreInAltText;
    }

    /// <summary>
    /// Modern frameless WebView2 Studio dialog with custom integrated title bar,
    /// native drag-to-move, Windows 11 rounded corners, and pixel-exact cropped cover capture.
    /// </summary>
    internal sealed class InsertDialogForm : Form
    {
        private readonly LocalServer _server;
        private readonly WebView2 _webView;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };

        public InsertDialogResultData ResultData { get; private set; }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= Win32Native.CS_DROPSHADOW;
                return cp;
            }
        }

        public InsertDialogForm(LocalServer server)
        {
            _server = server;

            Text = "轻呈PPT插件 · Studio";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(1080, 700);
            MinimumSize = new Size(880, 560);
            BackColor = Color.FromArgb(11, 17, 32);

            _webView = new WebView2
            {
                Dock = DockStyle.Fill,
                DefaultBackgroundColor = Color.FromArgb(11, 17, 32)
            };
            Controls.Add(_webView);

            Load += OnDialogLoad;
        }

        private async void OnDialogLoad(object sender, EventArgs e)
        {
            Win32Native.TryEnableRoundedCorners(Handle);
            try
            {
                CoreWebView2Environment env = await WebView2Bootstrap.GetEnvironmentAsync();
                if (IsDisposed) return;
                await _webView.EnsureCoreWebView2Async(env);
                if (IsDisposed) return;

                _webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                _webView.CoreWebView2.Settings.AreDevToolsEnabled = false;
                _webView.CoreWebView2.Settings.IsStatusBarEnabled = false;
                _webView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;
                _webView.CoreWebView2.Navigate(_server.GetStudioUrl());
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "界面引擎初始化失败：" + ex.Message, "轻呈PPT插件", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
            }
        }

        private async void OnWebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                string raw = e.TryGetWebMessageAsString();
                if (string.IsNullOrEmpty(raw)) return;

                System.Collections.Generic.Dictionary<string, object> msg =
                    _json.Deserialize<System.Collections.Generic.Dictionary<string, object>>(raw);
                if (msg == null || !msg.ContainsKey("type")) return;

                string type = Convert.ToString(msg["type"]);
                if (type == "drag")
                {
                    if (WindowState == FormWindowState.Maximized)
                    {
                        WindowState = FormWindowState.Normal;
                    }
                    Win32Native.BeginWindowDrag(Handle);
                    return;
                }

                if (type == "toggle-max")
                {
                    WindowState = WindowState == FormWindowState.Maximized
                        ? FormWindowState.Normal
                        : FormWindowState.Maximized;
                    return;
                }

                if (type == "close")
                {
                    DialogResult = DialogResult.Cancel;
                    Close();
                    return;
                }

                if (type == "import-html")
                {
                    using (OpenFileDialog ofd = new OpenFileDialog())
                    {
                        ofd.Filter = "HTML 文件 (*.html;*.htm)|*.html;*.htm|所有文件 (*.*)|*.*";
                        ofd.Title = "导入本地 HTML 课件";
                        if (ofd.ShowDialog(this) == DialogResult.OK)
                        {
                            string html = File.ReadAllText(ofd.FileName, Encoding.UTF8);
                            string title = Path.GetFileNameWithoutExtension(ofd.FileName);
                            string js = string.Format(
                                "window.__onImportedHtml({0}, {1});",
                                _json.Serialize(title),
                                _json.Serialize(html));
                            await _webView.CoreWebView2.ExecuteScriptAsync(js);
                        }
                    }
                    return;
                }

                if (type == "capture-and-insert")
                {
                    string title = msg.ContainsKey("title") ? Convert.ToString(msg["title"]) : "互动课件";
                    string html = msg.ContainsKey("html") ? Convert.ToString(msg["html"]) : "";
                    string pngPath = Path.Combine(Path.GetTempPath(), "prena_cover_" + Guid.NewGuid().ToString("N") + ".png");

                    using (MemoryStream ms = new MemoryStream())
                    {
                        await _webView.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, ms);
                        ms.Position = 0;

                        using (Bitmap fullBmp = new Bitmap(ms))
                        {
                            Rectangle crop = ComputeCropRect(fullBmp.Width, fullBmp.Height, msg);
                            using (Bitmap cropped = fullBmp.Clone(crop, fullBmp.PixelFormat))
                            {
                                cropped.Save(pngPath, ImageFormat.Png);
                            }
                        }
                    }

                    ResultData = new InsertDialogResultData
                    {
                        Title = title,
                        Html = html,
                        CoverImagePath = pngPath,
                        DeleteTempImage = true,
                        StoreInAltText = true
                    };
                    DialogResult = DialogResult.OK;
                    Close();
                    return;
                }

                if (type == "insert-custom-image")
                {
                    string title = msg.ContainsKey("title") ? Convert.ToString(msg["title"]) : "互动课件";
                    string html = msg.ContainsKey("html") ? Convert.ToString(msg["html"]) : "";
                    using (OpenFileDialog ofd = new OpenFileDialog())
                    {
                        ofd.Filter = "图片文件 (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp";
                        ofd.Title = "选择作为幻灯片封面的图片";
                        if (ofd.ShowDialog(this) == DialogResult.OK)
                        {
                            ResultData = new InsertDialogResultData
                            {
                                Title = title,
                                Html = html,
                                CoverImagePath = ofd.FileName,
                                DeleteTempImage = false,
                                StoreInAltText = true
                            };
                            DialogResult = DialogResult.OK;
                            Close();
                        }
                    }
                    return;
                }

                if (type == "insert-plain-rect")
                {
                    string title = msg.ContainsKey("title") ? Convert.ToString(msg["title"]) : "互动课件";
                    string html = msg.ContainsKey("html") ? Convert.ToString(msg["html"]) : "";
                    ResultData = new InsertDialogResultData
                    {
                        Title = title,
                        Html = html,
                        CoverImagePath = null,
                        DeleteTempImage = false,
                        StoreInAltText = true
                    };
                    DialogResult = DialogResult.OK;
                    Close();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "操作异常：" + ex.Message, "轻呈PPT插件", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static Rectangle ComputeCropRect(int bmpW, int bmpH, System.Collections.Generic.Dictionary<string, object> msg)
        {
            if (msg.ContainsKey("rect"))
            {
                System.Collections.Generic.Dictionary<string, object> r =
                    msg["rect"] as System.Collections.Generic.Dictionary<string, object>;
                if (r != null)
                {
                    double dpr = r.ContainsKey("dpr") ? Convert.ToDouble(r["dpr"]) : 1.0;
                    int x = (int)Math.Round(Convert.ToDouble(r["x"]) * dpr);
                    int y = (int)Math.Round(Convert.ToDouble(r["y"]) * dpr);
                    int w = (int)Math.Round(Convert.ToDouble(r["width"]) * dpr);
                    int h = (int)Math.Round(Convert.ToDouble(r["height"]) * dpr);

                    x = Math.Max(0, Math.Min(x, bmpW - 10));
                    y = Math.Max(0, Math.Min(y, bmpH - 10));
                    w = Math.Max(10, Math.Min(w, bmpW - x));
                    h = Math.Max(10, Math.Min(h, bmpH - y));
                    return new Rectangle(x, y, w, h);
                }
            }
            return new Rectangle(0, 0, bmpW, bmpH);
        }
    }
}
