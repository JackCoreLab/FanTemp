#requires -Version 7.0
[CmdletBinding()]
param(
    [switch]$NoRestore,
    [switch]$BuildOnly
)

$ErrorActionPreference = 'Stop'
$dotnet = (Get-Command dotnet -CommandType Application -TotalCount 1 -ErrorAction Stop).Source
$project = Join-Path $PSScriptRoot 'src/FanTemp/FanTemp.csproj'
$guide = Join-Path $PSScriptRoot 'PORTABLE.md'
$guideName = '使用说明(必读) - README.txt'
if (-not (Test-Path -LiteralPath $guide -PathType Leaf)) { throw "缺少 $guide" }

$props = [xml](Get-Content -LiteralPath (Join-Path $PSScriptRoot 'src/Directory.Build.props') -Raw)
$version = $props.Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw '版本号应为主版本号.次版本号.修订号。' }
$name = "FanTemp-V$version"
$languageFiles = @('de', 'en', 'es', 'fr', 'ja', 'ko', 'ru', 'zh-tw', 'zh') | ForEach-Object { "resources/lang/$_.json" }

# 同一份中英文说明供源码和便携版使用。TXT 可以直接用记事本打开。
$instructions = (Get-Content -LiteralPath $guide -Raw -Encoding utf8) -replace '(?m)^#{1,3} ', ''
$instructions = $instructions.Replace('**', '').Replace('`', '')

# 依赖由 FanTemp.exe.config 指向 resources/lib。只复制明确列出的文件。
$libraries = @(
    'FanTemp.FanControl', 'LibreHardwareMonitorLib', 'HidSharp', 'BlackSharp.Core', 'RAMSPDToolkit-NDD',
    'DiskInfoToolkit', 'de-DE/DiskInfoToolkit.resources', 'es-ES/DiskInfoToolkit.resources',
    'Microsoft.Bcl.AsyncInterfaces', 'Microsoft.Bcl.HashCode', 'System.Buffers', 'System.CodeDom',
    'System.Collections.Immutable', 'System.Formats.Nrbf', 'System.IO.Pipelines', 'System.Memory',
    'System.Numerics.Vectors', 'System.Reflection.Metadata', 'System.Resources.Extensions',
    'System.Runtime.CompilerServices.Unsafe', 'System.Security.AccessControl', 'System.Security.Principal.Windows',
    'System.Text.Encodings.Web', 'System.Text.Json', 'System.Threading.AccessControl', 'System.Threading.Tasks.Extensions'
) | ForEach-Object { "resources/lib/$_.dll" }
$fpsFiles = @('resources/PresentMon/PresentMon.exe', 'resources/PresentMon/LICENSE.txt', 'resources/PresentMon/THIRD_PARTY.txt')
$required = @(
    'FanTemp.exe', 'FanTemp.exe.config',
    'resources/licenses/LICENSE', 'resources/licenses/THIRD-PARTY-NOTICES.md'
) + $languageFiles + $fpsFiles + $libraries
foreach ($group in 'themes', 'plugins') {
    $folder = Join-Path $PSScriptRoot "src/FanTemp/resources/$group"
    $templates = @(Get-ChildItem -LiteralPath $folder -File -Filter '*.json')
    if (!$templates.Count) { throw "缺少资源 $folder" }
    $required += $templates | ForEach-Object { "resources/$group/$($_.Name)" }
}
if ('resources/themes/DarkFlat_Classic.json' -notin $required) { throw '缺少默认主题' }

# 便携版使用 Windows 上的 .NET Framework。BuildOnly 只生成解压目录。
$oldHome = $env:DOTNET_CLI_HOME
$oldPackages = $env:NUGET_PACKAGES
Push-Location -LiteralPath $PSScriptRoot
try {
    $env:DOTNET_CLI_HOME = Join-Path $PSScriptRoot '.tools/home'
    $env:NUGET_PACKAGES = Join-Path $PSScriptRoot '.tools/packages'
    $sdk = & $dotnet --version | Select-Object -Last 1
    if ($LASTEXITCODE -ne 0 -or [int]($sdk.Split('.')[0]) -lt 8) { throw '需要 .NET SDK 8 或更高版本。' }
    # 便携目录可能含用户配置，重复构建时只给该目录加后缀。
    $outputBase = Join-Path $PSScriptRoot "dist/$name-Portable-win-x64"
    $output = $outputBase
    while (Test-Path -LiteralPath $output) {
        $output = $outputBase + '-' + (Get-Date -Format 'yyyyMMdd-HHmmssfff')
    }
    New-Item -ItemType Directory -Path $output | Out-Null
    $options = @('build', $project, '-c', 'Release')
    if ($NoRestore) { $options += '--no-restore' }
    & $dotnet @options
    if ($LASTEXITCODE -ne 0) { throw "dotnet build 失败，退出码 $LASTEXITCODE" }

    $build = Join-Path $PSScriptRoot 'src/FanTemp/bin/Release/net48'
    foreach ($relative in $required) {
        $source = Join-Path $build ($relative -replace '^resources/lib/', '')
        $target = Join-Path $output $relative
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
        [IO.File]::Copy($source, $target)
    }
    $lhm = Join-Path $env:NUGET_PACKAGES 'librehardwaremonitorlib/0.9.7-pre686/runtimes/win-x64/lib/net472/LibreHardwareMonitorLib.dll'
    if ((Get-FileHash -LiteralPath (Join-Path $output 'resources/lib/LibreHardwareMonitorLib.dll')).Hash -ne
        (Get-FileHash -LiteralPath $lhm).Hash) { throw '硬件库与 Windows x64 运行版本不一致。' }
    [IO.File]::WriteAllText((Join-Path $output $guideName), $instructions, [Text.UTF8Encoding]::new($false))
    $required += $guideName

    if ((Get-FileHash -LiteralPath (Join-Path $output $fpsFiles[0])).Hash -ne '809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A') {
        throw 'PresentMon 2.6.1 x64 SHA-256 校验失败'
    }
    foreach ($relative in $required) {
        $path = Join-Path $output $relative
        if (-not (Test-Path -LiteralPath $path -PathType Leaf) -or (Get-Item -LiteralPath $path).Length -eq 0) {
            throw "发布文件缺失或为空 $relative"
        }
    }
    $files = Get-ChildItem -LiteralPath $output -Recurse -File -Force | Sort-Object FullName
    foreach ($file in $files) {
        $relative = [IO.Path]::GetRelativePath($output, $file.FullName).Replace('\', '/')
        if ($file.Name -like 'settings.json*' -or $file.Name -like '*History.json' -or
            $file.Name -like 'LiteMonitor.Updater.*' -or $file.Name -like 'PawnIO_setup.*') {
            throw "发现用户数据或外部安装程序，停止打包 $relative"
        }
        if ($relative -cnotin $required) {
            throw "发现意外文件，停止打包 $relative"
        }
    }

    $info = [Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $output 'FanTemp.exe'))
    if ($info.ProductName -ne 'FanTemp' -or $info.ProductVersion -ne "V$version" -or $info.FileVersion -ne "$version.0") {
        throw '程序版本与发布包不一致 FanTemp.exe'
    }
    Write-Output (Join-Path $output 'FanTemp.exe')
}
finally {
    Pop-Location
    $env:DOTNET_CLI_HOME = $oldHome
    $env:NUGET_PACKAGES = $oldPackages
}

if ($BuildOnly) { return }

$release = Join-Path $PSScriptRoot '发布'
[void][IO.Directory]::CreateDirectory($release)
$portableZip = Join-Path $release "$name-Portable-win-x64.zip"
$sourceZip = Join-Path $release "$name-Source.zip"

# 源码包只收录构建与测试输入，避免夹带参考仓库、个人配置、SDK 或编译结果。
$sourceEntries = @(
    'FanTemp.sln', 'src/Directory.Build.props', 'src/FanTemp/App.config', 'build-portable.ps1', '.gitignore',
    'README.md', 'README.zh-CN.md', 'DEVELOPMENT.md', 'PORTABLE.md', 'LICENSE', 'THIRD-PARTY-NOTICES.md',
    'docs/images/panel-zh.png', 'docs/images/fans-zh.png', 'docs/images/curve-zh.png',
    'docs/images/panel-en.png', 'docs/images/fans-en.png', 'docs/images/curve-en.png'
)
$sourceEntries += ($languageFiles + $fpsFiles) | ForEach-Object { "src/FanTemp/$_" }
$sourceEntries += foreach ($file in (Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src'), (Join-Path $PSScriptRoot 'tests') -Recurse -File | Sort-Object FullName)) {
    $relative = [IO.Path]::GetRelativePath($PSScriptRoot, $file.FullName).Replace('\', '/')
    if ($relative -match '/(bin|obj|\.vs|\.git)/') { continue }
    if ($relative -match '\.(cs|csproj|resx|manifest)$' -or
        $relative -match '^src/FanTemp/resources/(assets/[^/]+\.(ico|png)|(plugins|themes)/[^/]+\.json)$') {
        $relative
    }
}

function New-FanTempArchive([string]$zipPath, [string]$base, [string]$prefix, [string[]]$paths) {
    $zip = [IO.Compression.ZipFile]::Open($zipPath, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($path in $paths) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $zip, (Join-Path $base $path), "$prefix/$path",
                [IO.Compression.CompressionLevel]::Optimal) | Out-Null
        }
    }
    finally { $zip.Dispose() }

    $check = [IO.Compression.ZipFile]::OpenRead($zipPath)
    try {
        if ($check.Entries.Count -ne $paths.Count) { throw "压缩包文件数量不符 $zipPath" }
        foreach ($path in $paths) {
            $entry = $check.GetEntry("$prefix/$path")
            if ($null -eq $entry -or $entry.Length -ne [IO.FileInfo]::new((Join-Path $base $path)).Length) {
                throw "压缩包文件缺失或大小不符 $path"
            }
        }
    }
    finally { $check.Dispose() }
}

# 只归档同时具有程序包和源码包的完整版本。
function Get-FanTempReleaseFiles {
    foreach ($app in Get-ChildItem -LiteralPath $release -File) {
        if ($app.Name -notmatch '^(FanTemp-V\d+\.\d+\.\d+)-Portable-win-x64\.zip$') { continue }
        $product = $Matches[1]
        $source = Join-Path $release "$product-Source.zip"
        if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { continue }
        $files = @($app, (Get-Item -LiteralPath $source))
        foreach ($file in $files) {
            if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "发布包是链接，停止替换 $file" }
            $entry = if ($file.FullName -eq $source) { "$product-Source/src/FanTemp/FanTemp.csproj" } else { 'FanTemp/FanTemp.exe' }
            $zip = [IO.Compression.ZipFile]::OpenRead($file.FullName)
            try { if (!$zip.GetEntry($entry)) { throw "无法识别发布包，停止替换 $file" } }
            finally { $zip.Dispose() }
        }
        $files
    }
}

$staging = Join-Path $PSScriptRoot 'dist'
$pending = [ordered]@{}
foreach ($target in $portableZip, $sourceZip) {
    $pending[$target] = Join-Path $staging ([IO.Path]::GetRandomFileName())
}
try {
    New-FanTempArchive $pending[$portableZip] $output 'FanTemp' $required
    New-FanTempArchive $pending[$sourceZip] $PSScriptRoot "$name-Source" $sourceEntries
    if ((Get-Item -LiteralPath $release).Attributes -band [IO.FileAttributes]::ReparsePoint) {
        throw '发布目录是链接，停止替换。'
    }
    $previous = @(Get-FanTempReleaseFiles)
    foreach ($target in $pending.Keys) {
        if ((Test-Path -LiteralPath $target) -and $target -notin $previous.FullName) {
            throw "目标不是本项目的完整发布包，已保留原文件 $target"
        }
    }

    # 跨版本归档旧包，同版本重打包只暂存到新包就位。
    $migrate = @($previous | Where-Object { !$pending.Contains($_.FullName) }).Count -gt 0
    $backup = if ($migrate) {
        Join-Path $PSScriptRoot ('.tools/release-history-' + (Get-Date -Format 'yyyyMMdd-HHmmssfff'))
    } else { "$($pending[$portableZip]).bak" }
    if ($previous.Count) { New-Item -ItemType Directory -Path $backup | Out-Null }
    $saved = @()
    $installed = @()
    try {
        foreach ($file in $previous) {
            [IO.File]::Move($file.FullName, (Join-Path $backup $file.Name))
            $saved += $file
        }
        foreach ($target in $pending.Keys) {
            [IO.File]::Move($pending[$target], $target)
            $installed += $target
        }
    }
    catch {
        foreach ($target in $installed) { [IO.File]::Move($target, $pending[$target]) }
        foreach ($file in $saved) { [IO.File]::Move((Join-Path $backup $file.Name), $file.FullName) }
        if ($previous.Count) { [IO.Directory]::Delete($backup) }
        throw
    }
    if ($migrate) { Write-Output "历史发布包已归档到 $backup" }
    elseif ($saved.Count) {
        foreach ($file in $saved) { [IO.File]::Delete((Join-Path $backup $file.Name)) }
        [IO.Directory]::Delete($backup)
    }
}
finally {
    foreach ($temp in $pending.Values) { [IO.File]::Delete($temp) }
}

Write-Output $pending.Keys
