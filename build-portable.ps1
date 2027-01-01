#requires -Version 7.0
[CmdletBinding()]
param(
    [switch]$NoRestore,
    [switch]$BuildOnly
)

$ErrorActionPreference = 'Stop'
$dotnet = (Get-Command dotnet -CommandType Application -TotalCount 1 -ErrorAction Stop).Source
$project = Join-Path $PSScriptRoot 'src/FanTemp/FanTemp.csproj'
$props = [xml](Get-Content -LiteralPath (Join-Path $PSScriptRoot 'src/Directory.Build.props') -Raw)
$version = $props.Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw '版本号应为主版本号.次版本号.修订号。' }
$name = "FanTemp-V$version"
$languageFiles = @('de', 'en', 'es', 'fr', 'ja', 'ko', 'ru', 'zh-tw', 'zh') | ForEach-Object { "resources/lang/$_.json" }

$fpsFiles = @('resources/PresentMon/PresentMon.exe', 'resources/PresentMon/LICENSE.txt', 'resources/PresentMon/THIRD_PARTY.txt')
$required = @('FanTemp.exe')

# 单文件发布必须包含真实运行库、全部内置模板和离线说明。检查嵌入字节，不运行程序。
function Test-FanTempResource($assembly, [string]$resource, [string]$source) {
    $stream = $assembly.GetManifestResourceStream($resource)
    if (!$stream) { throw "缺少内嵌资源 $resource" }
    try {
        if ((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash -LiteralPath $source).Hash) {
            throw "内嵌资源与源文件不一致 $resource"
        }
    }
    finally { $stream.Dispose() }
}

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
    $exe = Join-Path $output 'FanTemp.exe'
    [IO.File]::Copy((Join-Path $build 'FanTemp.exe'), $exe)
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe))
    $app = Join-Path $PSScriptRoot 'src/FanTemp'
    Test-FanTempResource $assembly 'FanTemp.App.config' (Join-Path $app 'App.config')
    foreach ($doc in 'LICENSE', 'THIRD-PARTY-NOTICES.md', 'PORTABLE.md') {
        Test-FanTempResource $assembly "FanTemp.docs.$doc" (Join-Path $PSScriptRoot $doc)
    }
    foreach ($doc in 'LICENSE.txt', 'THIRD_PARTY.txt') {
        Test-FanTempResource $assembly "FanTemp.docs.PresentMon.$doc" (Join-Path $app "resources/PresentMon/$doc")
    }
    $presentMon = Join-Path $app $fpsFiles[0]
    if ((Get-FileHash -LiteralPath $presentMon).Hash -ne '809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A') {
        throw 'PresentMon 2.6.1 x64 SHA-256 校验失败'
    }
    Test-FanTempResource $assembly 'FanTemp.PresentMon.exe' $presentMon
    foreach ($group in 'lang', 'themes', 'plugins') {
        $templates = @(Get-ChildItem -LiteralPath (Join-Path $app "resources/$group") -File -Filter '*.json')
        if (!$templates.Count) { throw "缺少资源 $group" }
        if ($group -eq 'themes' -and 'DarkFlat_Classic.json' -cnotin $templates.Name) { throw '缺少默认主题' }
        if ($group -eq 'lang' -and (Compare-Object $languageFiles @($templates | ForEach-Object { "resources/lang/$($_.Name)" }))) {
            throw '语言清单不一致'
        }
        foreach ($file in $templates) {
            Test-FanTempResource $assembly "FanTemp.$group.$($file.Name)" $file.FullName
        }
    }
    $lhm = Join-Path $env:NUGET_PACKAGES 'librehardwaremonitorlib/0.9.7-pre686/runtimes/win-x64/lib/net472/LibreHardwareMonitorLib.dll'
    Test-FanTempResource $assembly 'FanTemp.lib.LibreHardwareMonitorLib.dll' $lhm
    foreach ($library in 'FanTemp.FanControl', 'System.Text.Json', 'System.Resources.Extensions') {
        Test-FanTempResource $assembly "FanTemp.lib.$library.dll" (Join-Path $build "$library.dll")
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
