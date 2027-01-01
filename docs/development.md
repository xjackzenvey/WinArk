# WinArk 开发指南

[返回首页](../README.md) · [构建](#构建) · [命令行](#命令行) · [任务栏实现](#任务栏实现) · [启动台实现](#启动台实现) · [托盘监控](#托盘监控) · [配置与自启动](#配置与自启动) · [实机回归测试](#实机回归测试)

## 构建

在 Windows 11 x64 上安装 [.NET 11 SDK](https://dotnet.microsoft.com/zh-cn/download/dotnet/11.0)。在 [Visual Studio Installer](https://learn.microsoft.com/zh-cn/cpp/build/vscpp-step-0-installation) 中选择“使用 C++ 的桌面开发”，确保包含 MSVC x64 工具和带 C++/WinRT 头文件的 Windows SDK。

以下命令均从仓库根目录执行。

```powershell
dotnet build WinArk.slnx -c Release
.\WinArk\bin\Release\net11.0-windows\WinArk.exe
```

[解决方案](../WinArk.slnx) 包含主应用。[项目文件](../WinArk/WinArk.csproj) 会调用 [Native/Build.cmd](../WinArk/Native/Build.cmd) 编译三个原生组件。测试项目单独构建。

| 构建产物 | 部署方式 |
| --- | --- |
| `WinArk.exe` 和 `WinArk.dll` | 与运行时配置、依赖库一起保留在输出目录中 |
| `WinArk.TaskbarVisual.dll` | 嵌入 `WinArk.dll`，按需释放到本机 |
| `WinArk.LauncherGlass.dll` | 随主程序复制到输出目录，缺失时启动台使用实色背景 |
| `WinArk.Monitor.dll` | 随主程序复制到输出目录，用于枚举独显和读取图形引擎计时及温度 |

若提示 `MSVC x64 required`，请检查 `VCToolsInstallDir`，或确认 `vswhere.exe` 能定位安装了 x64 工具的 Visual Studio 实例。脚本也支持 `WinArk\obj\BuildTools\Contents\VC\Tools\MSVC` 下的本地工具链。如果只在此处安装了编译器，清理 `obj` 前请先备份工具链或安装上述工作负载。

## 命令行

```powershell
$exe = '.\WinArk\bin\Release\net11.0-windows\WinArk.exe'
```

每次启动选用一条命令。若 WinArk 已在运行，再次普通启动会打开已有窗口。要用参数切换样式，请先退出已有实例，包括隐藏在托盘中的实例。

| 命令 | 行为 |
| --- | --- |
| `& $exe --dock 25` | 选择悬浮 Dock，透明度设为 25%，保存选择 |
| `& $exe --acrylic 55` | 选择亚克力，透明度设为 55%，保存选择 |
| `& $exe --startup` | 直接进入托盘并恢复设置，不会注册开机自启动 |

### 导出界面预览

导出使用独立的 WPF 窗口，可以与运行中的 WinArk 共存。它不会修改用户设置或系统任务栏。`--snapshot` 展示 25% 透明度的 Dock，尺寸沿用本机设置。启动台页面可能包含自定义来源路径，分享图片前请先检查。

```powershell
& $exe --snapshot taskbar-preview.png
& $exe --snapshot-launcher launcher-preview.png
& $exe --snapshot-settings settings-preview.png
```

### 更新 README 截图

从仓库根目录执行以下命令。先退出正在使用同一 Release 目录的 WinArk，保持桌面解锁。主界面通过 WPF 导出，启动台浮窗使用测试壁纸，监控卡片显示本机实时数据。

```powershell
$images = 'artifacts/readme-captures'
New-Item -ItemType Directory -Force -Path $images | Out-Null
dotnet build tests/WinArk.TaskbarCheck -c Release
$app = 'WinArk/bin/Release/net11.0-windows/WinArk.dll'
$checks = 'tests/WinArk.TaskbarCheck/bin/Release/net11.0-windows/WinArk.TaskbarCheck.dll'
dotnet $app --snapshot "$images/taskbar.png"
dotnet $app --snapshot-launcher "$images/launcher.png"
dotnet $app --snapshot-settings "$images/settings.png"
dotnet $checks --layout $images
dotnet $checks --monitor "$images/monitor.png"
```

`--layout` 会直接渲染应用预览区底部的 96 个逻辑像素，生成 `bar-default.png`、`bar-clear.png`、`bar-acrylic.png` 和 `bar-dock.png`。对比图使用临时配置中的默认参数，页首大图使用本机 Dock 尺寸。检查启动台来源、搜索结果和硬件型号后，将这四张对比图与 `taskbar.png`、`launcher.png`、`settings.png`、`search.png`、`monitor.png` 复制到 [docs/images](images)。

### 界面排版

[Theme.xaml](../WinArk/Theme.xaml) 统一定义字体、文字颜色和滑块模板。英文和数字优先使用 Segoe UI Variable，中文使用 Microsoft YaHei UI。页面标题、分区标题、正文和辅助文字分别使用 28、18、15 和 13 个 WPF 逻辑像素。监控读数和滑块数值使用等宽数字。

[TaskbarPage.cs](../WinArk/TaskbarPage.cs) 根据侧栏展开后的可用宽度重新排列样式按钮、预览区和滑块。修改布局后运行 `--layout`，检查控件边界、滑块点击区域和两端的位置。

## 任务栏实现

[Taskbar.cs](../WinArk/Taskbar.cs) 负责连接当前会话的资源管理器。首次使用自定义样式时，WinArk 将内嵌组件释放到 `%LOCALAPPDATA%\WinArk\Native\<内容哈希>\`，通过 [XAML 诊断接口](https://learn.microsoft.com/windows/win32/api/xamlom/nf-xamlom-initializexamldiagnosticsex) 在资源管理器进程中加载。此过程无需注册 COM 或安装服务。

- [TaskbarVisual.cpp](../WinArk/Native/TaskbarVisual.cpp) 在任务栏 UI 线程查找 `Taskbar.TaskbarFrame` 中的 `BackgroundFill` 和 `BackgroundStroke`，保存原画刷并清空背景。亚克力使用 [HostBackdropBrush](https://learn.microsoft.com/en-us/uwp/api/windows.ui.composition.compositor.createhostbackdropbrush?view=winrt-26100) 和独立着色层，聚焦和失焦时沿用相同参数。Windows 透明效果及电源策略可能影响背景采样。
- [Dock.h](../WinArk/Native/Dock.h) 负责按任务栏内容划分圆角区域。[DockPlacement.cs](../WinArk/DockPlacement.cs) 同步移动任务栏和点击区域。拖动暂停后更新最大化窗口可用的工作区，在 Dock 上方预留约 5 个逻辑像素。
- 离开 Dock 时恢复任务栏位置和工作区。退出 WinArk 时还原画刷并停止计时器，原生组件可能留在资源管理器内存中，直至该进程退出。

此前的实机验证环境为 Windows 11 26H2 x64（26300.10251）。Windows 更新可能改变任务栏的 XAML 模板。调试时请避免同时运行多个任务栏美化工具。如果资源管理器还在启动，WinArk 会等待背景加载。出现连接失败提示时，可切换到“初始”后再重试。

## 启动台实现

[LauncherCatalog.cs](../WinArk/Launcher/LauncherCatalog.cs) 合并开始菜单、商店应用和用户添加的来源。递归扫描时会跳过无权访问的内容，并避免递归进入目录联接。搜索忽略大小写，支持以空格分隔的多个关键词，精确匹配优先，最多返回 80 项。

[LauncherIndex.cs](../WinArk/Launcher/LauncherIndex.cs) 在内存中维护索引，文件增删或重命名会触发更新。新安装商店应用或重新接入移动硬盘后，可以点击“搜索范围”旁的刷新图标。关闭全局快捷键并离开启动台页面后，索引和文件夹监视器会释放。

[LauncherGlass.cpp](../WinArk/Native/LauncherGlass.cpp) 通过 Windows Composition 在搜索窗口下方绘制圆角模糊层，WPF 负责着色、文字与交互。透明度为 0% 时使用不透明底色，100% 时仍保留模糊和浅色遮罩。Windows 关闭透明效果或开启高对比度时会切换到实色背景。

## 托盘监控

[MainWindow.xaml.cs](../WinArk/MainWindow.xaml.cs) 在创建主窗口句柄时注册托盘图标。单击后并行准备卡片和采集两组计数器，间隔约 60 毫秒。为避免快速双击时卡片闪现，保留 80 毫秒的短暂等待。若 Windows 稍后判定为双击，WinArk 会收起卡片并打开主窗口。导出预览图时不注册图标。

硬件查询慢时，卡片会先显示，再填入读数。CPU 热区查询独立运行，不支持时隔 30 秒再尝试。收起卡片后停止定时采样，忽略尚未返回的旧读数。

[HardwareSample.cs](../WinArk/Monitor/HardwareSample.cs) 用 [GetSystemTimes](https://learn.microsoft.com/windows/win32/api/processthreadsapi/nf-processthreadsapi-getsystemtimes) 的两次读数计算 CPU 使用率。温度来自 Windows WMI 的 ACPI 热区及热区性能计数器，只使用名称明确指向 CPU 的读数。系统只报告通用热区或无权读取传感器时显示“温度不可用”。

[Monitor.cpp](../WinArk/Native/Monitor.cpp) 通过 [DXCore](https://learn.microsoft.com/windows/win32/api/dxcore_interface/ne-dxcore_interface-dxcoreadapterproperty) 过滤软件渲染设备与核显。用适配器 LUID 匹配相邻样本，按最忙引擎的运行时间增量计算使用率。温度来自 [WDDM 适配器性能数据](https://learn.microsoft.com/windows-hardware/drivers/ddi/d3dkmthk/ns-d3dkmthk-_d3dkmt_adapter_perfdata)，单位为 0.1 °C。显卡查询和 WMI 读取均在后台执行。

## 配置与自启动

[UserSettings.cs](../WinArk/UserSettings.cs) 将以下字段保存到 `%LOCALAPPDATA%\WinArk\settings.json`。

| 字段 | 内容 |
| --- | --- |
| `Taskbar` | `Style` 取值为 `Default`、`Clear`、`Acrylic`、`Dock`。`Transparency` 为亚克力与 Dock 共用的透明度 |
| `Dock` | `Height`、`Radius`、`Gap` 分别控制高度、圆角和底部间距 |
| `Launcher` | `Enabled` 控制快捷键，`Applications`、`Folders` 保存自定义来源路径，`Transparency` 控制搜索浮窗透明度 |
| `CloseToTray` | 关闭主窗口时是否隐藏到托盘 |

[StartupRegistration.cs](../WinArk/StartupRegistration.cs) 从当前用户的 [Run 启动项](https://learn.microsoft.com/windows/win32/setupapi/run-and-runonce-registry-keys) 读取自启动状态。仅在切换开关时写入或移除 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 下的 `WinArk` 值。启动命令由带引号的程序完整路径和 `--startup` 组成。若登录时未自动启动，请检查路径以及 Windows“启动应用”中的启用状态。

## 实机回归测试

[WinArk.TaskbarCheck](../tests/WinArk.TaskbarCheck) 是交互式桌面测试项目。按改动范围选择下方命令，逐条运行。示例截图输出到 Windows 临时目录，可自行更换文件名。

> 测试会操作真实桌面，部分用例会短暂改变任务栏、切换前台窗口或移动鼠标。请保持桌面解锁，先退出其他任务栏美化工具。除 `--focus-live` 外，建议先退出 WinArk，包括托盘实例。输出图片可能包含任务栏图标、时间或路径。

### 设置、托盘和登录启动

```powershell
dotnet run --project tests/WinArk.TaskbarCheck -c Release -- --layout artifacts/ui-review
dotnet run --project tests/WinArk.TaskbarCheck -c Release -- --monitor "$env:TEMP\winark-monitor.png"
dotnet run --project tests/WinArk.TaskbarCheck -c Release -- --monitor-timing
dotnet run --project tests/WinArk.TaskbarCheck -c Release -- --tray
dotnet run --project tests/WinArk.TaskbarCheck -c Release -- --preferences
dotnet run --project tests/WinArk.TaskbarCheck -c Release -- --startup-check
```

- `--layout` 检查四种样式的控件边界、滑块数量和端点、侧栏变宽后的布局及搜索来源列表。使用临时配置，不更改系统任务栏。指定输出目录时，还会在测试背景上打开搜索框并保存界面截图。
- `--monitor` 在临时实例上触发托盘鼠标事件，验证快慢双击、单击显示实时读数、慢速传感器、收起卡片和退出时释放资源。可省略截图路径。
- `--monitor-timing` 连续打开卡片六次，记录从触发托盘点击事件到 WPF 首帧和首次显示 CPU 使用率的时间。该计时不含实体鼠标和显示器的延迟。
- `--tray` 用临时配置验证页面切换、关闭到托盘、恢复和退出，不改变任务栏样式。
- `--preferences` 验证旧配置兼容性、四种样式、透明度端点、连续调整后退出、重启恢复及托盘退出。
- `--startup-check` 需要 Alt + 空格可用。使用临时配置和隔离的注册表项，验证后台启动没有显示主窗口、恢复真实任务栏和快捷键、从托盘打开以及直接退出。无需注销，不会启用实际的自启动项。

### 搜索与毛玻璃

```powershell
dotnet run --project tests/WinArk.TaskbarCheck -c Release -- --launcher "$env:TEMP\winark-search.png"
dotnet run --project tests/WinArk.TaskbarCheck -c Release -- --glass
dotnet run --project tests/WinArk.TaskbarCheck -c Release -- --glass-drag
```

- `--launcher` 需要已安装系统计算器，且 Alt + 空格可用。使用临时目录验证应用、文件和子目录的搜索、索引刷新、快捷键冲突、托盘搜索、打开测试快捷方式及退出释放。可省略图片路径。换成 `--launcher-live` 还会模拟一次快捷键并尝试打开和关闭新的计算器窗口。
- `--glass` 需要开启 Windows 透明效果。通过测试背景比较输入区和结果列表的透光程度与条纹模糊程度，分别等待背景更新和透明度设置写入，同时验证窗口伸缩、隐藏和退出。
- `--glass-drag` 会短暂移动鼠标，拖动透明度滑块并检查输入区、结果列表与预览是否同步。请保持鼠标空闲，测试完成后会还原指针位置。

### 任务栏外观与焦点

主屏底部需要有可见的任务栏，屏幕横坐标 200～360 像素之间应留空，避免按钮或浮窗遮挡测试图案。

```powershell
dotnet run --project tests/WinArk.TaskbarCheck -c Release -- "$env:TEMP\winark-taskbar.png"
dotnet run --project tests/WinArk.TaskbarCheck -c Release -- --focus "$env:TEMP\winark-focus.png" 55
```

- 第一条命令在系统任务栏后放置测试图案，通过样式卡片和滑块改变外观，比较黑白区域的亮度差，结束时恢复任务栏。可省略图片路径。
- `--focus` 从普通应用处于前台的状态开始，会临时激活任务栏。示例使用 55% 亚克力透明度，对比 312 × 18 像素区域，RGB 通道的平均绝对差应不超过 2。采样期间请勿操作鼠标或键盘。测量正在运行的 WinArk 时，改用 `--focus-live` 并省略透明度参数。

### Dock 布局

```powershell
dotnet run --project tests/WinArk.TaskbarCheck -c Release -- --placement
dotnet run --project tests/WinArk.TaskbarCheck -c Release -- --dock-check "$env:TEMP\winark-dock.png"
```

- `--placement` 会移动任务栏，检查连续调整高度与间距、圆角上限、保存设置、隐藏到托盘以及退出后还原工作区。
- `--dock-check` 适用于浅色主题、居中对齐的主任务栏。测试会临时显示渐变背景，打开和关闭测试窗口，检查玻璃高度、圆角、底部留白、区域伸缩、透明度和模式切换。可省略图片路径。
