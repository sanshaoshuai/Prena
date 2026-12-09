<p align="center">
  <img src="./assets/prena-logo.png" width="110" alt="Prena 轻呈 Logo" />
</p>

<h1 align="center">轻呈 · Prena</h1>

<p align="center">
  让 PowerPoint 与 WPS 演示文稿原生内嵌、离线运行 <b>3D 与 HTML 交互课件</b>
</p>

---

## 产品双形态（同一仓库统一管理）

| 产品名称 | 目录 | 形态与适用场景 |
| :--- | :--- | :--- |
| **轻呈PPT插件** | `plugin/addin-win/` | Windows 原生 COM 加载项（C# `.NET 4.8 AnyCPU`），同时支持 32/64 位 **Microsoft PowerPoint** 与 **WPS 演示**；单文件图形化安装程序（免管理员权限），含顶部「轻呈」选项卡、无边框现代工作台弹窗与右侧任务抽屉。 |
| **轻呈客户端** | `client/` | Tauri v2（Rust + React）独立绿色便携客户端，U 盘即插即用，适合不便安装插件的临时教室环境及后续跨平台扩展。 |

## 核心特性
- **封面图片占位 + 放映原位激活**：插入时实时预览 3D / HTML 场景并像素级裁切高清封面图插入幻灯片，HTML 代码存储在图片「可选文字」中，编辑页与导出 PDF 清爽美观，按 F5 放映时原位激活交互画面；
- **纯离线 3D 引擎**：内置离线 `Three.js`（`<script src="local://three.min.js">`），断网教室同样丝滑运行；
- **无边框 Studio 弹窗 + 右侧抽屉**：支持浅色/深色主题切换、学科模板库、代码工坊、本地 HTML 导入与自定义封面图；
- **课堂防翻车保障**：支持一键全屏放大、翻页状态记忆、键盘与翻页笔透传，以及一键导出纯离线应急网页包。

## 目录结构

```text
prena/
├── assets/                 # 品牌 Logo 与多分辨率图标
├── plugin/addin-win/       # 轻呈PPT插件（COM Add-in + 单文件安装程序）
├── client/                 # 轻呈客户端（Tauri v2 独立绿色版）
├── demo/                   # 3D 交互测试课件（.pptx）
├── releases/               # 构建输出的发行安装程序与绿色包
└── scripts/                # 统一构建发布脚本与课件生成脚本
```

## 快速构建与使用

```powershell
# 一键构建「轻呈PPT插件」与「轻呈客户端」并输出至 releases/
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build_releases.ps1 -Target All
```

- **安装插件**：双击 `releases/轻呈PPT插件安装程序.exe`（免管理员权限），重启 PowerPoint 或 WPS，顶部菜单栏即出现 **「轻呈」** 选项卡。
- **绿色应急运行**：直接双击 `releases/轻呈客户端.exe`。
