using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace Prena.Addin
{
    internal sealed class SlideWidgetInfo
    {
        public string Id;
        public string Title;
        public int SlideIndex;
        public string Html;
        public int ContentHash;
        public Rectangle Rect;
        public Rectangle StageRect;
    }

    internal sealed class SelectedWidgetInfo
    {
        public string ShapeId;
        public string ShapeName;
        public int SlideIndex;
        public string Title;
        public string Html;
    }

    internal sealed class SlideController : IDisposable
    {
        private readonly dynamic _app;
        private readonly LocalServer _server;
        private readonly Timer _pollTimer;
        private readonly Dictionary<string, PortalOverlayForm> _overlays = new Dictionary<string, PortalOverlayForm>();
        private readonly Control _uiInvoker;
        private long _tick;
        private string _lastSyncedPresKey;

        public bool Enabled { get; set; }
        public bool KeepState { get; set; }
        public bool ForwardKeys { get; set; }
        public bool OfflineThreeJs { get; set; }

        private readonly Action<string> _onDrawerAction;

        public SlideController(dynamic app, Action<string> onDrawerAction)
        {
            _app = app;
            _onDrawerAction = onDrawerAction;
            Enabled = true;
            KeepState = true;
            ForwardKeys = true;
            OfflineThreeJs = true;

            // Hidden WinForms control created on the host UI thread for marshaling HTTP callbacks safely
            _uiInvoker = new Control();
            IntPtr _ = _uiInvoker.Handle;

            _server = new LocalServer(OnServerNavigate, OnServerToggleFullscreen, OnServerDrawerAction);

            _pollTimer = new Timer();
            _pollTimer.Interval = 130;
            _pollTimer.Tick += OnPollTick;
            _pollTimer.Start();
        }

        public LocalServer Server { get { return _server; } }

        private void InvokeOnUi(Action action)
        {
            if (_uiInvoker.IsDisposed) return;
            try
            {
                if (_uiInvoker.InvokeRequired)
                {
                    _uiInvoker.BeginInvoke(action);
                }
                else
                {
                    action();
                }
            }
            catch { }
        }

        private void OnServerNavigate(string action)
        {
            InvokeOnUi(delegate
            {
                try
                {
                    dynamic sswColl = _app.SlideShowWindows;
                    if ((int)sswColl.Count <= 0) return;
                    dynamic view = sswColl.Item(1).View;
                    if (action == "next") view.Next();
                    else if (action == "prev") view.Previous();
                    else if (action == "exit") view.Exit();
                }
                catch { }
            });
        }

        private void OnServerDrawerAction(string action)
        {
            InvokeOnUi(delegate
            {
                if (_onDrawerAction != null) _onDrawerAction(action);
            });
        }

        private void OnServerToggleFullscreen(string widgetId)
        {
            InvokeOnUi(delegate
            {
                PortalOverlayForm form;
                if (_overlays.TryGetValue(widgetId, out form) && !form.IsDisposed)
                {
                    form.IsFullscreen = !form.IsFullscreen;
                    Rectangle target = form.IsFullscreen ? form.StageRect : form.NormalRect;
                    form.ApplyPhysicalBounds(target, true);
                }
            });
        }

        private void OnPollTick(object sender, EventArgs e)
        {
            if (!Enabled)
            {
                CloseAllOverlays();
                return;
            }

            try
            {
                dynamic sswColl = _app.SlideShowWindows;
                int count = (int)sswColl.Count;
                if (count <= 0)
                {
                    CloseAllOverlays();
                    return;
                }

                dynamic ssw = sswColl.Item(1);
                Rectangle stageRect = ResolveStageRect(ssw);
                if (stageRect.IsEmpty)
                {
                    return;
                }

                dynamic view = ssw.View;
                dynamic slide = view.Slide;
                int slideIndex = (int)slide.SlideIndex;

                double slideW = 960.0;
                double slideH = 540.0;
                string presDir = null;
                try
                {
                    dynamic pres = ssw.Presentation;
                    slideW = Convert.ToDouble(pres.PageSetup.SlideWidth);
                    slideH = Convert.ToDouble(pres.PageSetup.SlideHeight);
                    string p = Convert.ToString(pres.Path);
                    if (!string.IsNullOrEmpty(p)) presDir = p;
                    _server.SetActivePresentationDir(presDir);
                    SyncEmbeddedModelsFromPresentation(pres);
                }
                catch { }

                double scale = Math.Min(stageRect.Width / slideW, stageRect.Height / slideH);
                double renderedW = slideW * scale;
                double renderedH = slideH * scale;
                double offsetX = stageRect.X + (stageRect.Width - renderedW) / 2.0;
                double offsetY = stageRect.Y + (stageRect.Height - renderedH) / 2.0;

                List<SlideWidgetInfo> currentWidgets = new List<SlideWidgetInfo>();
                dynamic shapes = slide.Shapes;
                int shapeCount = (int)shapes.Count;

                for (int i = 1; i <= shapeCount; i++)
                {
                    dynamic shape = shapes.Item(i);
                    string html = ReadShapeHtml(shape, presDir);
                    if (html == null) continue;

                    double left = Convert.ToDouble(shape.Left);
                    double top = Convert.ToDouble(shape.Top);
                    double width = Convert.ToDouble(shape.Width);
                    double height = Convert.ToDouble(shape.Height);
                    if (width < 10.0 || height < 10.0) continue;

                    string shapeName = "Shape" + i;
                    try { shapeName = Convert.ToString(shape.Name); } catch { }

                    Rectangle rect = new Rectangle(
                        (int)Math.Round(offsetX + left * scale),
                        (int)Math.Round(offsetY + top * scale),
                        Math.Max(60, (int)Math.Round(width * scale)),
                        Math.Max(60, (int)Math.Round(height * scale)));

                    currentWidgets.Add(new SlideWidgetInfo
                    {
                        Id = string.Format("s{0}_{1}", slideIndex, i),
                        Title = ExtractTitle(html, shapeName),
                        SlideIndex = slideIndex,
                        Html = html,
                        ContentHash = html.GetHashCode(),
                        Rect = rect,
                        StageRect = stageRect
                    });
                }

                SyncOverlays(currentWidgets);
            }
            catch
            {
                // Transient COM error during slide transition; retry next tick
            }
        }

        private void SyncOverlays(List<SlideWidgetInfo> widgets)
        {
            _tick++;
            HashSet<string> activeIds = new HashSet<string>();
            for (int i = 0; i < widgets.Count; i++) activeIds.Add(widgets[i].Id);

            // 1. Hide or close overlays from other slides
            List<string> stale = new List<string>();
            foreach (string key in _overlays.Keys)
            {
                if (!activeIds.Contains(key)) stale.Add(key);
            }

            foreach (string id in stale)
            {
                PortalOverlayForm form = _overlays[id];
                if (KeepState)
                {
                    form.IsFullscreen = false;
                    if (form.Visible) form.Hide();
                }
                else
                {
                    _overlays.Remove(id);
                    try { form.Close(); form.Dispose(); } catch { }
                }
            }

            // 2. Show / create / update widgets on current slide
            foreach (SlideWidgetInfo w in widgets)
            {
                _server.SetEntry(w.Id, new PortalHtmlEntry
                {
                    Html = w.Html,
                    ForwardKeys = ForwardKeys,
                    OfflineThreeJs = OfflineThreeJs,
                    ShowToolbar = true
                });

                PortalOverlayForm form;
                if (_overlays.TryGetValue(w.Id, out form) && !form.IsDisposed)
                {
                    bool changed = form.ContentHash != w.ContentHash;
                    form.NormalRect = w.Rect;
                    form.StageRect = w.StageRect;
                    form.LastUsedTick = _tick;

                    Rectangle target = form.IsFullscreen ? w.StageRect : w.Rect;
                    form.ApplyPhysicalBounds(target, true);

                    if (changed)
                    {
                        form.ContentHash = w.ContentHash;
                        form.NavigateTo(_server.GetPortalUrl(w.Id, w.ContentHash));
                    }
                }
                else
                {
                    form = new PortalOverlayForm(w.Id, w.Title);
                    form.ContentHash = w.ContentHash;
                    form.NormalRect = w.Rect;
                    form.StageRect = w.StageRect;
                    form.LastUsedTick = _tick;
                    _overlays[w.Id] = form;

                    form.ApplyPhysicalBounds(w.Rect, true);
                    form.NavigateTo(_server.GetPortalUrl(w.Id, w.ContentHash));
                }
            }

            // 3. Cap cached hidden overlays at 6
            if (_overlays.Count > 6)
            {
                string oldestId = null;
                long oldestTick = long.MaxValue;
                foreach (KeyValuePair<string, PortalOverlayForm> kv in _overlays)
                {
                    if (!kv.Value.Visible && kv.Value.LastUsedTick < oldestTick)
                    {
                        oldestTick = kv.Value.LastUsedTick;
                        oldestId = kv.Key;
                    }
                }
                if (oldestId != null)
                {
                    PortalOverlayForm oldForm = _overlays[oldestId];
                    _overlays.Remove(oldestId);
                    try { oldForm.Close(); oldForm.Dispose(); } catch { }
                }
            }
        }

        public void CloseAllOverlays()
        {
            if (_overlays.Count == 0) return;
            foreach (PortalOverlayForm form in _overlays.Values)
            {
                try { form.Close(); form.Dispose(); } catch { }
            }
            _overlays.Clear();
        }

        private static Rectangle ResolveStageRect(dynamic ssw)
        {
            // 1. PowerPoint official slideshow class
            IntPtr hwnd = Win32Native.FindVisibleWindowByClass("screenClass");
            if (hwnd != IntPtr.Zero)
            {
                Rectangle r = Win32Native.GetClientScreenRect(hwnd);
                if (!r.IsEmpty) return r;
            }

            // 2. COM HWND property (if exposed by WPS)
            try
            {
                long rawHwnd = Convert.ToInt64(ssw.HWND);
                if (rawHwnd != 0)
                {
                    Rectangle r = Win32Native.GetClientScreenRect(new IntPtr(rawHwnd));
                    if (!r.IsEmpty) return r;
                }
            }
            catch { }

            // 3. Standard SlideShowWindow Left/Top/Width/Height in points -> physical pixels
            try
            {
                double leftPt = Convert.ToDouble(ssw.Left);
                double topPt = Convert.ToDouble(ssw.Top);
                double widthPt = Convert.ToDouble(ssw.Width);
                double heightPt = Convert.ToDouble(ssw.Height);
                if (widthPt > 50 && heightPt > 50)
                {
                    double ptToPx = Win32Native.GetSystemDpi() / 72.0;
                    return new Rectangle(
                        (int)Math.Round(leftPt * ptToPx),
                        (int)Math.Round(topPt * ptToPx),
                        (int)Math.Round(widthPt * ptToPx),
                        (int)Math.Round(heightPt * ptToPx));
                }
            }
            catch { }

            return Rectangle.Empty;
        }

        public static string ReadShapeHtml(dynamic shape, string baseDir)
        {
            try
            {
                string alt = Convert.ToString(shape.AlternativeText);
                string parsed = ParsePortalHtml(alt, baseDir);
                if (parsed != null) return parsed;
            }
            catch { }

            try
            {
                int hasTf = Convert.ToInt32(shape.HasTextFrame);
                if (hasTf != 0)
                {
                    int hasText = Convert.ToInt32(shape.TextFrame.HasText);
                    if (hasText != 0)
                    {
                        string txt = Convert.ToString(shape.TextFrame.TextRange.Text);
                        string parsed = ParsePortalHtml(txt, baseDir);
                        if (parsed != null) return parsed;
                    }
                }
            }
            catch { }

            return null;
        }

        private static string ParsePortalHtml(string raw, string baseDir)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            string text = raw.Replace("\x0b", "\n").Replace("\r\n", "\n").Replace("\r", "\n").Trim();
            if (text.Length == 0) return null;

            string lower = text.ToLowerInvariant();
            if (lower.StartsWith("<!doctype html")
                || lower.StartsWith("<html")
                || lower.StartsWith("<!--prena")
                || (lower.Contains("<html") && lower.Contains("</html>")))
            {
                return text;
            }

            string fileRef = null;
            if (lower.StartsWith("html:")) fileRef = text.Substring(5).Trim().Trim('"', '\'');
            else if (lower.StartsWith("file:")) fileRef = text.Substring(5).Trim().Trim('"', '\'');
            else if (lower.StartsWith("[html:") && text.EndsWith("]")) fileRef = text.Substring(6, text.Length - 7).Trim().Trim('"', '\'');

            if (!string.IsNullOrEmpty(fileRef))
            {
                string resolved = Path.IsPathRooted(fileRef)
                    ? fileRef
                    : (!string.IsNullOrEmpty(baseDir) ? Path.Combine(baseDir, fileRef) : fileRef);
                if (File.Exists(resolved))
                {
                    return File.ReadAllText(resolved, Encoding.UTF8);
                }
            }
            return null;
        }

        private static string ExtractTitle(string html, string fallback)
        {
            int pos = html.IndexOf("prena:title=", StringComparison.OrdinalIgnoreCase);
            if (pos >= 0)
            {
                int start = pos + "prena:title=".Length;
                int end = html.IndexOf("-->", start, StringComparison.Ordinal);
                if (end > start)
                {
                    string t = html.Substring(start, end - start).Trim();
                    if (t.Length > 0) return t;
                }
            }
            string lower = html.ToLowerInvariant();
            int tStart = lower.IndexOf("<title>", StringComparison.Ordinal);
            if (tStart >= 0)
            {
                int after = tStart + 7;
                int tEnd = lower.IndexOf("</title>", after, StringComparison.Ordinal);
                if (tEnd > after)
                {
                    string t = html.Substring(after, tEnd - after).Trim();
                    if (t.Length > 0) return t;
                }
            }
            return fallback;
        }

        private const long MaxEmbeddedGlbBytes = 2621440; // 2.5 MB single-PPTX embed threshold

        private void SyncEmbeddedModelsFromPresentation(dynamic pres)
        {
            if (pres == null) return;
            try
            {
                string key = "";
                try { key = Convert.ToString(pres.FullName); } catch { }
                if (!string.IsNullOrEmpty(key) && key == _lastSyncedPresKey) return;

                dynamic parts = pres.CustomXMLParts;
                int count = (int)parts.Count;
                for (int i = 1; i <= count; i++)
                {
                    try
                    {
                        dynamic part = parts.Item(i);
                        string xml = Convert.ToString(part.XML) ?? "";
                        if (!xml.Contains("PrenaModel")) continue;
                        string id = ExtractXmlAttr(xml, "id");
                        string b64 = ExtractXmlInnerText(xml, "PrenaModel");
                        if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(b64))
                        {
                            byte[] bytes = Convert.FromBase64String(b64.Trim());
                            _server.RegisterEmbeddedModel(id, bytes);
                        }
                    }
                    catch { }
                }
                if (!string.IsNullOrEmpty(key)) _lastSyncedPresKey = key;
            }
            catch { }
        }

        private static string ExtractXmlAttr(string xml, string attrName)
        {
            string token = attrName + "=\"";
            int s = xml.IndexOf(token, StringComparison.OrdinalIgnoreCase);
            if (s < 0) return null;
            s += token.Length;
            int e = xml.IndexOf('"', s);
            return e > s ? xml.Substring(s, e - s) : null;
        }

        private static string ExtractXmlInnerText(string xml, string tagName)
        {
            int open = xml.IndexOf("<" + tagName, StringComparison.OrdinalIgnoreCase);
            if (open < 0) return null;
            int gt = xml.IndexOf('>', open);
            if (gt < 0) return null;
            int close = xml.IndexOf("</" + tagName + ">", gt + 1, StringComparison.OrdinalIgnoreCase);
            if (close < 0) return null;
            return xml.Substring(gt + 1, close - gt - 1);
        }

        private static string ExtractModelIdFromHtml(string html)
        {
            if (string.IsNullOrEmpty(html)) return null;
            int pos = html.IndexOf("prena:model=", StringComparison.OrdinalIgnoreCase);
            if (pos >= 0)
            {
                int start = pos + "prena:model=".Length;
                int end = html.IndexOf("-->", start, StringComparison.Ordinal);
                if (end > start)
                {
                    string id = html.Substring(start, end - start).Trim();
                    if (id.Length > 0) return Path.GetFileName(id);
                }
            }
            int mPos = html.IndexOf("local://model/", StringComparison.OrdinalIgnoreCase);
            if (mPos >= 0)
            {
                int start = mPos + "local://model/".Length;
                int end = start;
                while (end < html.Length && html[end] != '"' && html[end] != '\'' && !char.IsWhiteSpace(html[end])) end++;
                if (end > start) return Path.GetFileName(html.Substring(start, end - start));
            }
            return null;
        }

        private void PersistModelAsset(dynamic pres, string modelId, string sourcePath, string html)
        {
            string id = !string.IsNullOrEmpty(modelId) ? Path.GetFileName(modelId) : ExtractModelIdFromHtml(html);
            if (string.IsNullOrEmpty(id)) return;

            byte[] bytes = null;
            if (!string.IsNullOrEmpty(sourcePath) && File.Exists(sourcePath))
            {
                try { bytes = File.ReadAllBytes(sourcePath); } catch { }
            }
            if (bytes == null)
            {
                bytes = _server.ResolveModelBytes(id);
            }
            if (bytes == null || bytes.Length == 0) return;

            try
            {
                string cachePath = Path.Combine(LocalServer.GetLocalModelsCacheDir(), id);
                if (!File.Exists(cachePath)) File.WriteAllBytes(cachePath, bytes);
            }
            catch { }

            try
            {
                string presDir = Convert.ToString(pres.Path);
                if (!string.IsNullOrEmpty(presDir))
                {
                    _server.SetActivePresentationDir(presDir);
                    string sidecarDir = Path.Combine(presDir, "prena_models");
                    Directory.CreateDirectory(sidecarDir);
                    File.WriteAllBytes(Path.Combine(sidecarDir, id), bytes);
                }
            }
            catch { }

            _server.RegisterEmbeddedModel(id, bytes);
            if (bytes.Length <= MaxEmbeddedGlbBytes)
            {
                try
                {
                    dynamic parts = pres.CustomXMLParts;
                    int count = (int)parts.Count;
                    for (int i = count; i >= 1; i--)
                    {
                        try
                        {
                            dynamic part = parts.Item(i);
                            string xml = Convert.ToString(part.XML) ?? "";
                            if (xml.Contains("PrenaModel") && string.Equals(ExtractXmlAttr(xml, "id"), id, StringComparison.OrdinalIgnoreCase))
                            {
                                part.Delete();
                            }
                        }
                        catch { }
                    }
                    string b64 = Convert.ToBase64String(bytes);
                    string modelXml = "<PrenaModel xmlns=\"urn:prena:model\" id=\"" + id + "\">" + b64 + "</PrenaModel>";
                    parts.Add(modelXml);
                    _lastSyncedPresKey = null;
                }
                catch { }
            }
        }

        public void InsertWidgetToActiveSlide(InsertDialogResultData data)
        {
            dynamic pres = _app.ActivePresentation;
            PersistModelAsset(pres, data.ModelId, data.ModelSourcePath, data.Html);
            dynamic slide = null;

            try
            {
                dynamic activeWin = _app.ActiveWindow;
                slide = activeWin.View.Slide;
            }
            catch { }

            if (slide == null)
            {
                try
                {
                    dynamic activeWin = _app.ActiveWindow;
                    slide = activeWin.Selection.SlideRange.Item(1);
                }
                catch { }
            }

            if (slide == null)
            {
                if ((int)pres.Slides.Count > 0)
                {
                    slide = pres.Slides.Item(1);
                }
                else
                {
                    throw new InvalidOperationException("当前演示文稿没有任何幻灯片，请先新建一页幻灯片。");
                }
            }

            float slideW = 960f;
            float slideH = 540f;
            try
            {
                slideW = Convert.ToSingle(pres.PageSetup.SlideWidth);
                slideH = Convert.ToSingle(pres.PageSetup.SlideHeight);
            }
            catch { }

            float rectW = slideW * 0.56f;
            float rectH = slideH * 0.72f;
            float rectLeft = slideW * 0.39f;
            float rectTop = slideH * 0.16f;

            string taggedHtml = data.Html.Contains("prena:title=")
                ? data.Html
                : string.Format("<!--prena:title={0}-->\n{1}", data.Title, data.Html);

            dynamic shapes = slide.Shapes;
            dynamic shape;

            if (!string.IsNullOrEmpty(data.CoverImagePath) && File.Exists(data.CoverImagePath))
            {
                // msoFalse = 0 (LinkToFile), msoTrue = -1 (SaveWithDocument)
                shape = shapes.AddPicture(data.CoverImagePath, 0, -1, rectLeft, rectTop, rectW, rectH);
                shape.AlternativeText = taggedHtml;

                if (data.DeleteTempImage)
                {
                    try { File.Delete(data.CoverImagePath); } catch { }
                }
            }
            else
            {
                // msoShapeRectangle = 1
                shape = shapes.AddShape(1, rectLeft, rectTop, rectW, rectH);
                try
                {
                    shape.Fill.ForeColor.RGB = 0x003B291E;
                    shape.Line.ForeColor.RGB = 0x00F8BD38;
                    shape.Line.Weight = 2.0f;
                }
                catch { }

                if (data.StoreInAltText)
                {
                    shape.AlternativeText = taggedHtml;
                    shape.TextFrame.TextRange.Text = string.Format("轻呈 交互课件\r\n「{0}」\r\n\r\n按 F5 放映时自动激活交互画面", data.Title);
                    try
                    {
                        shape.TextFrame.TextRange.Font.Size = 16f;
                        shape.TextFrame.TextRange.Font.Color.RGB = 0x00F8FAFC;
                    }
                    catch { }
                }
                else
                {
                    shape.TextFrame.TextRange.Text = taggedHtml;
                    try { shape.TextFrame.TextRange.Font.Size = 7f; } catch { }
                }
            }
        }

        public SelectedWidgetInfo TryReadSelectedWidget()
        {
            try
            {
                dynamic pres = _app.ActivePresentation;
                string presDir = null;
                try
                {
                    string p = Convert.ToString(pres.Path);
                    if (!string.IsNullOrEmpty(p)) presDir = p;
                    _server.SetActivePresentationDir(presDir);
                    SyncEmbeddedModelsFromPresentation(pres);
                }
                catch { }

                dynamic activeWin = _app.ActiveWindow;
                dynamic sel = activeWin.Selection;
                int selType = 0;
                try { selType = Convert.ToInt32(sel.Type); } catch { }
                // ppSelectionShapes = 2
                if (selType != 2) return null;

                dynamic shapeRange = sel.ShapeRange;
                if ((int)shapeRange.Count < 1) return null;

                dynamic shape = shapeRange.Item(1);
                string html = ReadShapeHtml(shape, presDir);
                if (string.IsNullOrEmpty(html)) return null;

                int slideIndex = 1;
                try { slideIndex = Convert.ToInt32(activeWin.View.Slide.SlideIndex); } catch { }
                string shapeId = "";
                try { shapeId = Convert.ToString(shape.Id); } catch { }
                string shapeName = "轻呈封面图";
                try { shapeName = Convert.ToString(shape.Name); } catch { }

                return new SelectedWidgetInfo
                {
                    ShapeId = shapeId,
                    ShapeName = shapeName,
                    SlideIndex = slideIndex,
                    Title = ExtractTitle(html, shapeName),
                    Html = html
                };
            }
            catch
            {
                return null;
            }
        }

        public string BuildEditTargetJson(SelectedWidgetInfo info)
        {
            if (info == null) return "{\"widget\":null}";
            var ser = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
            return ser.Serialize(new
            {
                widget = new
                {
                    shapeId = info.ShapeId,
                    shapeName = info.ShapeName,
                    slideIndex = info.SlideIndex,
                    title = info.Title,
                    html = info.Html
                }
            });
        }

        public void UpdateSelectedWidgetInPlace(InsertDialogResultData data)
        {
            dynamic pres = _app.ActivePresentation;
            PersistModelAsset(pres, data.ModelId, data.ModelSourcePath, data.Html);
            dynamic slide = null;

            if (data.TargetSlideIndex > 0)
            {
                try { slide = pres.Slides.Item(data.TargetSlideIndex); } catch { }
            }
            if (slide == null)
            {
                try { slide = _app.ActiveWindow.View.Slide; } catch { }
            }
            if (slide == null)
            {
                throw new InvalidOperationException("未能定位目标幻灯片，请先选中对应页面。");
            }

            dynamic shapes = slide.Shapes;
            dynamic targetShape = null;
            int count = (int)shapes.Count;
            for (int i = 1; i <= count; i++)
            {
                dynamic s = shapes.Item(i);
                string sid = "";
                string sname = "";
                try { sid = Convert.ToString(s.Id); } catch { }
                try { sname = Convert.ToString(s.Name); } catch { }
                if (!string.IsNullOrEmpty(data.TargetShapeId) && sid == data.TargetShapeId)
                {
                    targetShape = s;
                    break;
                }
                if (!string.IsNullOrEmpty(data.TargetShapeName) && sname == data.TargetShapeName)
                {
                    targetShape = s;
                }
            }

            if (targetShape == null)
            {
                try
                {
                    dynamic sel = _app.ActiveWindow.Selection;
                    if (Convert.ToInt32(sel.Type) == 2 && (int)sel.ShapeRange.Count >= 1)
                    {
                        targetShape = sel.ShapeRange.Item(1);
                    }
                }
                catch { }
            }

            if (targetShape == null)
            {
                throw new InvalidOperationException("未在当前页面找到要更新的轻呈图形（可能已被删除）。");
            }

            string taggedHtml = data.Html.Contains("prena:title=")
                ? data.Html
                : string.Format("<!--prena:title={0}-->\n{1}", data.Title, data.Html);

            if (data.KeepExistingCover || string.IsNullOrEmpty(data.CoverImagePath) || !File.Exists(data.CoverImagePath))
            {
                targetShape.AlternativeText = taggedHtml;
                try
                {
                    if ((int)targetShape.HasTextFrame == -1 && (int)targetShape.TextFrame.HasText == -1)
                    {
                        string curTxt = Convert.ToString(targetShape.TextFrame.TextRange.Text) ?? "";
                        if (curTxt.Contains("轻呈 交互课件"))
                        {
                            targetShape.TextFrame.TextRange.Text = string.Format("轻呈 交互课件\r\n「{0}」\r\n\r\n按 F5 放映时自动激活交互画面", data.Title);
                        }
                    }
                }
                catch { }
                return;
            }

            // Replace cover image at exact same Left/Top/Width/Height and ZOrderPosition
            float left = Convert.ToSingle(targetShape.Left);
            float top = Convert.ToSingle(targetShape.Top);
            float width = Convert.ToSingle(targetShape.Width);
            float height = Convert.ToSingle(targetShape.Height);
            int oldZ = 0;
            try { oldZ = Convert.ToInt32(targetShape.ZOrderPosition); } catch { }

            dynamic newShape = shapes.AddPicture(data.CoverImagePath, 0, -1, left, top, width, height);
            newShape.AlternativeText = taggedHtml;

            if (data.DeleteTempImage)
            {
                try { File.Delete(data.CoverImagePath); } catch { }
            }

            if (oldZ > 0)
            {
                try
                {
                    int guard = 0;
                    // msoSendBackward = 3
                    while (Convert.ToInt32(newShape.ZOrderPosition) > oldZ && guard < 200)
                    {
                        newShape.ZOrder(3);
                        guard++;
                    }
                }
                catch { }
            }

            try { targetShape.Delete(); } catch { }
        }

        public string ExportEmergencyWeb(out int exportedCount)
        {
            exportedCount = 0;
            dynamic pres = _app.ActivePresentation;
            string presName = Convert.ToString(pres.Name);
            string presDir = null;
            try
            {
                string p = Convert.ToString(pres.Path);
                if (!string.IsNullOrEmpty(p)) presDir = p;
                _server.SetActivePresentationDir(presDir);
                SyncEmbeddedModelsFromPresentation(pres);
            }
            catch { }

            string baseOut = !string.IsNullOrEmpty(presDir)
                ? presDir
                : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string stem = Path.GetFileNameWithoutExtension(presName);
            string outDir = Path.Combine(baseOut, stem + "_应急网页版");
            string libsDir = Path.Combine(outDir, "libs");
            Directory.CreateDirectory(libsDir);
            for (int li = 0; li < LocalServer.OfflineLibNames.Length; li++)
            {
                string libName = LocalServer.OfflineLibNames[li];
                byte[] libBytes = LocalServer.GetEmbeddedBytes(libName);
                if (libBytes.Length > 0)
                {
                    File.WriteAllBytes(Path.Combine(libsDir, libName), libBytes);
                }
            }

            StringBuilder cards = new StringBuilder();
            dynamic slides = pres.Slides;
            int slideCount = (int)slides.Count;

            for (int s = 1; s <= slideCount; s++)
            {
                dynamic slide = slides.Item(s);
                dynamic shapes = slide.Shapes;
                int shapeCount = (int)shapes.Count;
                int localIdx = 0;
                for (int i = 1; i <= shapeCount; i++)
                {
                    dynamic shape = shapes.Item(i);
                    string rawHtml = ReadShapeHtml(shape, presDir);
                    if (rawHtml == null) continue;
                    localIdx++;
                    exportedCount++;

                    string shapeName = "第" + s + "页互动" + localIdx;
                    try { shapeName = Convert.ToString(shape.Name); } catch { }
                    string title = ExtractTitle(rawHtml, shapeName);
                    string finalHtml = LocalServer.RewriteOfflineLibUrls(rawHtml, true, "./libs/");

                    string modelId = ExtractModelIdFromHtml(rawHtml);
                    if (!string.IsNullOrEmpty(modelId))
                    {
                        byte[] modelBytes = _server.ResolveModelBytes(modelId);
                        if (modelBytes != null && modelBytes.Length > 0)
                        {
                            if (modelBytes.Length <= 4194304 && finalHtml.Contains("MODEL_INLINE_B64 = \"\""))
                            {
                                string b64 = Convert.ToBase64String(modelBytes);
                                finalHtml = finalHtml.Replace("MODEL_INLINE_B64 = \"\"", "MODEL_INLINE_B64 = \"" + b64 + "\"");
                            }
                            else
                            {
                                string modelsDir = Path.Combine(outDir, "models");
                                Directory.CreateDirectory(modelsDir);
                                File.WriteAllBytes(Path.Combine(modelsDir, modelId), modelBytes);
                                finalHtml = finalHtml.Replace("/models/" + modelId, "./models/" + modelId);
                            }
                        }
                    }

                    string fileName = string.Format("slide_{0:D2}_{1}.html", s, localIdx);
                    File.WriteAllText(Path.Combine(outDir, fileName), finalHtml, Encoding.UTF8);
                    cards.AppendFormat(
                        "<a class='card' href='./{0}' target='_blank'><div class='badge'>第 {1} 页</div><div class='title'>{2}</div><div class='sub'>{0}</div></a>",
                        fileName, s, title);
                }
            }

            if (exportedCount == 0)
            {
                cards.Append("<div class='empty'>当前 PPT 中未检测到包含 HTML 代码的封面图或矩形框。</div>");
            }

            string indexHtml = "<!doctype html><html lang='zh-CN'><head><meta charset='UTF-8'/><title>" + presName + " - 应急网页版</title>"
                + "<style>body{margin:0;font-family:'Microsoft YaHei',sans-serif;background:#0f172a;color:#f8fafc;padding:40px;}"
                + ".grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(260px,1fr));gap:16px;margin-top:24px;}"
                + ".card{display:block;text-decoration:none;background:#1e293b;border:1px solid #334155;border-radius:12px;padding:20px;color:#f8fafc;}"
                + ".card:hover{border-color:#38bdf8;}.badge{display:inline-block;font-size:12px;background:#0284c7;padding:3px 10px;border-radius:99px;margin-bottom:10px;}"
                + ".title{font-size:18px;font-weight:600;margin-bottom:6px;}.sub{font-size:12px;color:#64748b;}</style></head><body>"
                + "<h1>" + presName + "</h1><p>轻呈（Prena）离线应急导出包（共 " + exportedCount + " 个交互页，断网可直接点击打开）</p>"
                + "<div class='grid'>" + cards.ToString() + "</div></body></html>";

            string indexPath = Path.Combine(outDir, "index.html");
            File.WriteAllText(indexPath, indexHtml, Encoding.UTF8);
            try { Process.Start(indexPath); } catch { }
            return outDir;
        }

        public void Dispose()
        {
            _pollTimer.Stop();
            _pollTimer.Dispose();
            CloseAllOverlays();
            _server.Dispose();
            if (!_uiInvoker.IsDisposed) _uiInvoker.Dispose();
        }
    }
}
