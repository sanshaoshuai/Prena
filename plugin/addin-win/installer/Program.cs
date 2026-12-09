using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Prena.Installer
{
    internal static class InstallerCore
    {
        public const string AppVersion = "0.1.0";
        public const string ProgIdAddin = "Prena.Addin";
        public const string ClsidAddin = "{D4E7A218-5F93-4B61-A3C9-8E12F74B9021}";
        public const string ClassAddin = "Prena.Addin.Connect";

        public const string ProgIdTaskPane = "Prena.TaskPaneHost";
        public const string ClsidTaskPane = "{E91B4C62-7A3D-4E58-91F2-6C08A43D5187}";
        public const string ClassTaskPane = "Prena.Addin.TaskPaneHostControl";

        public const string AssemblyName = "PrenaAddin, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null";
        public const string RuntimeVersion = "v4.0.30319";
        public const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PrenaAddin";

        public static string InstallDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Prena",
                    "Plugin");
            }
        }

        public static bool IsInstalled()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Office\PowerPoint\Addins\" + ProgIdAddin))
            {
                return k != null;
            }
        }

        public static bool HasPowerPoint()
        {
            using (RegistryKey k1 = Registry.ClassesRoot.OpenSubKey("PowerPoint.Application"))
            {
                return k1 != null;
            }
        }

        public static bool HasWps()
        {
            using (RegistryKey k1 = Registry.ClassesRoot.OpenSubKey("KWPP.Application"))
            using (RegistryKey k2 = Registry.CurrentUser.OpenSubKey(@"Software\Kingsoft\Office"))
            {
                return k1 != null || k2 != null;
            }
        }

        public static bool IsHostRunning()
        {
            return Process.GetProcessesByName("POWERPNT").Length > 0
                || Process.GetProcessesByName("wpp").Length > 0;
        }

        public static Image LoadEmbeddedLogo()
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream("prena-logo.png"))
                {
                    if (s != null) return Image.FromStream(s);
                }
            }
            catch { }
            return null;
        }

        public static Icon LoadEmbeddedIcon()
        {
            try
            {
                return Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            }
            catch
            {
                return null;
            }
        }

        private static void ExtractResource(string resName, string destPath)
        {
            string dir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream(resName))
            {
                if (s == null) throw new InvalidOperationException("安装包内缺少内嵌资源：" + resName);
                using (FileStream fs = new FileStream(destPath, FileMode.Create, FileAccess.Write))
                {
                    s.CopyTo(fs);
                }
            }
        }

        private static void RegisterComClass(string progId, string clsid, string className, string description, string codeBase, bool isActiveXControl)
        {
            using (RegistryKey pk = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + progId))
            {
                pk.SetValue("", description);
            }
            using (RegistryKey pkClsid = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + progId + @"\CLSID"))
            {
                pkClsid.SetValue("", clsid);
            }

            string[] clsidRoots = new string[]
            {
                @"Software\Classes\CLSID\" + clsid,
                @"Software\Classes\WOW6432Node\CLSID\" + clsid
            };

            foreach (string root in clsidRoots)
            {
                using (RegistryKey ck = Registry.CurrentUser.CreateSubKey(root))
                {
                    ck.SetValue("", className);
                }
                using (RegistryKey progKey = Registry.CurrentUser.CreateSubKey(root + @"\ProgId"))
                {
                    progKey.SetValue("", progId);
                }
                using (RegistryKey inproc = Registry.CurrentUser.CreateSubKey(root + @"\InprocServer32"))
                {
                    inproc.SetValue("", "mscoree.dll");
                    inproc.SetValue("ThreadingModel", "Both");
                    inproc.SetValue("Class", className);
                    inproc.SetValue("Assembly", AssemblyName);
                    inproc.SetValue("RuntimeVersion", RuntimeVersion);
                    inproc.SetValue("CodeBase", codeBase);
                }
                using (RegistryKey cat = Registry.CurrentUser.CreateSubKey(root + @"\Implemented Categories\{62C8FE65-4EBB-45E7-B440-6E39B2CDBF29}"))
                {
                }
                if (isActiveXControl)
                {
                    using (RegistryKey ctrl = Registry.CurrentUser.CreateSubKey(root + @"\Control")) { }
                    using (RegistryKey misc = Registry.CurrentUser.CreateSubKey(root + @"\MiscStatus"))
                    {
                        misc.SetValue("", "0");
                    }
                    using (RegistryKey misc1 = Registry.CurrentUser.CreateSubKey(root + @"\MiscStatus\1"))
                    {
                        misc1.SetValue("", "131473");
                    }
                }
            }
        }

        public static void Install()
        {
            string dir = InstallDir;
            Directory.CreateDirectory(dir);
            Directory.CreateDirectory(Path.Combine(dir, "x86"));
            Directory.CreateDirectory(Path.Combine(dir, "x64"));

            string dllPath = Path.Combine(dir, "PrenaAddin.dll");
            ExtractResource("payload_PrenaAddin.dll", dllPath);
            ExtractResource("payload_Microsoft.Web.WebView2.Core.dll", Path.Combine(dir, "Microsoft.Web.WebView2.Core.dll"));
            ExtractResource("payload_Microsoft.Web.WebView2.WinForms.dll", Path.Combine(dir, "Microsoft.Web.WebView2.WinForms.dll"));
            ExtractResource("payload_x86_WebView2Loader.dll", Path.Combine(dir, "x86", "WebView2Loader.dll"));
            ExtractResource("payload_x64_WebView2Loader.dll", Path.Combine(dir, "x64", "WebView2Loader.dll"));

            string selfPath = Assembly.GetExecutingAssembly().Location;
            string uninstallerPath = Path.Combine(dir, "Uninstaller.exe");
            if (!string.Equals(Path.GetFullPath(selfPath), Path.GetFullPath(uninstallerPath), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(selfPath, uninstallerPath, true);
            }

            string codeBase = new Uri(dllPath).AbsoluteUri;
            RegisterComClass(ProgIdAddin, ClsidAddin, ClassAddin, "轻呈PPT插件（PowerPoint & WPS 交互课件插件）", codeBase, false);
            RegisterComClass(ProgIdTaskPane, ClsidTaskPane, ClassTaskPane, "轻呈右侧抽屉宿主控件", codeBase, true);

            using (RegistryKey ppt = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Office\PowerPoint\Addins\" + ProgIdAddin))
            {
                ppt.SetValue("FriendlyName", "轻呈PPT插件");
                ppt.SetValue("Description", "在幻灯片中插入离线 3D 与 HTML 交互课件");
                ppt.SetValue("LoadBehavior", 3, RegistryValueKind.DWord);
                ppt.SetValue("CommandLineSafe", 0, RegistryValueKind.DWord);
            }

            using (RegistryKey wpsWl = Registry.CurrentUser.CreateSubKey(@"Software\Kingsoft\Office\WPP\AddinsWL"))
            {
                wpsWl.SetValue(ProgIdAddin, "");
            }
            using (RegistryKey wps = Registry.CurrentUser.CreateSubKey(@"Software\Kingsoft\Office\WPP\Addins\" + ProgIdAddin))
            {
                wps.SetValue("FriendlyName", "轻呈PPT插件");
                wps.SetValue("Description", "在幻灯片中插入离线 3D 与 HTML 交互课件");
                wps.SetValue("LoadBehavior", 3, RegistryValueKind.DWord);
            }

            using (RegistryKey uninst = Registry.CurrentUser.CreateSubKey(UninstallKeyPath))
            {
                uninst.SetValue("DisplayName", "轻呈PPT插件");
                uninst.SetValue("DisplayVersion", AppVersion);
                uninst.SetValue("Publisher", "Prena");
                uninst.SetValue("InstallLocation", dir);
                uninst.SetValue("DisplayIcon", uninstallerPath);
                uninst.SetValue("UninstallString", "\"" + uninstallerPath + "\" /uninstall");
                uninst.SetValue("NoModify", 1, RegistryValueKind.DWord);
                uninst.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
        }

        private static void DeleteSubKeySafe(string subKey)
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(subKey, false); } catch { }
        }

        public static void Uninstall()
        {
            DeleteSubKeySafe(@"Software\Classes\" + ProgIdAddin);
            DeleteSubKeySafe(@"Software\Classes\CLSID\" + ClsidAddin);
            DeleteSubKeySafe(@"Software\Classes\WOW6432Node\CLSID\" + ClsidAddin);

            DeleteSubKeySafe(@"Software\Classes\" + ProgIdTaskPane);
            DeleteSubKeySafe(@"Software\Classes\CLSID\" + ClsidTaskPane);
            DeleteSubKeySafe(@"Software\Classes\WOW6432Node\CLSID\" + ClsidTaskPane);

            DeleteSubKeySafe(@"Software\Microsoft\Office\PowerPoint\Addins\" + ProgIdAddin);
            DeleteSubKeySafe(@"Software\Kingsoft\Office\WPP\Addins\" + ProgIdAddin);
            DeleteSubKeySafe(UninstallKeyPath);

            try
            {
                using (RegistryKey wpsWl = Registry.CurrentUser.OpenSubKey(@"Software\Kingsoft\Office\WPP\AddinsWL", true))
                {
                    if (wpsWl != null) wpsWl.DeleteValue(ProgIdAddin, false);
                }
            }
            catch { }

            string dir = InstallDir;
            if (Directory.Exists(dir))
            {
                string selfPath = Path.GetFullPath(Assembly.GetExecutingAssembly().Location);
                foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    if (string.Equals(Path.GetFullPath(f), selfPath, StringComparison.OrdinalIgnoreCase)) continue;
                    try { File.Delete(f); } catch { }
                }
                foreach (string sub in new string[] { "x86", "x64" })
                {
                    string subPath = Path.Combine(dir, sub);
                    try { if (Directory.Exists(subPath)) Directory.Delete(subPath, true); } catch { }
                }
            }
        }
    }

    internal sealed class InstallerForm : Form
    {
        private readonly Label _statusVal;
        private readonly Label _envVal;
        private readonly Label _msgLabel;
        private readonly Button _btnInstall;
        private readonly Button _btnUninstall;

        public InstallerForm()
        {
            Text = "轻呈PPT插件 — 安装程序";
            ClientSize = new Size(520, 360);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(11, 17, 32);
            ForeColor = Color.FromArgb(248, 250, 252);
            Font = new Font("Microsoft YaHei UI", 9.5f);

            Icon appIcon = InstallerCore.LoadEmbeddedIcon();
            if (appIcon != null) Icon = appIcon;

            Panel header = new Panel { Dock = DockStyle.Top, Height = 96, BackColor = Color.FromArgb(15, 23, 42) };
            PictureBox logoPic = new PictureBox
            {
                Left = 26,
                Top = 21,
                Width = 52,
                Height = 52,
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.FromArgb(17, 29, 48),
                Padding = new Padding(6)
            };
            Image logoImg = InstallerCore.LoadEmbeddedLogo();
            if (logoImg != null) logoPic.Image = logoImg;

            Label title = new Label { Text = "轻呈PPT插件（Prena）", Left = 94, Top = 22, AutoSize = true, Font = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold), ForeColor = Color.White };
            Label sub = new Label { Text = "在 PowerPoint / WPS 中原生嵌入离线 3D 与 HTML 交互课件", Left = 94, Top = 52, AutoSize = true, ForeColor = Color.FromArgb(148, 163, 184) };
            header.Controls.AddRange(new Control[] { logoPic, title, sub });

            Panel card = new Panel { Left = 26, Top = 114, Width = 468, Height = 126, BackColor = Color.FromArgb(17, 24, 39) };
            Label l1 = new Label { Text = "当前状态：", Left = 16, Top = 16, AutoSize = true, ForeColor = Color.FromArgb(148, 163, 184) };
            _statusVal = new Label { Left = 96, Top = 16, Width = 356, Font = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Bold) };

            Label l2 = new Label { Text = "本机环境：", Left = 16, Top = 48, AutoSize = true, ForeColor = Color.FromArgb(148, 163, 184) };
            _envVal = new Label { Left = 96, Top = 48, Width = 356, ForeColor = Color.FromArgb(226, 232, 240) };

            Label l3 = new Label { Text = "安装位置：", Left = 16, Top = 80, AutoSize = true, ForeColor = Color.FromArgb(148, 163, 184) };
            Label pathVal = new Label { Text = InstallerCore.InstallDir, Left = 96, Top = 80, Width = 356, ForeColor = Color.FromArgb(148, 163, 184), AutoEllipsis = true };

            card.Controls.AddRange(new Control[] { l1, _statusVal, l2, _envVal, l3, pathVal });

            _msgLabel = new Label
            {
                Left = 26,
                Top = 252,
                Width = 468,
                Height = 28,
                ForeColor = Color.FromArgb(94, 234, 212),
                Text = "免管理员权限 · 同时支持 32/64 位 PowerPoint 与免费版 WPS"
            };

            _btnInstall = new Button
            {
                Text = "一键安装插件",
                Left = 26,
                Top = 290,
                Width = 288,
                Height = 42,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(13, 148, 136),
                ForeColor = Color.White,
                Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _btnInstall.FlatAppearance.BorderSize = 0;
            _btnInstall.Click += OnInstallClick;

            _btnUninstall = new Button
            {
                Text = "彻底卸载",
                Left = 326,
                Top = 290,
                Width = 168,
                Height = 42,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(30, 41, 59),
                ForeColor = Color.FromArgb(248, 250, 252),
                Font = new Font("Microsoft YaHei UI", 10f),
                Cursor = Cursors.Hand
            };
            _btnUninstall.FlatAppearance.BorderSize = 0;
            _btnUninstall.Click += OnUninstallClick;

            Controls.AddRange(new Control[] { header, card, _msgLabel, _btnInstall, _btnUninstall });
            RefreshStatus();
        }

        private void RefreshStatus()
        {
            bool installed = InstallerCore.IsInstalled();
            _statusVal.Text = installed ? "已安装（打开 PPT / WPS 顶部可见「轻呈」选项卡）" : "未安装";
            _statusVal.ForeColor = installed ? Color.FromArgb(45, 212, 191) : Color.FromArgb(250, 204, 21);
            _btnInstall.Text = installed ? "重新安装 / 更新插件" : "一键安装插件";
            _btnUninstall.Enabled = installed;

            string ppt = InstallerCore.HasPowerPoint() ? "PowerPoint ✓" : "PowerPoint 未检测";
            string wps = InstallerCore.HasWps() ? "WPS 演示 ✓" : "WPS 未检测";
            _envVal.Text = ppt + "    |    " + wps;
        }

        private void OnInstallClick(object sender, EventArgs e)
        {
            if (InstallerCore.IsHostRunning())
            {
                DialogResult dr = MessageBox.Show(
                    this,
                    "检测到 PowerPoint 或 WPS 正在运行，建议先关闭后再安装/更新以避免文件被占用。\n\n如果已关闭或确认继续，请点击“确定”。",
                    "轻呈PPT插件安装程序",
                    MessageBoxButtons.OKCancel,
                    MessageBoxIcon.Information);
                if (dr != DialogResult.OK) return;
            }

            try
            {
                InstallerCore.Install();
                RefreshStatus();
                _msgLabel.ForeColor = Color.FromArgb(45, 212, 191);
                _msgLabel.Text = "安装成功！请重新打开 PowerPoint 或 WPS 体验「轻呈」。";
                MessageBox.Show(
                    this,
                    "轻呈PPT插件安装成功！\n\n请重新打开 Microsoft PowerPoint 或 WPS 演示，顶部菜单栏将出现「轻呈」选项卡。\n（可在系统“应用和功能”或本程序中随时一键卸载）",
                    "安装完成",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    this,
                    "安装失败：" + ex.Message + "\n\n如果提示文件被占用，请先完全关闭 PowerPoint / WPS 后重试。",
                    "安装失败",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void OnUninstallClick(object sender, EventArgs e)
        {
            DialogResult dr = MessageBox.Show(
                this,
                "确定要彻底卸载「轻呈PPT插件」吗？\n（不会删除你已经保存的 PPT 课件文件）",
                "确认卸载",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (dr != DialogResult.Yes) return;

            try
            {
                InstallerCore.Uninstall();
                RefreshStatus();
                _msgLabel.ForeColor = Color.FromArgb(250, 204, 21);
                _msgLabel.Text = "已彻底卸载并清理所有注册表项。";
                MessageBox.Show(this, "轻呈PPT插件已彻底卸载。", "卸载完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "卸载过程中出现异常：" + ex.Message, "卸载提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args != null && args.Length > 0 && string.Equals(args[0], "/uninstall", StringComparison.OrdinalIgnoreCase))
            {
                DialogResult dr = MessageBox.Show(
                    "确定要卸载「轻呈PPT插件」吗？",
                    "卸载轻呈PPT插件",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (dr == DialogResult.Yes)
                {
                    InstallerCore.Uninstall();
                    MessageBox.Show("轻呈PPT插件已彻底卸载。", "卸载完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return;
            }

            Application.Run(new InstallerForm());
        }
    }
}
