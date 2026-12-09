param(
    [ValidateSet("All", "Plugin", "Client", "ClientInstaller")]
    [string]$Target = "All"
)

$ErrorActionPreference = "Stop"

$RepoRoot = Split-Path $PSScriptRoot -Parent
$ReleasesDir = Join-Path $RepoRoot "releases"
New-Item -ItemType Directory -Force -Path $ReleasesDir | Out-Null

if ($Target -eq "All" -or $Target -eq "Plugin") {
    Write-Host "=== 构建「轻呈PPT插件」并同步到 releases/ ===" -ForegroundColor Cyan
    & (Join-Path $RepoRoot "plugin\addin-win\build.ps1")
}

if ($Target -eq "All" -or $Target -eq "Client") {
    Write-Host "=== 构建「轻呈客户端」并同步到 releases/ ===" -ForegroundColor Cyan
    Stop-Process -Name "prena-client" -Force -ErrorAction SilentlyContinue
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
    Stop-Process -Name "prena-client" -Force -ErrorAction SilentlyContinue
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
