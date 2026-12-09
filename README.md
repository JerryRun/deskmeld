# DeskMeld

DeskMeld 是一个 Windows 工作台。它把常用网页、PowerShell 和 WSL 放进可按任务组织的标签页，并允许在多个窗口之间移动整组窗格。

例如，可以把项目文档、运维后台和 PowerShell 放在同一标签页，把日常办公网页放在另一个标签页。标签名称会显示当前网站标题、PowerShell 类型、Floe 会话名称或 WSL 发行版名称。窗口之间可以拖动标签页，移动后的网页和终端继续保留当前运行状态。收藏常用布局后，下次可以直接打开整组窗格。

## 获取与运行

在 [GitHub Releases](https://github.com/JerryRun/deskmeld/releases) 查找 DeskMeld 的 Windows x64 ZIP。完整解压后运行 `DeskMeld.exe`，保留同目录的 `DeskMeld.exe.config` 和 `runtime` 文件夹。也可以从源码构建。

运行需要 .NET Framework 4.8 和 64 位 Windows（Windows 10 1809 或更新版本，或 Windows 11）。打开网页窗格需要安装 Microsoft Edge 或 Google Chrome。

## 使用工作区

1. 点击顶部标签栏的 **＋** 新建工作区，选择 Edge、Chrome、PowerShell 或 WSL，填入网页地址或工作目录。选择 Edge 或 Chrome 时，左侧会读取该浏览器当前用户资料的收藏夹；点击收藏项会把网址填入网页地址。选择 PowerShell 时，左侧显示本机 Floe 配置中的 Floe 会话，点击会话即可在 DeskMeld 中打开终端并自动登录；新建窗格卡片下方提供 Floe 的 GitHub 仓库链接。
2. 从顶部下拉菜单选择**新建窗口**，或按 `Ctrl+Shift+N` 打开另一个 DeskMeld 窗口。按住一个标签并拖到另一个窗口的标签栏，可以移动该标签及其全部窗格。也可以把标签拖到桌面空白处新建窗口。正在启动的标签同样可以移动。移走源窗口最后一个标签后，该窗口关闭，其他窗口继续运行。按 `Ctrl+Shift+W` 先关闭当前窗格。当前标签页只剩一个窗格时关闭标签页，只有最后一个标签页关闭后才关闭顶层窗口。
3. 点击要拆分的窗格，从顶部下拉菜单或标签页右键菜单选择**左右拆分当前窗格**或**上下拆分当前窗格**。可以继续拆分任一窗格，拖动分隔线调整大小，双击分隔线恢复均分。窗口最大化时按住顶部空白标题栏拖动，会先恢复到普通尺寸，再继续移动窗口。
4. 右击标签页，选择**收藏标签页**来保存网页地址、浏览模式、终端工作目录和分屏比例。已收藏的标签可以单独勾选**启动时打开**。取消收藏也会取消该标签的启动恢复。

普通网页窗格沿用已安装浏览器的登录状态，隐私窗格使用浏览器自身的隐私会话。切换工作区时，运行中的 PowerShell 会话会继续执行。

打开 WSL 窗格需要 Windows 已启用 WSL 并装有 Linux 发行版。在新建窗格中选择 **WSL**，下拉列表使用 DeskMeld 启动时读取的已安装发行版，并预选第一项。安装或移除发行版后，重启 DeskMeld 可更新列表。Linux 工作目录默认使用该用户的主目录。收藏会记住所选发行版和工作目录。

在 PowerShell 或 WSL 窗格中，选中文字后按 **Ctrl+C** 复制，按 **Ctrl+V** 粘贴。没有选区时，**Ctrl+C** 仍可中断当前命令。

在 PowerShell 或 WSL 窗格中运行 Codex CLI 时，任务完成或需要你介入的通知会让对应标签页显示消息图标并播放提示音。切换到该标签页后消息图标清除。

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

## 从 Floe 打开终端

在 [Floe](https://github.com/JerryRun/floe) 的托盘菜单中打开 **DeskMeld 设置**，选择 `DeskMeld.exe`，再将 SSH 默认终端设为 DeskMeld。Floe 可以在 DeskMeld 的新标签页、当前窗格右侧或下方打开 PowerShell 和 SSH 会话。SSH 认证沿用 Floe 会话中的配置。

DeskMeld 的新建窗格也会直接读取 `%LOCALAPPDATA%\Floe\sessions.json` 和 `session.key`，因此 Floe 不需要保持运行。列表只包含非敏感连接信息；密码仅在点击会话时解密，并通过当前用户专属的本地命名管道交给 OpenSSH，不会出现在 DeskMeld 配置、启动脚本或命令行中。

## 升级与本地数据

DeskMeld 将收藏和设置保存在 `%LOCALAPPDATA%\DeskMeld`。首次运行时会迁移已知的旧版收藏和设置。已有 DeskMeld 配置优先，迁移完成后会移除已处理的旧配置文件。

工作区收藏恢复的是启动网址、终端工作目录和布局。是否在启动时打开由每个收藏标签的“启动时打开”选项决定。DeskMeld 会保存窗口位置和大小，并在下次启动时复用，但不会绕过收藏设置恢复其他标签。没有启用任何启动收藏时，DeskMeld 会请求管理员权限并以“管理员:PowerShell”启动。浏览器登录信息由浏览器管理，终端历史遵循 PowerShell 的配置。

## 从源码构建

在 Windows 上运行以下命令。首次构建会下载并校验终端依赖。

```bat
build.cmd
build.cmd test
```

构建输出为 `DeskMeld.exe`。打包和测试选项见 [构建与验收](docs/BUILD.md)，版本变化见 [更新记录](CHANGELOG.md)。

## 兼容性与许可

DeskMeld 在窗格中挂载新启动的浏览器窗口。窗口间标签拖拽在同一 DeskMeld 进程内完成，网页和终端不需要重新启动。浏览器弹窗、下载窗口和开发者工具可能单独打开。网页聊天批量发送依赖站点的输入框结构，兼容性因网站而异。

DeskMeld 采用 [MIT 许可证](LICENSE)。随包分发的第三方组件适用各自的许可证，详见 [第三方组件](third-party/README.md)。
