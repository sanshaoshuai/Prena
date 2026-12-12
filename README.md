<p align="center">
  <img src="./assets/prena-logo.png" width="110" alt="Prena 轻呈 Logo" />
</p>

<h1 align="center">轻呈 · Prena</h1>

<p align="center">
  让 PowerPoint 与 WPS 演示文稿原生内嵌、离线运行 <b>K12 3D 与 HTML 交互课件</b>
</p>

---

## 统一架构与产品双形态（V0.2）

采用 **「`shared/` 共享离线资产 + `studio-ui/` 多入口统一前端 + 双薄原生外壳」** 架构，插件与客户端共用全部教研模板与核心工坊组件，同时各自保留最契合使用场景的窗口形态与专属能力：

| 产品形态 | 目录 | 形态与适用场景 |
| :--- | :--- | :--- |
| **轻呈PPT插件** | `plugin/addin-win/` | Windows 原生 COM 加载项（C# `.NET 4.8 AnyCPU`），支持 32/64 位 **PowerPoint** 与 **WPS 演示**；含顶部「轻呈」选项卡、无边框现代工作台弹窗与 360px 右侧抽屉，免管理员权限一键安装。 |
| **轻呈客户端** | `client/src-tauri/` | Tauri v2（Rust）独立绿色便携客户端，U 盘即插即用，适合教室冰点还原 / 禁装插件环境；含实时放映监控台、运行日志与系统托盘。 |
| **统一前端工坊** | `studio-ui/` | React + Vite + `vite-plugin-singlefile` 单文件多入口界面（`#plugin-drawer` / `#plugin-studio` / `#client`），一套代码同时内嵌进插件 DLL 与绿色客户端。 |
| **K12 共享资产** | `shared/` | 唯一真源：离线教学库（`Three.js` / `OrbitControls` / `ECharts` / `KaTeX`）、K12 学科模板库（`builtins.json`）与公共放映桥接脚本。 |

## 核心特性
- **封面图片占位 + 放映原位激活**：插入时实时预览并像素级裁切高清封面图，HTML 代码与元数据保存在图片「可选文字」中，编辑排版与导出 PDF 清爽美观，按 F5 放映时原位激活交互；
- **选中封面一键二次编辑（原地无损更新）**：在 PPT / WPS 中单击选中已插入的轻呈封面，点击「编辑选中课件」自动回填代码与标题，修改后原地替换封面与代码，原有位置、尺寸与图层顺序丝毫不乱；
- **K12 全量离线底座 + CDN 自动接管**：内置 `Three.js`、`OrbitControls`、`ECharts`、`KaTeX`（字体全内联），支持 `local://` 协议并自动拦截常见外部 CDN 链接，断网教室零延迟运行；
- **课堂防翻车保障**：支持一键全屏放大、翻页状态记忆、翻页笔/键盘透传，以及一键导出纯离线应急网页包（自动携带全套离线库）。

## 目录结构

```text
prena/
├── assets/                 # 品牌透明 Logo 与多分辨率图标
├── shared/                 # 共享离线库、K12 教研模板库、公共脚本
├── studio-ui/              # 统一多入口前端工程（单文件内联构建）
├── plugin/addin-win/       # 轻呈PPT插件（C# 薄外壳 + 单文件安装程序）
├── client/                 # 轻呈客户端（Tauri v2 薄外壳）
├── demo/                   # 3D 交互测试课件（.pptx）
├── releases/               # 构建输出的发行安装程序与绿色包
└── scripts/                # 统一构建发布脚本与课件生成脚本
```

## 快速构建与使用

```powershell
# 一键构建 studio-ui + 轻呈PPT插件 + 轻呈客户端并输出至 releases/
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build_releases.ps1 -Target All
```

- **安装插件**：双击 `releases/轻呈PPT插件安装程序.exe`（免管理员权限），重启 PowerPoint 或 WPS，顶部菜单栏即出现 **「轻呈」** 选项卡。
- **绿色应急运行**：直接双击 `releases/轻呈客户端.exe`。
