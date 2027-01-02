#requires -Version 7.0
[CmdletBinding()]
param(
    [switch]$NoRestore,
    [switch]$BuildOnly,
    [string]$DotNetPath = 'dotnet'
)

$ErrorActionPreference = 'Stop'
$dotnet = (Get-Command $DotNetPath -CommandType Application -TotalCount 1 -ErrorAction Stop).Source
$project = Join-Path $PSScriptRoot 'src/FanTemp/FanTemp.csproj'
$props = [xml](Get-Content -LiteralPath (Join-Path $PSScriptRoot 'src/Directory.Build.props') -Raw)
$version = $props.Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw '版本号应为主版本号.次版本号.修订号。' }
$name = "FanTemp-V$version"
$languageFiles = @('de', 'en', 'es', 'fr', 'ja', 'ko', 'ru', 'zh-tw', 'zh') | ForEach-Object { "resources/lang/$_.json" }

$fpsFiles = @('resources/PresentMon/PresentMon.exe', 'resources/PresentMon/LICENSE.txt', 'resources/PresentMon/THIRD_PARTY.txt')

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

# BuildOnly 在独立构建目录中生成可直接运行的 EXE。
$oldHome = $env:DOTNET_CLI_HOME
$oldPackages = $env:NUGET_PACKAGES
Push-Location -LiteralPath $PSScriptRoot
try {
    $env:DOTNET_CLI_HOME = Join-Path $PSScriptRoot '.tools/home'
    $env:NUGET_PACKAGES = Join-Path $PSScriptRoot '.tools/packages'
    $sdk = & $dotnet --version | Select-Object -Last 1
    if ($LASTEXITCODE -ne 0 -or [int]($sdk.Split('.')[0]) -lt 10) { throw '需要 .NET SDK 10 或更高版本。' }
    # 保留先前构建的目录，避免覆盖正在运行的程序。
    $outputBase = Join-Path $PSScriptRoot "dist/$name-Portable-win-x64-net10"
    $output = $outputBase
    while (Test-Path -LiteralPath $output) {
        $output = $outputBase + '-' + (Get-Date -Format 'yyyyMMdd-HHmmssfff')
    }
    New-Item -ItemType Directory -Path $output | Out-Null
    $artifacts = Join-Path $PSScriptRoot 'artifacts/net10-portable'
    [void][IO.Directory]::CreateDirectory($artifacts)
    $manifest = Join-Path $artifacts 'inputs.json'
    $options = @('publish', $project, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
                 '--artifacts-path', $artifacts, '-o', $output, '-p:PublishSingleFile=true',
                 '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:PublishTrimmed=false',
                 '-getItem:FilesToBundle', "-getResultOutputFile:$manifest")
    if ($NoRestore) { $options += '--no-restore' }
    & $dotnet @options
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish 失败，退出码 $LASTEXITCODE" }

    $exe = Join-Path $output 'FanTemp.exe'
    if (!(Test-Path -LiteralPath $exe -PathType Leaf) -or @(Get-ChildItem -LiteralPath $output -Force).Count -ne 1) {
        throw '单文件构建产物不符'
    }
    # 单文件 EXE 是原生宿主。按 SDK 实际打包清单检查托管程序集和 Windows x64 运行库。
    $bundle = @{}
    foreach ($item in (Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json).Items.FilesToBundle) {
        $bundle[$item.RelativePath] = $item.FullPath
    }
    foreach ($file in 'FanTemp.dll', 'FanTemp.FanControl.dll', 'System.Private.CoreLib.dll', 'System.Windows.Forms.dll',
                      'System.Text.Json.dll', 'System.Resources.Extensions.dll', 'LibreHardwareMonitorLib.dll') {
        if (!$bundle.ContainsKey($file)) { throw "单文件缺少 $file" }
    }
    $runtime = (Get-Content -LiteralPath $bundle['FanTemp.runtimeconfig.json'] -Raw | ConvertFrom-Json).runtimeOptions
    if ($runtime.tfm -ne 'net10.0' -or 'Microsoft.WindowsDesktop.App' -notin $runtime.includedFrameworks.name) {
        throw 'Windows Desktop .NET 10 运行库未随程序打包'
    }
    $assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($bundle['FanTemp.dll']))
    $app = Join-Path $PSScriptRoot 'src/FanTemp'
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
    $lhm = Join-Path $env:NUGET_PACKAGES 'librehardwaremonitorlib/0.9.7-pre686/runtimes/win-x64/lib/net10.0/LibreHardwareMonitorLib.dll'
    if ((Get-FileHash -LiteralPath $lhm).Hash -ne (Get-FileHash -LiteralPath $bundle['LibreHardwareMonitorLib.dll']).Hash) {
        throw '硬件库与 Windows x64 .NET 10 运行库不符'
    }

    $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
    if ($info.ProductName -ne 'FanTemp' -or $info.ProductVersion -ne "V$version" -or $info.FileVersion -ne "$version.0") {
        throw '程序版本与发布包不一致 FanTemp.exe'
    }
    Write-Output $exe
}
finally {
    Pop-Location
    $env:DOTNET_CLI_HOME = $oldHome
    $env:NUGET_PACKAGES = $oldPackages
}

if ($BuildOnly) { return }

$release = Join-Path $PSScriptRoot '发布'
[void][IO.Directory]::CreateDirectory($release)
$portableExe = Join-Path $release 'FanTemp.exe'
$sourceZip = Join-Path $release "$name-Source.zip"

# 源码包只收录构建与测试输入，避免夹带参考仓库、个人配置、SDK 或编译结果。
$sourceEntries = @(
    'FanTemp.sln', 'src/Directory.Build.props', 'build-portable.ps1', '.gitignore',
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

# 只替换已识别的程序和对应源码，其他文件保持原样。
function Get-FanTempReleaseFiles {
    if (!(Test-Path -LiteralPath $portableExe -PathType Leaf)) { return }
    $app = Get-Item -LiteralPath $portableExe
    if ($app.Attributes -band [IO.FileAttributes]::ReparsePoint -or
        $app.VersionInfo.ProductName -ne 'FanTemp' -or $app.VersionInfo.ProductVersion -notmatch '^V\d+\.\d+\.\d+$') {
        throw "无法识别程序，停止替换 $app"
    }
    $product = "FanTemp-$($app.VersionInfo.ProductVersion)"
    $source = Get-Item -LiteralPath (Join-Path $release "$product-Source.zip")
    if ($source.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "源码包是链接，停止替换 $source" }
    $zip = [IO.Compression.ZipFile]::OpenRead($source.FullName)
    try {
        if (!$zip.GetEntry("$product-Source/src/FanTemp/FanTemp.csproj")) { throw "无法识别源码包 $source" }
    }
    finally { $zip.Dispose() }
    $app, $source
}

$staging = Join-Path $PSScriptRoot 'dist'
$pending = [ordered]@{}
foreach ($target in $portableExe, $sourceZip) {
    $pending[$target] = Join-Path $staging ([IO.Path]::GetRandomFileName())
}
try {
    [IO.File]::Copy($exe, $pending[$portableExe])
    if ((Get-FileHash -LiteralPath $exe).Hash -ne (Get-FileHash -LiteralPath $pending[$portableExe]).Hash) {
        throw 'FanTemp.exe 校验不一致'
    }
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
    } else { "$($pending[$portableExe]).bak" }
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
