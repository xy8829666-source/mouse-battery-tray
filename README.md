# 鼠标电量助手 · Mouse Battery Tray

A Windows x64 tray utility for checking the battery of a Logitech PRO X SUPERLIGHT 2. It shows an unknown state when it cannot verify a reading.

不用保持 G HUB 窗口开启，也能从任务栏查看剩余百分比和充电状态。托盘显示 `--` 时，本次查询没有取得有效电量。此时应用不发送低电量提醒。

> 非官方 Windows 工具。只实测过 **PRO X SUPERLIGHT 2**。本项目与 Logitech 无隶属或背书关系。

**26/26 项离线检查通过** · [无需鼠标即可复测](#快速复测) · [实机验证范围](#验证记录)

## 当前界面

| 可用读数 · 模拟 20% | 未连接 · 未知电量 |
| --- | --- |
| ![当前菜单显示 20% 且未充电](screenshots/menu-sample.png) | ![当前菜单显示未连接及双横线](screenshots/menu-unknown.png) |

两张图均取自当前源码的 Windows 原生右键菜单。离线演示分别使用模拟电量回包和空设备列表，未连接实体鼠标。演示中自启未勾选。首次启动不会主动添加登录快捷方式。

<details>
<summary>旧版界面存档 · 历史菜单和悬停提示</summary>

| 右键菜单 | 悬停状态 |
| --- | --- |
| ![刷新、间隔与提醒菜单](screenshots/menu.png) | ![电量与连接方式](screenshots/tooltip.png) |

两图为旧版局部界面，来自不同时刻。旧图中的自启勾选是当时的设置。
</details>

## 功能与架构

- 单击刷新。右键调整刷新周期、鼠标小图标、低电量提醒和自启选项。当系统未授权或连接不可用时，显示未知读数。
- `HidTransport.cs` 通过 Windows SetupAPI 枚举目标 HID 接口。仅选择支持长报文的厂商集合，用带超时的读写请求接收 HID++ 响应。查询期间有短暂的设备句柄。
- `Battery.cs` 优先检查 USB，校验返回的型号字段及 Unified Battery 的百分比能力，再解码 0–100 的读数。不从电量档位推算百分比。
- `Program.cs` 通过后台线程读取，窗口线程负责通知和托盘更新。设备移除时清除旧值，连接状态发生变化后丢弃过期响应。
- `Settings.cs` 管理刷新间隔及 20%、10%、5% 阈值。配置写入当前用户本地应用数据目录下的 `MouseBatteryTrayPreview` 子目录。运行时不生成探测日志。自启动由用户主动开启或关闭。

## 设计决策

| 选择 | 原因与实现 |
| --- | --- |
| 未知时不提醒 | 读不到电量可能由断连、休眠或权限引起。用 0% 代替会误报，沿用旧值也可能误导。[提醒逻辑](src/Settings.cs)遇到无效读数立即返回。有效的 0% 仍进入阈值判断。 |
| 查询前校验型号 | 接收器可能对应其他设备。[读取逻辑](src/Battery.cs)先核对设备返回的 USB 型号码和存在时的无线型号字段，匹配后才读取电量，避免把其他设备的值显示在托盘中。 |
| 有线优先 | 接收器留在电脑上时，鼠标可能已经改为有线连接。先尝试 USB 可避开空闲接收器的超时，只有该路径没有取得有效读数时才继续尝试其他匹配端点。双路同时连接的顺序有模拟测试，实物表现尚未完整验证。 |
| 不用档位推算百分比 | 一个电量档位可能覆盖多个百分比，无法据此判断是否恰好跨过 20%、10% 或 5%。程序仅接受明确支持百分比的 Unified Battery 响应，并校验范围为 0–100。 |

[离线测试](tests/BatteryTests.cs)覆盖未知与有效零值、型号不符、有线优先和提醒状态变化。下面的命令可以在没有鼠标时运行。

## 快速复测

在 Windows x64、.NET Framework 4.8 和允许本地脚本的 PowerShell 7 中，从仓库根目录执行下列命令。

```powershell
.\tools\Test-Offline.ps1
```

[脚本](tools/Test-Offline.ps1)在临时目录编译应用和测试程序，依次核对 16 项基础场景、4 项型号匹配及 6 项提醒与恢复。成功时最后一行是 `PASS 26/26 offline checks`。脚本不启动托盘、不查询 HID 设备、不改自启设置。结束时移除本次的两个临时程序。

如果系统限制运行脚本，可按下方两节逐条执行构建和测试命令，无需更改执行策略。要保留本地可运行的程序，也请使用下方构建方法。

## 环境和构建

使用 Windows x64 与 .NET Framework 4.8 或兼容的 4.8.x 运行环境。以下命令在项目根目录的 PowerShell 执行，使用 Windows 自带的 64 位 Framework C# 编译器，无 NuGet 包。项目文件供安装了相应目标包的 IDE 使用。

```powershell
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
New-Item -ItemType Directory -Force -Path release, obj | Out-Null
$flags = @('/nologo','/platform:x64','/codepage:65001','/warn:4','/warnaserror+','/optimize+','/unsafe')
& $csc @flags /target:winexe /win32manifest:src\app.manifest /win32icon:src\MouseBatteryTray.ico /out:release\MouseBatteryTray.exe src\*.cs
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
```

## 离线测试（默认不访问设备）

继续在同一窗口执行。测试只构造模拟端点、回包和异常，不操作鼠标、托盘或开机设置。

```powershell
& $csc @flags /out:obj\BatteryTests.exe /main:MouseBatteryTray.BatteryTests src\*.cs tests\BatteryTests.cs
if ($LASTEXITCODE -ne 0) { throw 'Test build failed' }
& .\obj\BatteryTests.exe
if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }
```

以下两组附加检查分别覆盖配置匹配、提醒和恢复逻辑。两组均不连接硬件，提醒测试只操作内存中的状态。

```powershell
& .\obj\BatteryTests.exe --filters
if ($LASTEXITCODE -ne 0) { throw 'Filter tests failed' }
& .\obj\BatteryTests.exe --alerts
if ($LASTEXITCODE -ne 0) { throw 'Alert tests failed' }
```

## 本地运行与可选配置

默认识别已实测型号及其配套接收器，无需先填写硬件参数。仅打开匹配的 HID 接口，并用设备返回的 USB 型号码和存在时的无线型号字段再确认。若开启了自动启动，快捷方式只会继承本机登录会话环境。

```powershell
# 可选，执行一次真实的只读型号与电量查询。有效返回 0，未知返回 2。
& .\obj\BatteryTests.exe --probe
# 打开托盘程序
& .\release\MouseBatteryTray.exe
```

一般用户保留默认设置即可。仅在需要诊断时，在 PowerShell 当前会话设置下表变量，退出程序再重新启动。不要用个人设备实例路径或序列号作配置。

| 变量 | 覆盖内容 |
| --- | --- |
| MBT_VENDOR | USB 厂商码 |
| MBT_MOUSE | 有线产品码和型号核对值 |
| MBT_RECEIVER | 接收器产品码。填入 `off` 只检查有线 |
| MBT_WIRELESS | 设备返回的无线型号核对值 |

除 `off` 外只接受非零四位十六进制值。空值使用默认项。格式错误或接收器和鼠标产品码相同会停止探测并显示未知。覆盖配置不等于支持其他型号。关闭该终端后，临时设置不会影响新的登录会话。

## 验证记录

| 验证范围 | 结果与边界 |
| --- | --- |
| 2026-12-30 离线复测 | Windows 11 x64、PowerShell 7 下从干净目录编译应用和测试程序。默认 16 项、设备匹配 4 项、提醒和恢复 6 项共 **26/26 通过**。模拟覆盖空设备、无效或过期读数、断连、有线优先、型号校验、重复提醒抑制及充电后重新启用。 |
| 上一轮真机验收 | 我用 PRO X SUPERLIGHT 2 配合切换无线、有线、关机断连与重连。工具分阶段发起只读查询。有线和接收器模式均获得有效读数，保留接收器并关闭鼠标时显示未知，提醒判定未触发，恢复无线后重新取得读数。 |
| 尚未验证 | 本次只重跑了离线测试。同一托盘进程持续运行时的热插拔、两路同时连接、自然休眠唤醒、真实低电量通知和登录自启均无完整验收记录。没有对电量精度做仪器校准。 |

<details>
<summary>如何补测同一托盘进程中的连接切换、唤醒和提醒</summary>

在测试期间保持应用运行，记录连接方式、菜单显示与提醒次数。只使用公开型号，分享结果时移除设备实例、序列号及其他通知。

| 场景 | 操作 | 核对重点 |
| --- | --- | --- |
| 连接切换 | 保留接收器，接入数据线，刷新，再拔掉数据线并刷新。 | 两路都可读时有线优先。切回接收器后显示新读数。 |
| 断开与恢复 | 关闭鼠标后刷新，再开机并刷新。 | 断开时显示 `--`，无低电量提醒。恢复后只接受新的有效读数。 |
| 自然休眠 | 等设备自然休眠并唤醒，再刷新。 | 分别记录休眠时的可读性与唤醒结果。若未观察到休眠，请保留未测。 |
| 系统通知 | 在正常使用中等待电量实际跨过启用的阈值。 | 记录 Windows 是否投递通知、同一阈值是否重复提醒。未跨阈值时保留未测。 |

</details>

## 我的贡献与 AI 辅助说明

我负责需求定义和真机验收。我在实物上切换连接方式和电源状态，核对工具在不同连接状态下的表现。AI 工具辅助代码生成、测试和调试。表中自动化测试由工具执行。

## 适用范围与许可

目前只在 **PRO X SUPERLIGHT 2** 上做过真机验收，不承诺兼容其他型号、蓝牙、其他配对槽或其他操作系统。后续计划验证连续热插拔、自然休眠恢复和真实通知投递。

本项目采用 [Apache License 2.0](LICENSE)（`Apache-2.0`）。图标、界面截图和第三方平台边界见 [许可说明](LICENSE.md)。
