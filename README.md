<p align="center">
  <img src="docs/images/winark.png" width="88" height="88" alt="WinArk 图标">
</p>
<h1 align="center">WinArk</h1>
<p align="center">
  让 Windows 11 任务栏变成悬浮 Dock，用 <kbd>Alt</kbd> + <kbd>空格</kbd> 快速打开应用、文件和文件夹。
</p>
<p align="center">
  <a href="#快速开始">快速开始</a> ·
  <a href="#任务栏">任务栏</a> ·
  <a href="#启动台">启动台</a> ·
  <a href="#后台运行">后台运行</a> ·
  <a href="#常见问题">常见问题</a> ·
  <a href="docs/development.md">开发与测试</a>
</p>

<p align="center">
  <img src="docs/images/taskbar.png" width="800" alt="WinArk 任务栏页面，正在预览悬浮 Dock 并调整透明度、高度、圆角和底部间距">
</p>

## 快速开始

WinArk 适用于 **Windows 11 x64**。首次启动时会保留系统任务栏的默认外观。

如果你已有编译好的程序，安装 [.NET 11 桌面运行时（Windows x64）](https://dotnet.microsoft.com/zh-cn/download/dotnet/11.0) 后，双击程序目录中的 `WinArk.exe` 即可。请保留同目录下的依赖文件。

### 从源码运行

1. 安装 [.NET 11 SDK](https://dotnet.microsoft.com/zh-cn/download/dotnet/11.0)。
2. 在 Visual Studio Installer 中选择[“使用 C++ 的桌面开发”](https://learn.microsoft.com/zh-cn/cpp/build/vscpp-step-0-installation)，勾选 MSVC x64 工具和带 C++/WinRT 的 Windows SDK。
3. 在 PowerShell 中克隆仓库并进入项目目录。如果已经下载了源码，直接在项目根目录打开 PowerShell。

```powershell
git clone https://github.com/xjackzenvey/WinArk.git
Set-Location WinArk
```

构建并启动 WinArk。

```powershell
dotnet build WinArk.slnx -c Release
.\WinArk\bin\Release\net11.0-windows\WinArk.exe
```

## 任务栏

在 **任务栏** 页面选择样式，拖动滑块就能看到系统任务栏同步变化。WinArk 会自动保存设置，下次启动时恢复。

| 样式 | 效果 |
| --- | --- |
| 初始 | 恢复 Windows 默认任务栏 |
| 透明 | 隐去任务栏背景，直接显示后方的壁纸或窗口 |
| 亚克力 | 模糊任务栏背后的内容，可调节玻璃透明度 |
| 悬浮 Dock | 将应用图标和系统托盘分成圆角区域，应用区随图标数量伸缩 |

要复现上图的效果，选择 **悬浮 Dock**，将玻璃透明度调到 `25%`，高度设为 `43 px`，圆角设为 `20 px`，底部间距设为 `3 px`。想让 Dock 离屏幕下沿更远，只需调大底部间距。

系统显示天气小组件时，Dock 左侧会多出一个独立区域。空间不足时，相邻区域会自动合并。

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

在 [启动台页面](docs/images/launcher.png) 点击 **打开搜索**，输入 `计算器` 或 `calc`，按 <kbd>Enter</kbd> 即可打开。开启 **全局快捷键** 后，随时按 <kbd>Alt</kbd> + <kbd>空格</kbd> 就能唤出或收起搜索框。

<p align="center">
  <img src="docs/images/search.png" width="680" alt="启动台在毛玻璃搜索框下列出开始菜单中的计算器">
</p>

默认就能搜索开始菜单中的桌面应用、快捷方式和 Microsoft Store 应用。

- 点击 **添加应用** 可补充其他程序。点击 **添加文件夹** 或将文件夹拖到 **自定义来源**，即可搜索其中的应用、文件和子文件夹。
- 用空格分隔多个关键词，例如 `项目 预算`。按 <kbd>↑</kbd> / <kbd>↓</kbd> 选择结果，按 <kbd>Enter</kbd> 打开，按 <kbd>Esc</kbd> 收起。
- 拖动 **毛玻璃透明度** 滑块可单独调整搜索框和结果列表。默认值为 60%，调至 100% 仍保留背景模糊。

全局快捷键默认关闭。启用后，WinArk 运行期间会接管 Windows 的窗口菜单快捷键。若提示冲突，请先在其他应用中释放这组按键。

## 后台运行

[设置页面](docs/images/settings.png) 有两个独立开关，默认均关闭。

| 开关 | 开启后 |
| --- | --- |
| 开机自启动 | 登录 Windows 时直接进入系统托盘，恢复上次的任务栏效果和已启用的启动台快捷键 |
| 关闭窗口后在任务栏运行 | 点击 × 或按 <kbd>Alt</kbd> + <kbd>F4</kbd> 时隐藏主窗口，保留任务栏效果和快捷键 |

只开启自启动，登录时也会直接进入托盘。单击托盘图标或再次运行 WinArk 可打开主窗口。要完全退出，右键点击托盘图标，选择 **退出**。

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
