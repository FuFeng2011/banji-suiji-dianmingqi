[CmdletBinding()]
param([string]$DotnetPath)

$ErrorActionPreference = 'Stop'
$projectRoot = $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($DotnetPath)) {
    $local = Join-Path $projectRoot '.tools\dotnet\dotnet.exe'
    $candidates = @($local)
    if ($env:DOTNET_ROOT) { $candidates += Join-Path $env:DOTNET_ROOT 'dotnet.exe' }
    $candidates += @('C:\Program Files\dotnet\dotnet.exe', (Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'))
    $dotnet = $candidates | Where-Object { $_ -and (Test-Path -LiteralPath $_ -PathType Leaf) } | Select-Object -First 1
    if (-not $dotnet) { $cmd = Get-Command dotnet -ErrorAction SilentlyContinue; if ($cmd) { $dotnet = $cmd.Source } }
} else {
    $dotnet = $DotnetPath
}
if (-not $dotnet -or -not (Test-Path -LiteralPath $dotnet -PathType Leaf)) { Write-Error '找不到 .NET SDK。请安装 .NET SDK 8 或更高版本，或用 -DotnetPath 指定 dotnet.exe。'; exit 1 }

try {
    $projectPath = Join-Path $projectRoot 'src\ClassRollCall\ClassRollCall.csproj'
    [xml]$projectXml = Get-Content -LiteralPath $projectPath -Raw -Encoding UTF8
    $version = [string]$projectXml.Project.PropertyGroup.InformationalVersion
    if ($version -notmatch '^\d+\.\d+\.\d+(?:-Beta \d{2})?$') { throw "版本号格式不正确：$version" }
    $isBeta = $version -match '-Beta \d{2}$'

    $env:DOTNET_ROOT = Split-Path -Parent $dotnet
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_NOLOGO = '1'
    & $dotnet build $projectPath -c Release --nologo -v:minimal
    if ($LASTEXITCODE -ne 0) { throw '程序编译失败。' }

    $built = Join-Path $projectRoot 'src\ClassRollCall\bin\Release\net48'
    $publishDir = Join-Path $projectRoot "dist\$version"
    New-Item -ItemType Directory -Path $publishDir -Force | Out-Null
    $runtimeFiles = @('ClassRollCall.exe', 'ClassRollCall.exe.config', 'HandyControl.dll')
    foreach ($name in $runtimeFiles) {
        $source = Join-Path $built $name
        if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw "缺少构建文件：$name" }
        Copy-Item -LiteralPath $source -Destination (Join-Path $publishDir $name) -Force
        $sourceHash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
        $deployedHash = (Get-FileHash -LiteralPath (Join-Path $publishDir $name) -Algorithm SHA256).Hash
        if ($sourceHash -ne $deployedHash) { throw "输出文件核验失败：$name" }
    }

    $sizeMb = [math]::Round(((Get-ChildItem -LiteralPath $publishDir -File | Measure-Object Length -Sum).Sum / 1MB), 2)
    Write-Output ("版本：" + $version)
    Write-Output ("输出目录：" + $publishDir)
    Write-Output ("程序文件总大小：" + $sizeMb + " MB")
    if ($isBeta) { Write-Output '这是开发测试版，不是最终安装包。' } else { Write-Output '正式版程序文件已准备，可运行 tools\build-installer.ps1 生成安装器。' }
} catch { Write-Error $_.Exception.Message; exit 1 }
