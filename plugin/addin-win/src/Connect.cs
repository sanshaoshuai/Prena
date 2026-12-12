using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Prena.Addin
{
    [ComVisible(true)]
    [Guid("D4E7A218-5F93-4B61-A3C9-8E12F74B9021")]
    [ProgId("Prena.Addin")]
    [ClassInterface(ClassInterfaceType.AutoDual)]
    public class Connect : IDTExtensibility2, IRibbonExtensibility, ICustomTaskPaneConsumer
    {
        private static bool _resolverRegistered;
        private dynamic _app;
        private SlideController _controller;
        private ICTPFactory _ctpFactory;
        private dynamic _nativeTaskPane;
        private DockedDrawerForm _fallbackDrawer;

        static Connect()
        {
            RegisterAssemblyResolver();
        }

        private static void RegisterAssemblyResolver()
        {
            if (_resolverRegistered) return;
            _resolverRegistered = true;
            AppDomain.CurrentDomain.AssemblyResolve += delegate (object sender, ResolveEventArgs args)
            {
                try
                {
                    string asmName = new AssemblyName(args.Name).Name + ".dll";
                    string folder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                    if (string.IsNullOrEmpty(folder)) return null;
                    string candidate = Path.Combine(folder, asmName);
                    if (File.Exists(candidate))
                    {
                        return Assembly.LoadFrom(candidate);
                    }
                }
                catch { }
                return null;
            };
        }

        public void OnConnection(object Application, ext_ConnectMode ConnectMode, object AddInInst, ref Array custom)
        {
            RegisterAssemblyResolver();
            _app = Application;
            try
            {
                Action<string> drawerHandler = delegate (string act)
                {
                    if (act == "insert") OnInsertPortalClick(null);
                    else if (act == "edit-selected") OnEditPortalClick(null);
                    else if (act == "export") OnExportWebClick(null);
                };
                _controller = new SlideController((object)_app, drawerHandler);
            }
            catch (Exception ex)
            {
                MessageBox.Show("轻呈PPT插件初始化异常：" + ex.Message, "轻呈PPT插件", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        public void OnDisconnection(ext_DisconnectMode RemoveMode, ref Array custom)
        {
            CloseDrawer();
            if (_controller != null)
            {
                _controller.Dispose();
                _controller = null;
            }
            _ctpFactory = null;
            _app = null;
        }

        public void OnAddInsUpdate(ref Array custom) { }
        public void OnStartupComplete(ref Array custom) { }

        public void OnBeginShutdown(ref Array custom)
        {
            CloseDrawer();
            if (_controller != null)
            {
                _controller.CloseAllOverlays();
            }
        }

        public void CTPFactoryAvailable(ICTPFactory CTPFactoryInst)
        {
            _ctpFactory = CTPFactoryInst;
        }

        private void CloseDrawer()
        {
            try
            {
                if (_nativeTaskPane != null)
                {
                    _nativeTaskPane.Visible = false;
                    _nativeTaskPane = null;
                }
            }
            catch { }
            try
            {
                if (_fallbackDrawer != null && !_fallbackDrawer.IsDisposed)
                {
                    _fallbackDrawer.Close();
                    _fallbackDrawer.Dispose();
                }
                _fallbackDrawer = null;
            }
            catch { }
        }

        public string GetCustomUI(string RibbonID)
        {
            return @"<customUI xmlns=""http://schemas.microsoft.com/office/2006/01/customui"">
  <ribbon>
    <tabs>
      <tab id=""tabPrena"" label=""轻呈"">
        <group id=""grpInsert"" label=""交互课件"">
          <button id=""btnInsertPortal"" label=""插入 3D / HTML 课件"" size=""large"" imageMso=""WebPagePreview"" onAction=""OnInsertPortalClick"" screentip=""插入可交互 3D 或 HTML 课件"" supertip=""打开轻呈工作台，挑选 K12 教研模板或粘贴 HTML，自动截取封面图插入当前幻灯片。"" />
          <button id=""btnEditPortal"" label=""编辑选中课件"" size=""large"" imageMso=""EditDocument"" onAction=""OnEditPortalClick"" screentip=""二次编辑当前选中的轻呈封面图"" supertip=""单击选中幻灯片里已插入的轻呈封面图后点击此按钮，原地修改代码与封面且保持原有排版不变。"" />
          <button id=""btnToggleDrawer"" label=""右侧抽屉"" size=""large"" imageMso=""TaskPane"" onAction=""OnToggleDrawerClick"" screentip=""打开或收起右侧抽屉面板"" supertip=""在 PPT / WPS 右侧展开或收起轻呈任务抽屉。"" />
          <button id=""btnExportWeb"" label=""应急导出网页包"" size=""large"" imageMso=""ExportHtmlDocument"" onAction=""OnExportWebClick"" screentip=""导出离线应急网页"" supertip=""把当前 PPT 里所有交互页一键导出为纯离线 HTML 文件夹，防止极端教室环境翻车。"" />
        </group>
        <group id=""grpPlayback"" label=""放映设置"">
          <toggleButton id=""tglEnabled"" label=""放映时自动激活"" size=""normal"" imageMso=""PlayMacro"" getPressed=""GetEnabledPressed"" onAction=""OnToggleEnabled"" />
          <toggleButton id=""tglKeepState"" label=""翻页状态记忆"" size=""normal"" imageMso=""ReviewTrackChanges"" getPressed=""GetKeepStatePressed"" onAction=""OnToggleKeepState"" />
          <toggleButton id=""tglForwardKeys"" label=""翻页键透传"" size=""normal"" imageMso=""ControlToolbox"" getPressed=""GetForwardKeysPressed"" onAction=""OnToggleForwardKeys"" />
        </group>
        <group id=""grpAbout"" label=""说明"">
          <button id=""btnHelp"" label=""关于轻呈"" size=""large"" imageMso=""Help"" onAction=""OnHelpClick"" />
        </group>
      </tab>
    </tabs>
  </ribbon>
</customUI>";
        }

        public void OnInsertPortalClick(object control)
        {
            if (_controller == null) return;
            _controller.Server.SetEditTargetJson("{\"widget\":null}");
            OpenStudioDialog();
        }

        public void OnEditPortalClick(object control)
        {
            if (_controller == null) return;
            SelectedWidgetInfo selected = _controller.TryReadSelectedWidget();
            if (selected == null)
            {
                MessageBox.Show(
                    "请先在幻灯片中单击选中一个已插入的轻呈封面图或交互框，再点击「编辑选中课件」。",
                    "轻呈PPT插件",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }
            _controller.Server.SetEditTargetJson(_controller.BuildEditTargetJson(selected));
            OpenStudioDialog();
        }

        private void OpenStudioDialog()
        {
            InsertDialogResultData result = null;
            try
            {
                using (InsertDialogForm dlg = new InsertDialogForm(_controller.Server))
                {
                    if (dlg.ShowDialog() == DialogResult.OK)
                    {
                        result = dlg.ResultData;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("打开工作台窗口失败：" + ex.Message, "轻呈PPT插件", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (result == null) return;

            try
            {
                if (result.IsUpdate)
                {
                    _controller.UpdateSelectedWidgetInPlace(result);
                }
                else
                {
                    _controller.InsertWidgetToActiveSlide(result);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("写入幻灯片失败（请确认已打开演示文稿并选中一页幻灯片）：" + ex.Message, "轻呈PPT插件", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public void OnToggleDrawerClick(object control)
        {
            if (_controller == null) return;
            string drawerUrl = _controller.Server.GetDrawerUrl();

            if (_ctpFactory != null)
            {
                try
                {
                    if (_nativeTaskPane == null)
                    {
                        _nativeTaskPane = _ctpFactory.CreateCTP("Prena.TaskPaneHost", "轻呈助手", Type.Missing);
                        try { _nativeTaskPane.DockPosition = 2; } catch { }
                        try { _nativeTaskPane.Width = 360; } catch { }
                        TaskPaneHostControl host = _nativeTaskPane.ContentControl as TaskPaneHostControl;
                        if (host != null) host.LoadUrl(drawerUrl);
                        _nativeTaskPane.Visible = true;
                    }
                    else
                    {
                        bool vis = Convert.ToBoolean(_nativeTaskPane.Visible);
                        _nativeTaskPane.Visible = !vis;
                    }
                    return;
                }
                catch
                {
                    _nativeTaskPane = null;
                }
            }

            if (_fallbackDrawer != null && !_fallbackDrawer.IsDisposed)
            {
                if (_fallbackDrawer.Visible)
                {
                    _fallbackDrawer.Hide();
                }
                else
                {
                    _fallbackDrawer.SnapToHostRight();
                    _fallbackDrawer.Show();
                }
                return;
            }

            IntPtr hostHwnd = IntPtr.Zero;
            try { hostHwnd = new IntPtr(Convert.ToInt64(_app.HWND)); } catch { }
            if (hostHwnd == IntPtr.Zero) hostHwnd = Win32Native.GetForegroundWindow();

            _fallbackDrawer = new DockedDrawerForm(hostHwnd, drawerUrl);
            _fallbackDrawer.Show();
        }

        public void OnExportWebClick(object control)
        {
            if (_controller == null) return;
            try
            {
                int count;
                string outDir = _controller.ExportEmergencyWeb(out count);
                MessageBox.Show(
                    string.Format("导出成功！共提取 {0} 个交互课件。\n位置：{1}", count, outDir),
                    "轻呈PPT插件 · 应急导出",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("导出失败：" + ex.Message, "轻呈PPT插件", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public bool GetEnabledPressed(object control)
        {
            return _controller != null && _controller.Enabled;
        }

        public void OnToggleEnabled(object control, bool pressed)
        {
            if (_controller != null)
            {
                _controller.Enabled = pressed;
                if (!pressed) _controller.CloseAllOverlays();
            }
        }

        public bool GetKeepStatePressed(object control)
        {
            return _controller != null && _controller.KeepState;
        }

        public void OnToggleKeepState(object control, bool pressed)
        {
            if (_controller != null) _controller.KeepState = pressed;
        }

        public bool GetForwardKeysPressed(object control)
        {
            return _controller != null && _controller.ForwardKeys;
        }

        public void OnToggleForwardKeys(object control, bool pressed)
        {
            if (_controller != null) _controller.ForwardKeys = pressed;
        }

        public void OnHelpClick(object control)
        {
            MessageBox.Show(
                "轻呈PPT插件（Prena）— 支持 Microsoft PowerPoint & WPS 演示\n\n"
                + "使用方式：\n"
                + "1. 点击「插入 3D / HTML 课件」，预览并自动截取封面图插进幻灯片；\n"
                + "2. 可像普通图片一样自由调整大小和位置；\n"
                + "3. 按 F5 放映时，图片区域会自动激活为可交互的 3D / HTML 画面；\n"
                + "4. 也支持手动给任意图片/矩形的「可选文字」粘贴 HTML 代码，或填写 html: ./文件路径.html。\n\n"
                + "内置离线 Three.js 引擎（local://three.min.js），断网教室同样流畅运行。",
                "关于轻呈PPT插件",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
    }
}
