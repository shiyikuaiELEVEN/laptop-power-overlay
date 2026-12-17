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

$installer = Get-ChildItem (Join-Path $projectRoot 'dist') -Filter 'LaptopPowerOverlay-Setup-*.exe' |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1
if ($installer -eq $null) {
    throw '安装包编译完成，但未找到输出文件。'
}
$installer | Select-Object FullName, Length, LastWriteTime
