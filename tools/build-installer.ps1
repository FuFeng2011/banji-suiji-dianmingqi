[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$projectRoot = Split-Path -Parent $root
$isccCandidates = @(
  'C:\Program Files (x86)\Inno Setup 6\ISCC.exe',
  'C:\Program Files\Inno Setup 6\ISCC.exe'
)
$iscc = $isccCandidates | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
if (-not $iscc) { $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue; if ($cmd) { $iscc = $cmd.Source } }
if (-not $iscc) { Write-Error '请先安装 Inno Setup 6，再生成安装程序。'; exit 1 }

[xml]$projectXml = Get-Content -LiteralPath (Join-Path $projectRoot 'src\ClassRollCall\ClassRollCall.csproj') -Raw -Encoding UTF8
$version = [string]$projectXml.Project.PropertyGroup.InformationalVersion
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "正式版本号格式不正确：$version" }

$runtimeDir = Join-Path $projectRoot '.build-runtime'
New-Item -ItemType Directory -Force -Path $runtimeDir | Out-Null
$runtime = Join-Path $runtimeDir 'NDP48-x86-x64-AllOS-ENU.exe'
if (-not (Test-Path -LiteralPath $runtime -PathType Leaf) -or (Get-Item -LiteralPath $runtime).Length -lt 100000000) {
    Write-Output '正在下载官方 .NET Framework 4.8 离线运行库……'
    Invoke-WebRequest -UseBasicParsing -Uri 'https://go.microsoft.com/fwlink/?linkid=2088631' -OutFile $runtime -TimeoutSec 240
}
if ((Get-Item -LiteralPath $runtime).Length -lt 100000000) { throw '运行库下载不完整，安装器已取消。' }

& (Join-Path $projectRoot 'build.ps1')
if ($LASTEXITCODE -ne 0) { throw '正式版程序构建失败，安装器已取消。' }

$outputDir = Join-Path $projectRoot '.build-output'
New-Item -ItemType Directory -Force -Path $outputDir | Out-Null
$iss = Join-Path $projectRoot 'installer.iss'
& $iscc ("-DSourceRoot=" + $projectRoot) ("-DRuntimePath=" + $runtime) ("-DOutputDir=" + $outputDir) $iss
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup 6 打包失败。' }

$setupName = "班级随机点名器_" + $version + "_安装程序.exe"
$setup = Join-Path $outputDir $setupName
if (-not (Test-Path -LiteralPath $setup -PathType Leaf)) { throw "没有找到生成的安装程序：$setup" }
$desktop = [Environment]::GetFolderPath('Desktop')
$desktopSetup = Join-Path $desktop $setupName
Copy-Item -LiteralPath $setup -Destination $desktopSetup -Force
$bytes = (Get-Item -LiteralPath $desktopSetup).Length
$sizeMb = [math]::Round($bytes / 1MB, 2)
Write-Output ("安装程序：" + $desktopSetup)
Write-Output ("版本号：" + $version)
Write-Output ("体积：" + $sizeMb + " MB")
Write-Output ("SHA-256：" + (Get-FileHash -LiteralPath $desktopSetup -Algorithm SHA256).Hash)
