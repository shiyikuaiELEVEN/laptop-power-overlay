$ErrorActionPreference = 'Stop'

$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$vswhere = 'C:\Program Files (x86)\Microsoft Visual Studio\Installer\vswhere.exe'
if (-not (Test-Path $vswhere)) {
    throw '未找到 Visual Studio Installer (vswhere.exe)。请安装 Visual Studio 2022 或 Build Tools。'
}

$visualStudio = & $vswhere -latest -products * -property installationPath |
    Select-Object -First 1
if ($visualStudio -eq $null) {
    throw '未找到可用的 Visual Studio 2022 安装。'
}

$compiler = Join-Path $visualStudio 'MSBuild\Current\Bin\Roslyn\csc.exe'
if (-not (Test-Path $compiler)) {
    throw "未找到 Roslyn 编译器：$compiler"
}

$packageRoot = Join-Path $projectRoot '.tools\nuget-packages'
if (-not (Test-Path $packageRoot)) {
    throw '缺少传感器库。请先执行 README 中的恢复依赖命令。'
}

$buildDirectory = Join-Path $projectRoot 'build'
New-Item -ItemType Directory -Force -Path $buildDirectory | Out-Null

$frameworkRoot = 'C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.7.1'
$sensorLibrary = Join-Path $packageRoot 'LibreHardwareMonitorLib.0.9.6\runtimes\win-x64\lib\net472\LibreHardwareMonitorLib.dll'
$managementLibrary = Join-Path $packageRoot 'System.Management.10.0.2\lib\netstandard2.0\System.Management.dll'
$sourceRoot = Join-Path $projectRoot 'src\LaptopPowerOverlay'
$sharedSourceRoot = Join-Path $projectRoot 'src\Shared'
$serviceSourceRoot = Join-Path $projectRoot 'src\SensorService'
$iconPath = Join-Path $projectRoot 'assets\app.ico'
& (Join-Path $projectRoot 'scripts\generate-icon.ps1') -OutputPath $iconPath
$sharedSources = @(
    'HardwareSensorSnapshot.cs',
    'SensorSnapshotFile.cs'
) | ForEach-Object { Join-Path $sharedSourceRoot $_ }
$sources = @(
    'AssemblyInfo.cs',
    'Program.cs',
    'PowerSnapshot.cs',
    'SettingsStore.cs',
    'NativeMethods.cs',
    'PowerMonitor.cs',
    'OverlayWindow.cs',
    'MetricCatalog.cs',
    'CustomizeWindow.cs'
) | ForEach-Object { Join-Path $sourceRoot $_ }
$sources += $sharedSources

$compilerArguments = @(
    '/nologo',
    '/langversion:latest',
    '/nullable:enable',
    '/nostdlib+',
    '/target:winexe',
    ('/win32icon:' + $iconPath),
    ('/out:' + (Join-Path $buildDirectory 'LaptopPowerOverlay.exe')),
    ('/r:' + (Join-Path $frameworkRoot 'mscorlib.dll')),
    ('/r:' + (Join-Path $frameworkRoot 'System.dll')),
    ('/r:' + (Join-Path $frameworkRoot 'System.Core.dll')),
    ('/r:' + (Join-Path $frameworkRoot 'System.Runtime.Serialization.dll')),
    ('/r:' + (Join-Path $frameworkRoot 'System.Xaml.dll')),
    ('/r:' + (Join-Path $frameworkRoot 'System.Drawing.dll')),
    ('/r:' + (Join-Path $frameworkRoot 'System.Windows.Forms.dll')),
    ('/r:' + (Join-Path $frameworkRoot 'PresentationCore.dll')),
    ('/r:' + (Join-Path $frameworkRoot 'PresentationFramework.dll')),
    ('/r:' + (Join-Path $frameworkRoot 'WindowsBase.dll')),
    ('/r:' + $sensorLibrary)
) + $sources

& $compiler @compilerArguments
if ($LASTEXITCODE -ne 0) {
    throw "主程序编译失败，退出码：$LASTEXITCODE"
}

$serviceSources = @(
    'AssemblyInfo.cs',
    'Program.cs',
    'SensorSampler.cs',
    'SensorWindowsService.cs',
    'ServiceLog.cs'
) | ForEach-Object { Join-Path $serviceSourceRoot $_ }
$serviceSources += $sharedSources

$serviceCompilerArguments = @(
    '/nologo',
    '/langversion:latest',
    '/nullable:enable',
    '/nostdlib+',
    '/target:winexe',
    ('/win32icon:' + $iconPath),
    ('/out:' + (Join-Path $buildDirectory 'LaptopPowerOverlay.SensorService.exe')),
    ('/r:' + (Join-Path $frameworkRoot 'mscorlib.dll')),
    ('/r:' + (Join-Path $frameworkRoot 'System.dll')),
    ('/r:' + (Join-Path $frameworkRoot 'System.Core.dll')),
    ('/r:' + (Join-Path $frameworkRoot 'System.Runtime.Serialization.dll')),
    ('/r:' + (Join-Path $frameworkRoot 'System.ServiceProcess.dll')),
    ('/r:' + (Join-Path $frameworkRoot 'Facades\netstandard.dll')),
    ('/r:' + $managementLibrary),
    ('/r:' + $sensorLibrary)
) + $serviceSources

& $compiler @serviceCompilerArguments
if ($LASTEXITCODE -ne 0) {
    throw "传感器服务编译失败，退出码：$LASTEXITCODE"
}

$runtimeFiles = @(
    'LibreHardwareMonitorLib.0.9.6\runtimes\win-x64\lib\net472\LibreHardwareMonitorLib.dll',
    'BlackSharp.Core.1.0.7\lib\net472\BlackSharp.Core.dll',
    'DiskInfoToolkit.1.1.2\lib\net472\DiskInfoToolkit.dll',
    'HidSharp.2.6.4\lib\netstandard2.0\HidSharp.dll',
    'RAMSPDToolkit-NDD.1.4.2\lib\net472\RAMSPDToolkit-NDD.dll',
    'System.CodeDom.10.0.2\lib\net462\System.CodeDom.dll',
    'System.Management.10.0.2\lib\netstandard2.0\System.Management.dll',
    'System.Memory.4.6.3\lib\net462\System.Memory.dll',
    'System.Buffers.4.6.1\lib\net462\System.Buffers.dll',
    'System.Numerics.Vectors.4.6.1\lib\net462\System.Numerics.Vectors.dll',
    'System.Runtime.CompilerServices.Unsafe.6.1.2\lib\net462\System.Runtime.CompilerServices.Unsafe.dll',
    'System.Security.AccessControl.6.0.0\lib\net461\System.Security.AccessControl.dll',
    'System.Security.Principal.Windows.5.0.0\lib\net461\System.Security.Principal.Windows.dll',
    'System.Threading.AccessControl.10.0.3\lib\net462\System.Threading.AccessControl.dll'
)

foreach ($runtimeFile in $runtimeFiles) {
    Copy-Item -LiteralPath (Join-Path $packageRoot $runtimeFile) -Destination $buildDirectory -Force
}

Write-Host "构建完成：$buildDirectory"
Write-Host "  - LaptopPowerOverlay.exe"
Write-Host "  - LaptopPowerOverlay.SensorService.exe"
