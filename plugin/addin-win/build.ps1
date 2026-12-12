$ErrorActionPreference = "Stop"

$Root = $PSScriptRoot
$SrcDir = Join-Path $Root "src"
$InstallerDir = Join-Path $Root "installer"
$LibDir = Join-Path $Root "lib"
$DistDir = Join-Path $Root "dist"
$RepoRoot = Split-Path (Split-Path $Root -Parent) -Parent

$SharedLibs = Join-Path $RepoRoot "shared\offline-libs"
$TemplatesJson = Join-Path $RepoRoot "shared\templates\builtins.json"
$KeyForwardJs = Join-Path $RepoRoot "shared\scripts\key_forward.js"
$StudioHtml = Join-Path $RepoRoot "studio-ui\dist\index.html"
$LogoPng = Join-Path $RepoRoot "assets\prena-logo.png"
$AppIco = Join-Path $RepoRoot "assets\prena-icon.ico"
$ReleasesDir = Join-Path $RepoRoot "releases"

$Csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $Csc)) {
    $Csc = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
}
if (-not (Test-Path $Csc)) {
    throw "未找到 .NET Framework 4.x csc.exe 编译器"
}

if (-not (Test-Path (Join-Path $LibDir "Microsoft.Web.WebView2.Core.dll"))) {
    throw "缺少 WebView2 SDK 文件，请先准备 lib 目录"
}
if (-not (Test-Path $StudioHtml)) {
    throw "未找到统一前端构建产物: $StudioHtml，请先在 studio-ui 中执行 npm run build"
}

$RequiredLibs = @("three.min.js", "OrbitControls.js", "GLTFLoader.js", "echarts.min.js", "katex.min.js", "katex.min.css")
foreach ($lib in $RequiredLibs) {
    $p = Join-Path $SharedLibs $lib
    if (-not (Test-Path $p)) {
        throw "缺少离线教学库: $p"
    }
}

New-Item -ItemType Directory -Force -Path "$DistDir\x86","$DistDir\x64",$ReleasesDir | Out-Null

# 1. Compile PrenaAddin.dll (AnyCPU, .NET 4.8)
$OutDll = Join-Path $DistDir "PrenaAddin.dll"
$Sources = Get-ChildItem -Path $SrcDir -Filter "*.cs" | ForEach-Object { $_.FullName }

$ResourceArgs = @(
    "/resource:$StudioHtml,studio-app.html",
    "/resource:$TemplatesJson,templates.json",
    "/resource:$KeyForwardJs,key_forward.js",
    "/resource:$LogoPng,prena-logo.png"
)
foreach ($lib in $RequiredLibs) {
    $ResourceArgs += "/resource:$(Join-Path $SharedLibs $lib),$lib"
}

$DllArgs = @(
    "/nologo",
    "/target:library",
    "/platform:anycpu",
    "/optimize+",
    "/out:$OutDll"
) + $ResourceArgs + @(
    "/reference:System.dll",
    "/reference:System.Core.dll",
    "/reference:System.Drawing.dll",
    "/reference:System.Web.Extensions.dll",
    "/reference:System.Windows.Forms.dll",
    "/reference:Microsoft.CSharp.dll",
    "/reference:$(Join-Path $LibDir 'Microsoft.Web.WebView2.Core.dll')",
    "/reference:$(Join-Path $LibDir 'Microsoft.Web.WebView2.WinForms.dll')"
) + $Sources

Write-Host "1/2 正在编译插件本体 PrenaAddin.dll..." -ForegroundColor Cyan
& $Csc @DllArgs
if ($LASTEXITCODE -ne 0) {
    throw "插件编译失败，退出码: $LASTEXITCODE"
}

Copy-Item (Join-Path $LibDir "Microsoft.Web.WebView2.Core.dll") $DistDir -Force
Copy-Item (Join-Path $LibDir "Microsoft.Web.WebView2.WinForms.dll") $DistDir -Force
Copy-Item (Join-Path $LibDir "x86\WebView2Loader.dll") (Join-Path $DistDir "x86") -Force
Copy-Item (Join-Path $LibDir "x64\WebView2Loader.dll") (Join-Path $DistDir "x64") -Force

# 2. Compile self-contained single-file GUI Installer EXE with Prena icon
$InstallerExe = Join-Path $DistDir "轻呈PPT插件安装程序.exe"
$InstallerSrc = Join-Path $InstallerDir "Program.cs"

$InstallerArgs = @(
    "/nologo",
    "/target:winexe",
    "/platform:anycpu",
    "/optimize+",
    "/win32icon:$AppIco",
    "/out:$InstallerExe",
    "/resource:$OutDll,payload_PrenaAddin.dll",
    "/resource:$LogoPng,prena-logo.png",
    "/resource:$(Join-Path $LibDir 'Microsoft.Web.WebView2.Core.dll'),payload_Microsoft.Web.WebView2.Core.dll",
    "/resource:$(Join-Path $LibDir 'Microsoft.Web.WebView2.WinForms.dll'),payload_Microsoft.Web.WebView2.WinForms.dll",
    "/resource:$(Join-Path $LibDir 'x86\WebView2Loader.dll'),payload_x86_WebView2Loader.dll",
    "/resource:$(Join-Path $LibDir 'x64\WebView2Loader.dll'),payload_x64_WebView2Loader.dll",
    "/reference:System.dll",
    "/reference:System.Drawing.dll",
    "/reference:System.Windows.Forms.dll",
    $InstallerSrc
)

Write-Host "2/2 正在打包单文件图形化安装程序 轻呈PPT插件安装程序.exe..." -ForegroundColor Cyan
& $Csc @InstallerArgs
if ($LASTEXITCODE -ne 0) {
    throw "安装程序编译失败，退出码: $LASTEXITCODE"
}

Copy-Item $InstallerExe (Join-Path $ReleasesDir "轻呈PPT插件安装程序.exe") -Force

$DllKB = [Math]::Round((Get-Item $OutDll).Length / 1KB, 1)
$ExeMB = [Math]::Round((Get-Item $InstallerExe).Length / 1MB, 2)
Write-Host "全部构建成功！" -ForegroundColor Green
Write-Host "  • 插件本体: $OutDll ($DllKB KB)" -ForegroundColor Green
Write-Host "  • 单文件安装器: $InstallerExe ($ExeMB MB)" -ForegroundColor Green
Write-Host "  • 已同步至发布目录: $(Join-Path $ReleasesDir '轻呈PPT插件安装程序.exe')" -ForegroundColor Green
