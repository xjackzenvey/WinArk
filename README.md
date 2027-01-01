<p align="center">
  <img src="docs/images/winark.png" width="88" height="88" alt="WinArk 图标">
</p>
<h1 align="center">WinArk</h1>
<p align="center">
  自定义 Windows 11 任务栏，用快捷键打开应用和文件，在系统托盘查看硬件状态。
</p>
<p align="center">
  <a href="https://github.com/xjackzenvey/WinArk/releases/latest"><strong>下载 v0.9.0</strong></a> · Windows 11 x64 · 已内置 .NET 11 · GPL v3
</p>
<p align="center">
  <a href="#快速开始">快速开始</a> ·
  <a href="#任务栏">任务栏</a> ·
  <a href="#启动台">启动台</a> ·
  <a href="#硬件监控">硬件监控</a> ·
  <a href="#后台运行">后台运行</a> ·
  <a href="#常见问题">常见问题</a> ·
  <a href="docs/development.md">开发与测试</a>
</p>

<p align="center">
  <img src="docs/images/taskbar.png" width="820" alt="WinArk 任务栏页面，正在预览悬浮 Dock 并调整透明度、高度、圆角和底部间距">
</p>

## 快速开始

1. 下载 [WinArk-0.9.0-win-x64.zip](https://github.com/xjackzenvey/WinArk/releases/download/v0.9.0/WinArk-0.9.0-win-x64.zip)。免安装版已包含桌面运行时，无需另外安装 .NET。
2. 将压缩包**完整解压**到准备长期使用的目录，保留所有 DLL 和子文件夹。
3. 双击 `WinArk.exe`。首次启动会保留 Windows 默认任务栏。

升级前请从系统托盘退出旧版。已有设置会自动加载。若已启用开机自启动，更换目录后请将该选项关闭再开启，更新启动路径。

<details>
<summary>从源码构建并运行</summary>

安装 [.NET 11 SDK](https://dotnet.microsoft.com/zh-cn/download/dotnet/11.0)。在 [Visual Studio Installer](https://learn.microsoft.com/zh-cn/cpp/build/vscpp-step-0-installation) 中选择“使用 C++ 的桌面开发”，勾选 MSVC x64 工具和带 C++/WinRT 的 Windows SDK。

在 PowerShell 中执行以下命令。已有源码时，从仓库根目录执行最后两行即可。

```powershell
git clone https://github.com/xjackzenvey/WinArk.git
Set-Location WinArk
dotnet build WinArk.slnx -c Release
.\WinArk\bin\Release\net11.0-windows\WinArk.exe
```

</details>

- **调整外观**　在任务栏页选择 **悬浮 Dock**，拖动滑块即可实时调整。
- **搜索应用**　在启动台开启 **全局快捷键**，按 <kbd>Alt</kbd> + <kbd>空格</kbd> 输入应用名。
- **查看负载**　单击系统托盘中的 WinArk 图标查看 CPU 和独显读数，双击打开主窗口。

## 任务栏

切换样式或拖动滑块时，系统任务栏会同步变化。WinArk 会保存选择，下次启动时自动恢复。

| 样式 | 应用内预览 |
| --- | --- |
| **初始**<br>恢复 Windows 默认背景 | <img src="docs/images/bar-default.png" width="540" alt="初始模式下的整条浅色任务栏"> |
| **透明**<br>直接显示后方的壁纸或窗口 | <img src="docs/images/bar-clear.png" width="540" alt="透明模式下图标后方的壁纸清晰可见"> |
| **亚克力**<br>模糊背景，透明度可调 | <img src="docs/images/bar-acrylic.png" width="540" alt="亚克力模式下背景经过模糊处理"> |
| **悬浮 Dock**<br>应用区和托盘分开悬浮 | <img src="docs/images/bar-dock.png" width="540" alt="圆角 Dock 和独立的系统托盘区域"> |

Dock 的应用区会随图标数量伸缩。系统显示天气小组件时，左侧会多出一个独立区域。空间不足时，相邻区域会自动合并。

要复现页首截图，将玻璃透明度设为 `25%`、高度设为 `43 px`、圆角设为 `20 px`、底部间距设为 `3 px`。

<details>
<summary>查看可调范围和默认值</summary>

| 选项 | 范围 | 默认值 |
| --- | --- | --- |
| 玻璃透明度 | 0%～100% | 65% |
| Dock 高度 | 40～72 px | 48 px |
| 圆角大小 | 0～高度的一半，向下取整 | 20 px |
| 底部间距 | 0～48 px | 14 px |

亚克力和悬浮 Dock 共用一个透明度，100% 时背景完全透明。高度只改变玻璃背景，图标保留系统大小。尺寸随 Windows 显示缩放变化，底部间距从玻璃下边缘量到屏幕底部。

</details>

> 调整 Dock 高度和底部间距时，请将任务栏停靠在屏幕底部，并关闭 Windows 的“自动隐藏任务栏”。

## 启动台

点击 **打开搜索**，输入 `计算器`，按 <kbd>Enter</kbd> 打开。用 <kbd>↑</kbd> / <kbd>↓</kbd> 选择结果，按 <kbd>Esc</kbd> 收起。

<p align="center">
  <img src="docs/images/search.png" width="680" alt="启动台在毛玻璃搜索框下列出开始菜单中的计算器">
</p>

启动台默认索引开始菜单中的桌面应用、快捷方式和 Microsoft Store 应用。开启 **全局快捷键** 后，按 <kbd>Alt</kbd> + <kbd>空格</kbd> 即可唤出或收起搜索框。这组按键默认用于 Windows 窗口菜单，WinArk 仅在运行且开关打开时接管它。

- **添加应用**　选取其他程序或快捷方式，也可以直接拖到 **搜索范围**。
- **添加文件夹**　索引其中的应用、文件和子文件夹。用空格分隔关键词，例如 `项目 预算`。文件和文件夹的结果会显示所在目录，方便区分同名项目。
- **毛玻璃透明度**　同步调整搜索框和结果列表，独立于任务栏。默认值为 60%，调至 100% 仍保留背景模糊。

<details>
<summary>查看启动台设置和搜索范围</summary>

<img src="docs/images/launcher.png" width="820" alt="启动台设置中的全局快捷键、毛玻璃预览和搜索范围">

全局快捷键默认关闭。若提示冲突，请先在其他应用中释放这组按键。新装应用未出现时，点击 **搜索范围** 旁的刷新按钮。

</details>

## 硬件监控

v0.9.0 新增托盘监控卡片。主窗口在前台时也能使用托盘图标。若图标被折叠，点击任务栏右侧的向上箭头即可找到。

<p align="center">
  <img src="docs/images/monitor.png" width="380" alt="硬件监控卡片显示 CPU 和独立显卡的使用率、显卡温度及 CPU 温度不可用提示">
</p>

| 托盘操作 | 效果 |
| --- | --- |
| 左键单击 | 展开或收起监控卡片 |
| 左键双击 | 打开主窗口，或将已有窗口带到前台 |
| 右键单击 | 显示“打开 WinArk”和“退出”菜单 |

打开卡片时，WinArk 会在后台读取硬件数据。若读数尚未就绪，使用率会暂时显示为 `—`。卡片打开期间约每秒刷新一次，点击外部或按 <kbd>Esc</kbd> 收起后停止定时采样。

<details>
<summary>为什么 CPU 温度显示不可用，或者没有显卡一栏？</summary>

WinArk 只采用 Windows 能明确识别为 CPU 的热区读数。系统或驱动没有提供相应温度时，会显示“温度不可用”。显卡一栏只列出检测到的独立显卡。如果电脑仅配备核显，卡片就只显示 CPU。

</details>

## 后台运行

**设置** 页有两个独立开关，默认均关闭。

| 开关 | 开启后 |
| --- | --- |
| 开机自启动 | 登录 Windows 时直接进入系统托盘，恢复上次的任务栏效果和已启用的启动台快捷键 |
| 关闭窗口时隐藏到托盘 | 点击 × 或按 <kbd>Alt</kbd> + <kbd>F4</kbd> 时隐藏主窗口，保留任务栏效果和快捷键 |

双击托盘图标或再次运行 WinArk 可打开主窗口。要完全退出，右键点击托盘图标，选择 **退出**。

<details>
<summary>查看设置页面</summary>

<img src="docs/images/settings.png" width="820" alt="开机自启动和关闭窗口时隐藏到托盘两个独立开关">

</details>

## 常见问题

<details>
<summary>怎样恢复系统任务栏，同时保留启动台？</summary>

在任务栏页面选择 **初始** 即可。直接退出 WinArk 也会还原系统任务栏，但下次启动时仍会加载上次选中的样式。

</details>

<details>
<summary>设置和搜索索引保存在哪里？</summary>

任务栏样式、Dock 尺寸、透明度、快捷键开关、自定义来源路径和关闭窗口的行为保存在 `%LOCALAPPDATA%\WinArk\settings.json`。开机自启动由当前用户的 Windows 启动项管理，移动程序目录后请在新位置重新开启。

搜索索引只保存在本机内存中，按名称匹配，不搜索文件内容。移除搜索来源会保留磁盘上的文件。

</details>

<details>
<summary>任务栏没变化，或启动台没有模糊效果怎么办？</summary>

- **任务栏** 请先退出其他任务栏美化工具，等待资源管理器启动完成，再切到 **初始** 并重新选择样式。Windows 更新可能改变任务栏结构，具体原理见[任务栏实现](docs/development.md#任务栏实现)。
- **启动台** 请检查 Windows 是否已开启透明效果、关闭高对比度，并确认 `WinArk.LauncherGlass.dll` 与 `WinArk.exe` 位于同一目录。

</details>

## 开发与测试

WinArk 使用 C#、WPF 和 C++/WinRT。自定义任务栏样式会在资源管理器中加载 WinArk 的原生组件。有关组件生命周期、命令行参数、界面截图和实机测试，请参阅[开发指南](docs/development.md)。

## 许可证

WinArk 采用 [GNU 通用公共许可证第 3 版（GPL v3）](LICENSE)。
