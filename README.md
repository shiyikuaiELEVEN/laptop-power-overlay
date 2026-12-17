# 笔记本整机功率浮窗

一个 Windows 桌面小工具：按 `Alt+R` 显示或隐藏悬浮窗，实时查看当前笔记本电脑的整机功率、核心部件估算功率和电池预计续航。

## 安装版

运行 `dist\LaptopPowerOverlay-Setup-1.1.0.exe`：

- 默认安装到当前用户的 `%LOCALAPPDATA%\Programs\LaptopPowerOverlay`，无需管理员权限。
- 自动创建开始菜单入口和卸载入口。
- 可选创建桌面快捷方式和“登录 Windows 后自动启动”。
- 可在 Windows“设置 → 应用 → 已安装的应用”中卸载。

## 直接运行

运行 `dist\LaptopPowerOverlay\LaptopPowerOverlay.exe`。

- 按 `Alt+R`：显示或隐藏悬浮窗。
- 使用电池时：悬浮条显示预计还可使用多长时间。
- 点击右上角箭头：展开 CPU、显卡和电池详情。
- 按住面板空白处拖动：调整位置。
- 右键悬浮窗或托盘图标：切换置顶、展开详情或退出。
- 双击托盘图标：显示或隐藏。

如果 `Alt+R` 已被 NVIDIA App 等其他程序占用，程序会依次尝试 `Ctrl+Alt+R` 和 `Alt+Shift+R`，并通过托盘通知当前实际使用的快捷键。

## 数据口径

程序不会把不同来源重复相加：

| 使用状态 | 主数值 | 含义 |
| --- | --- | --- |
| 使用电池 | 电池实时放电功率和预计续航 | 放电功率由 Windows 电池功率计直接报告；预计续航来自 Windows 电源估计，会随当前负载变化 |
| 接通电源 | 核心部件估算 | CPU 封装功耗，加上能够成功读取的独立显卡功耗；不含屏幕、硬盘、风扇、充电转换等 |

Intel 核显与 CPU 位于同一封装内，不重复计入估算值。无法读取的项目会显示“未读取到”，程序不会用零值或其他部件的数值冒充。

程序不联网，设置和错误日志只保存在：

`%LOCALAPPDATA%\LaptopPowerOverlay`

## 当前验证环境

- 联想 83F3 / Intel Core Ultra 7 255HX
- Windows 11 家庭版
- 电池实测整机功率：约 `16 W`（随当前任务变化）
- CPU 封装实测功率：约 `6 W`（随当前任务变化）
- 当前驱动只暴露 Intel 核显，未检测到能单独读取的独立显卡传感器

## 构建

项目使用 Windows 自带的 .NET Framework 4.8 和 Visual Studio 2022 的 Roslyn 编译器，无需安装 .NET SDK。

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

传感器库位于 `.tools\nuget-packages`。核心源代码位于 `src/LaptopPowerOverlay`。

### 生成安装包

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\scripts\build-installer.ps1
```

## 已知边界

- 离电时的电池功率来自电池管理固件，刷新频率和准确度由笔记本厂商决定。
- 预计续航是动态估值，运行大型程序、屏幕亮度、后台任务和电源模式变化后都会重新计算。
- 插电时没有通用的 Windows 接口可以读取充电器输入功率；若需要接近插座读数，需要智能插座或带输入功率采集的电源。
- 普通窗口无法覆盖独占全屏游戏；无边框全屏和普通桌面窗口可以显示。
- LibreHardwareMonitor 的部分主板或传感器需要管理员权限，本程序只使用普通权限下可读取的数据源。

第三方组件许可见 [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt)。
