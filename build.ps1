# 构建脚本：发布 WPF 应用并用 Inno Setup 生成安装向导
# 用法：在项目根目录执行  .\build.ps1
# 需要：dotnet SDK 9 + Inno Setup 6 (ISCC)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$proj = Join-Path $root 'InspirationManager\InspirationManager.csproj'
$publish = Join-Path $root 'publish'

# 1. 发布自包含单文件 exe（不依赖目标机器安装 .NET 运行时）
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
dotnet publish $proj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true -o $publish

# 2. 编译安装向导
$iscc = $null
$candidates = @(
    (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
    (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe'),
    (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe')
)
foreach ($c in $candidates) { if (Test-Path $c) { $iscc = $c; break } }
if (-not $iscc) {
    Write-Host '未找到 Inno Setup 6 (ISCC.exe)。请先用 winget install JRSoftware.InnoSetup 安装。'
    Write-Host "应用已发布到：$publish"
    exit 1
}
& $iscc (Join-Path $root 'installer\installer.iss')
Write-Host "完成！安装包位于：$(Join-Path $root 'dist')"
