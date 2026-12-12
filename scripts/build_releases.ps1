param(
    [ValidateSet("All", "Ui", "Plugin", "Client", "ClientInstaller")]
    [string]$Target = "All"
)

$ErrorActionPreference = "Stop"

$RepoRoot = Split-Path $PSScriptRoot -Parent
$ReleasesDir = Join-Path $RepoRoot "releases"
New-Item -ItemType Directory -Force -Path $ReleasesDir | Out-Null

# 0. Build unified studio-ui single-file frontend whenever needed
if ($Target -eq "All" -or $Target -eq "Ui" -or $Target -eq "Plugin" -or $Target -eq "Client" -or $Target -eq "ClientInstaller") {
    Write-Host "=== 构建统一前端「studio-ui」单文件产物 ===" -ForegroundColor Cyan
    Push-Location (Join-Path $RepoRoot "studio-ui")
    try {
        npm run build
        if ($LASTEXITCODE -ne 0) { throw "studio-ui 构建失败" }
    } finally {
        Pop-Location
    }
}

if ($Target -eq "All" -or $Target -eq "Plugin") {
    Write-Host "=== 构建「轻呈PPT插件」并同步到 releases/ ===" -ForegroundColor Cyan
    Stop-Process -Name "轻呈PPT插件安装程序" -Force -ErrorAction SilentlyContinue
    & (Join-Path $RepoRoot "plugin\addin-win\build.ps1")
}

if ($Target -eq "All" -or $Target -eq "Client") {
    Write-Host "=== 构建「轻呈客户端」并同步到 releases/ ===" -ForegroundColor Cyan
    Stop-Process -Name "prena-client","轻呈客户端" -Force -ErrorAction SilentlyContinue
    Push-Location (Join-Path $RepoRoot "client")
    try {
        npx tauri build --no-bundle
        if ($LASTEXITCODE -ne 0) { throw "轻呈客户端编译失败" }
    } finally {
        Pop-Location
    }
    $PortableSrc = Join-Path $RepoRoot "client\src-tauri\target\release\prena-client.exe"
    Copy-Item $PortableSrc (Join-Path $ReleasesDir "轻呈客户端.exe") -Force
}

if ($Target -eq "ClientInstaller") {
    Write-Host "=== 构建「轻呈客户端」安装包并同步到 releases/ ===" -ForegroundColor Cyan
    Stop-Process -Name "prena-client","轻呈客户端" -Force -ErrorAction SilentlyContinue
    Push-Location (Join-Path $RepoRoot "client")
    try {
        npx tauri build
        if ($LASTEXITCODE -ne 0) { throw "轻呈客户端安装包构建失败" }
    } finally {
        Pop-Location
    }
    $PortableSrc = Join-Path $RepoRoot "client\src-tauri\target\release\prena-client.exe"
    if (Test-Path $PortableSrc) {
        Copy-Item $PortableSrc (Join-Path $ReleasesDir "轻呈客户端.exe") -Force
    }
    $NsisDir = Join-Path $RepoRoot "client\src-tauri\target\release\bundle\nsis"
    if (Test-Path $NsisDir) {
        Get-ChildItem $NsisDir -Filter "*.exe" | ForEach-Object {
            Copy-Item $_.FullName (Join-Path $ReleasesDir "轻呈客户端安装程序.exe") -Force
        }
    }
    $MsiDir = Join-Path $RepoRoot "client\src-tauri\target\release\bundle\msi"
    if (Test-Path $MsiDir) {
        Get-ChildItem $MsiDir -Filter "*.msi" | ForEach-Object {
            Copy-Item $_.FullName (Join-Path $ReleasesDir "轻呈客户端安装程序.msi") -Force
        }
    }
}

Write-Host ""
Write-Host "releases/ 当前发行产物：" -ForegroundColor Green
Get-ChildItem $ReleasesDir | Select-Object Name, @{N="Size(MB)";E={[Math]::Round($_.Length/1MB, 2)}}, LastWriteTime | Format-Table -AutoSize
