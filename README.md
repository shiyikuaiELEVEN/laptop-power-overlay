# 笔记本整机功率浮窗

一个 Windows 桌面小工具：按 `Alt+R` 显示或隐藏黑白半透明悬浮窗，实时查看笔记本功率、电池预计续航、CPU/显卡温度、负载、当前工作显卡和风扇转速。

## 安装版

运行 `dist\LaptopPowerOverlay-Setup-2.0.0.exe`：

- 首次安装或升级传感器服务时确认一次 UAC，日常启动和 `Alt+R` 不再弹窗。
- 界面以普通权限运行；只读传感器服务以系统服务运行，不提供硬件控制功能。
- 自动创建开始菜单入口和卸载入口。
- 可选创建桌面快捷方式和“登录 Windows 后自动启动”。
- 可在 Windows“设置 → 应用 → 已安装的应用”中卸载。

## 直接运行

运行 `dist\LaptopPowerOverlay\LaptopPowerOverlay.exe`。

- 按 `Alt+R`：显示或隐藏悬浮窗。
- 使用电池时：悬浮条显示预计还可使用多长时间。
- 点击右上角箭头：展开 CPU 温度/负载、当前工作显卡、各显卡状态、风扇转速和电池详情。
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

## 权限与安全

Windows 不允许普通权限程序读取联想 EC 风扇和部分温度传感器，因此完整传感器由一个独立后台服务采集：

- 服务只向前端提供只读 JSON 快照，不开放风扇、电压或功耗写入接口。
- 前端保持普通权限；服务停止或未安装时，界面仍可显示功率、电池续航和普通权限显卡数据。
- 后台服务会随 Windows 自动启动，不创建桌面窗口，也不会在待机唤醒时弹出 UAC。
- 卸载程序会先停止并删除该服务。

免安装便携版不会注册后台服务，因此 CPU 温度和风扇可能显示“传感器未连接”。需要完整功能时请使用安装包。

程序不联网，设置和错误日志只保存在：

- 用户设置：`%LOCALAPPDATA%\LaptopPowerOverlay`
- 只读传感器状态和服务日志：`%PROGRAMDATA%\LaptopPowerOverlay`

## 当前验证环境

- 联想 83F3 / Intel Core Ultra 7 255HX
- NVIDIA GeForce RTX 5060 Laptop GPU、Intel Graphics
- Windows 11 家庭版
- 电池实测整机功率：约 `16 W`（随当前任务变化）
- CPU 封装实测功率：约 `6 W`（随当前任务变化）
- 普通权限下已验证 NVIDIA 独显温度、功耗与 Intel 核显负载可以读取；CPU 温度和风扇由安装后的系统服务提供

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
- 显卡工作状态按引擎负载自动判断；短暂空闲后可能回到核显，不会是永久固定值。
- 不同联想机型的风扇 EC 接口不同，程序没有收到可信转速时会明确显示“此机型未提供”。
- 插电时没有通用的 Windows 接口可以读取充电器输入功率；若需要接近插座读数，需要智能插座或带输入功率采集的电源。
- 普通窗口无法覆盖独占全屏游戏；无边框全屏和普通桌面窗口可以显示。
- LibreHardwareMonitor 的部分主板或传感器需要管理员权限，本程序只使用普通权限下可读取的数据源。

第三方组件许可见 [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt)。
