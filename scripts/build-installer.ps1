$ErrorActionPreference = 'Stop'

$projectRoot = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $projectRoot '.tools\inno\ISCC.exe'
$source = Join-Path $projectRoot 'installer\LaptopPowerOverlay.iss'
$portableExecutable = Join-Path $projectRoot 'dist\LaptopPowerOverlay\LaptopPowerOverlay.exe'

if (-not (Test-Path $compiler)) {
    throw '未找到 Inno Setup 编译器。请先将 Inno Setup 安装到 .tools\inno。'
}
if (-not (Test-Path $portableExecutable)) {
    throw '缺少程序发布文件。请先执行 build.ps1 并生成 dist\LaptopPowerOverlay。'
}

& $compiler $source
if ($LASTEXITCODE -ne 0) {
    throw "安装包编译失败，退出码：$LASTEXITCODE"
}

$installer = Join-Path $projectRoot 'dist\LaptopPowerOverlay-Setup-1.0.0.exe'
Get-Item -LiteralPath $installer | Select-Object FullName, Length, LastWriteTime
