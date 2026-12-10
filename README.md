# DeskMeld

<p align="center">
  <strong>把网页、PowerShell、WSL 和多窗口工作流放进一个 Windows 桌面工作台。</strong>
</p>

<p align="center">
  用标签组织任务，用可嵌套窗格排列工具，在不同 DeskMeld 窗口之间移动整套工作区。<br>
  运行中的网页和终端不需要因为切换、分屏或移动窗口而重新启动。
</p>

<p align="center">
  <a href="https://github.com/JerryRun/deskmeld/releases"><strong>下载 DeskMeld</strong></a>
  ·
  <a href="https://github.com/JerryRun/deskmeld/releases">Release Notes</a>
  ·
  <a href="#快速开始">快速开始</a>
  ·
  <a href="https://github.com/JerryRun/floe">Floe 项目</a>
</p>

<p align="center">
  Windows x64 · Portable · .NET Framework 4.8 · Open source
</p>

DeskMeld 面向需要同时维护网页后台、项目文档、PowerShell 和 Linux/WSL 会话的开发者与运维人员。每个标签页可以包含一个或多个窗格，网页和终端保持各自运行状态；切换标签、拆分窗格或把标签拖到另一个窗口时，当前任务可以继续进行。

DeskMeld 还与 [Floe](https://github.com/JerryRun/floe) 深度协作：可以直接读取 Floe 中已保存的 SSH 会话，并从 [Floe](https://github.com/JerryRun/floe) 把 PowerShell 或 SSH 终端打开到 DeskMeld 的新标签、右侧窗格或下方窗格。

![DeskMeld 主工作区与新建窗格](docs/screenshots/deskmeld-main.png)

> 网页、终端和分屏可以按任务组织在同一个标签页中；顶部标签栏在窗口变窄时自动收缩并保持可操作。

## 为什么使用 DeskMeld？

### 一个标签就是一套任务环境

把同一任务需要的网页、终端和 SSH 会话放进一个标签页。标签标题会根据内容自动显示网页标题、PowerShell 类型、[Floe](https://github.com/JerryRun/floe) 会话名称或 WSL 发行版，并显示对应的 Edge、Chrome、PowerShell、管理员 PowerShell、WSL 或 Floe 图标。

### 可嵌套的窗格布局

当前窗格可以向左右或上下继续拆分，拖动分隔线即可调整比例，双击分隔线恢复均分。网页与终端可以混合排列，关闭一个窗格后，相邻窗格会自动填满空间。

### 多窗口之间移动整个工作区

按住标签拖到另一个 DeskMeld 窗口的标签栏，即可移动整个标签及其全部窗格。也可以直接拖到桌面空白处创建新窗口。网页不会刷新，PowerShell/WSL 命令也会继续运行。

### 原生终端与 Agent 通知

PowerShell 和 WSL 使用嵌入的 Windows Terminal 渲染组件，支持 ANSI 颜色、光标、选择、复制粘贴和终端回滚。运行 Codex CLI 等 Agent 时，任务完成、等待输入或申请权限所产生的终端通知会在对应标签显示消息角标并播放提示音。

### 与 [Floe](https://github.com/JerryRun/floe) 联动

DeskMeld 可以直接读取 Floe 的 SSH 会话配置，不需要 Floe 保持运行。已保存的密码仅在用户点击会话时解密，并通过当前用户专属的本地命名管道交给 OpenSSH，不会出现在配置文件、启动脚本或进程命令行中。

### 收藏和启动恢复

右击标签页可以收藏完整布局，包括网页地址、隐私模式、终端工作目录、WSL 发行版和分屏比例。每个收藏可以单独设置“启动时打开”，下次启动时恢复常用任务环境。

## 功能预览

### 标签、窗格与多任务切换

标签栏会自动调整宽度并保持当前标签可见。切换标签时，网页和终端保留原有状态；当选中的活动窗格是 PowerShell 或 WSL 终端时，键盘焦点会自动进入终端，可以立即开始输入。

![DeskMeld 多标签与窗格工作区](docs/screenshots/deskmeld-tabs.png)

### PowerShell、WSL 与 Agent 通知

终端支持 PowerShell 与已安装的 WSL 发行版，可以读取 Floe 会话、复制粘贴和终端回滚。Codex CLI 等 Agent 通过标准终端 BEL/OSC 通知请求用户关注时，DeskMeld 会点亮标签消息角标并播放提示音；切换到该标签后角标自动清除。

![DeskMeld PowerShell 终端](docs/screenshots/deskmeld-terminal.png)

### Edge、Chrome 与网页工作流

网页以无边框方式嵌入窗格，沿用已安装浏览器的登录状态。Edge 和 Chrome 均支持隐私模式，新建窗格时可以读取当前浏览器收藏夹，并快速把收藏网址填入地址栏。

![DeskMeld 中嵌入的 Microsoft Edge 页面](docs/screenshots/deskmeld-browser.png)

截图来自本地测试环境，不包含真实账号、服务器或用户数据。

## 快速开始

### 1. 下载并运行

在 [GitHub Releases](https://github.com/JerryRun/deskmeld/releases) 下载最新的 Windows x64 ZIP。完整解压后运行 `DeskMeld.exe`，保留同目录的 `DeskMeld.exe.config` 和 `runtime` 文件夹。

运行要求：

- Windows 10 1809 或更新版本，或 Windows 11
- 64 位 .NET Framework 4.8
- 打开网页窗格需要 Microsoft Edge 或 Google Chrome
- 打开 WSL 窗格需要已启用 WSL 并安装至少一个 Linux 发行版

### 2. 新建标签页

点击顶部标签栏的 **＋**，选择 Edge、Chrome、PowerShell 或 WSL，然后填写网页地址或工作目录。

- 选择 Edge 或 Chrome 时，左侧会显示该浏览器当前用户资料的收藏夹。
- 选择 PowerShell 时，左侧会显示本机 [Floe](https://github.com/JerryRun/floe) 配置中的 SSH 会话；点击会话可以直接在 DeskMeld 中打开终端并登录。
- 选择 WSL 时，可以从已安装发行版中选择系统，并指定 Linux 工作目录。

### 3. 拆分窗格

点击要拆分的窗格，从顶部下拉菜单或标签页右键菜单选择：

- **左右拆分当前窗格**
- **上下拆分当前窗格**

可以继续拆分任意窗格。拖动分隔线调整比例，双击分隔线恢复 50/50。

### 4. 移动窗口和标签

- 按 `Ctrl+Shift+N` 或从顶部菜单选择 **新建窗口**。
- 按住标签拖到另一个窗口的标签栏，可以移动整个标签。
- 把标签拖到桌面空白处，可以直接创建新窗口。
- 移走源窗口最后一个标签后，只关闭空窗口，不影响其他 DeskMeld 窗口。

### 5. 收藏常用布局

右击标签页，选择 **收藏标签页**。收藏会保存：

- 网页地址和普通/隐私模式
- PowerShell 或 WSL 工作目录
- WSL 发行版
- 分屏结构和比例

勾选收藏的 **启动时打开** 后，DeskMeld 下次启动会恢复该标签；没有启用任何启动收藏时，默认请求管理员权限并打开“管理员:PowerShell”。

## 与 [Floe](https://github.com/JerryRun/floe) 协作

[Floe](https://github.com/JerryRun/floe) 是 Windows 上的多服务器文件工作台；DeskMeld 负责承接其中的终端工作流。

| 联动功能 | DeskMeld 行为 |
| --- | --- |
| 从 [Floe](https://github.com/JerryRun/floe) 打开终端 | 在 DeskMeld 新标签页、当前窗格右侧或下方打开 PowerShell/SSH 会话 |
| 读取 [Floe](https://github.com/JerryRun/floe) 会话 | 直接读取 `%LOCALAPPDATA%\Floe\sessions.json` 和 `session.key`，Floe 不需要保持运行 |
| SSH 密码传递 | 密码只在点击会话时解密，通过当前用户专属命名管道和 `SSH_ASKPASS` 交给 OpenSSH |
| 标签和图标 | [Floe](https://github.com/JerryRun/floe) 会话标签显示会话名称和 Floe 图标 |
| 重启恢复 | 收藏后可以恢复终端工作目录和会话布局 |

在 [Floe](https://github.com/JerryRun/floe) 的托盘菜单中选择 **DeskMeld 设置**，指定 `DeskMeld.exe`，再将 SSH 默认终端设为 DeskMeld，即可从文件工作流一键进入 DeskMeld 终端。

相关链接：

- [Floe 项目主页](https://github.com/JerryRun/floe)
- [Floe Releases](https://github.com/JerryRun/floe/releases/latest)
- [Floe Issues](https://github.com/JerryRun/floe/issues)

## 命令与快捷键

| 默认快捷键 | 功能 |
| --- | --- |
| `Ctrl+Shift+P` | 打开命令面板 |
| `Ctrl+Shift+N` | 新建窗口 |
| `Ctrl+Shift+W` | 关闭当前窗格，最后逐级关闭标签页和窗口 |
| `Ctrl+Shift+T` | 新建工作区 |
| `Ctrl+Shift++` | 左右拆分当前窗格 |
| `Ctrl+Shift+Enter` | 打开当前工作区的网页聊天批量发送窗口 |

在命令面板中单击选中命令，按 Enter、双击或点击运行图标执行。选中命令后点击铅笔图标或按 F2，可以新增或修改快捷键。

终端快捷键：

| 操作 | 行为 |
| --- | --- |
| `Ctrl+C` | 有选区时复制；没有选区时中断当前命令 |
| `Ctrl+V` | 粘贴到 PowerShell 或 WSL |
| 选中文字 | 使用鼠标选择终端文本 |

## 升级与本地数据

DeskMeld 将收藏和设置保存在 `%LOCALAPPDATA%\DeskMeld`。首次运行时会迁移已知旧版收藏和设置，已有 DeskMeld 配置优先。

窗口位置、大小和标签结构会自动保存。标签是否在启动时恢复，仍由每个收藏的“启动时打开”选项决定。浏览器登录信息由浏览器自身管理；终端历史遵循 PowerShell 和 WSL 的配置。

DeskMeld 不保存 Floe 密码。读取 [Floe](https://github.com/JerryRun/floe) 会话时仅使用非敏感连接信息展示列表，密码只在用户主动打开会话时解密并短时传递。

## 兼容性与当前边界

DeskMeld 通过挂载浏览器启动窗口来提供网页窗格，浏览器弹窗、下载窗口和开发者工具可能单独打开。网页聊天批量发送依赖站点输入框结构，兼容性会随网站更新而变化。

- 当前提供 Windows x64 构建，界面以中文为主。
- 浏览器登录状态、扩展和隐私模式由 Edge/Chrome 自身管理。
- 打开 WSL 窗格要求系统已安装 WSL 和对应发行版。
- Agent 通知依赖终端程序输出标准 BEL/OSC 通知；DeskMeld 不解析具体对话内容。
- 跨窗口移动标签依赖同一个 DeskMeld 进程；退出最后窗口后进程结束。

## 从源码构建

在 Windows 上运行：

```bat
build.cmd
build.cmd test
```

首次构建会下载并校验终端依赖。构建输出为 `DeskMeld.exe`，打包和验收步骤见 [构建与验收](docs/BUILD.md)，版本变化见 [更新记录](CHANGELOG.md)。

生成发布 ZIP：

```bash
python tools/package-release.py release/DeskMeld-v0.5.3-win-x64.zip
```

## 反馈

如果你遇到网页嵌入、终端输入法、PowerShell/WSL、多窗口移动或 [Floe](https://github.com/JerryRun/floe) 联动问题，请在 [DeskMeld Issues](https://github.com/JerryRun/deskmeld/issues) 中反馈，并尽量提供：

- Windows 版本、浏览器版本和 WSL 发行版
- 问题发生前执行的步骤
- 是否有多个 DeskMeld 窗口或正在运行的 Agent
- 相关截图或错误信息

## License

DeskMeld 使用 [MIT License](LICENSE) 发布。随包分发的第三方组件适用各自的许可证，详见 [第三方组件](third-party/README.md)。
