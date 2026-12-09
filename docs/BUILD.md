# 构建与发布

## 本地构建

在 Windows 10 1809+ / Windows 11 x64、.NET Framework 4.8 上运行 `build.cmd`。脚本使用系统编译器：

```text
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
```

输出文件为仓库根目录的 `DeskMeld.exe`。主界面使用 Windows Forms；终端通过 ElementHost 集成 Windows Terminal WPF 控件。首次构建运行 `tools/RestoreTerminal.cs`，从 NuGet 下载固定版本的依赖并校验 SHA-512；后续使用 `.packages` 缓存。运行时文件提取到 `runtime`，不需要 NuGet CLI 或 .NET SDK。

## 验证清单

发布前至少检查：

1. 程序启动后默认最大化，且不覆盖 Windows 任务栏。
2. 新建标签页和嵌套的左右/上下窗格后，浏览器无标题栏显示在窗格区域，并随窗格尺寸变化；移动、缩放和切换标签后，Chromium 自绘标题栏及外框仍不可见，网页内容区与窗格边缘对齐。
3. 拖动分隔条、方向键、Home、双击和右键比例菜单正常；关闭窗格后其兄弟子树填满区域，其他分屏比例保留。
4. 标签页右键菜单的重命名、收藏和关闭操作正常。
5. 命令面板可打开、失去焦点自动关闭，并能保存快捷键。
6. 批量提问框不出现在任务栏，空消息时发送按钮禁用。
7. 至少用三个浏览器窗格验证批量输入、提交和主窗口焦点恢复。
8. 关闭主窗口后，DeskMeld 挂载的浏览器窗口不会逐个闪回桌面。
9. 验证只收藏及收藏后开启启动恢复。取消收藏后，该标签退出启动恢复，且“启动时打开”不可选。存在窗口会话文件时也必须以收藏的“启动时打开”设置决定启动标签。关闭全局启动恢复开关后，重启程序不应恢复任何普通标签，并应请求管理员权限打开“管理员:PowerShell”。
10. 验证嵌入后所有窗格的网页点击、Ctrl+C/Ctrl+V 和中文输入法候选框位置；不得通过 PostMessage 伪造普通输入事件。编译成功或英文粘贴通过不能视为中文输入法验证通过。

11. 验证新建面板的 Edge、Chrome、PowerShell 选项以及窄窗格内的滚动。
12. 验证两种浏览器的普通/隐私模式实际隔离会话，隐私窗格不自动写入网址收藏；显式收藏可恢复隐私选项。
13. 验证 PowerShell 启动目录、提示符、ANSI 颜色、光标重绘、滚动、选择、复制粘贴、Ctrl+C、中英文输入；切换工作区后运行中的命令仍继续。
14. 验证终端 `exit`、关闭窗格和主窗口关闭三条退出路径，确认 PowerShell 和其子进程均退出。
15. 验证旧配置中的纵向标签设置在启动时被忽略，以及顶部标签栏在窗口缩小时保持可用。
16. 验证收藏保存和恢复混合布局、终端目录、分屏比例，旧版平铺收藏仍均分恢复。
17. 验证多个窗口共享收藏和快捷键。关闭一个窗口不会结束其他窗口，最后关闭一个窗口后进程退出。
18. 验证拖动标签到另一个窗口后网页不刷新、PowerShell/WSL 命令继续运行。移走源窗口最后一个标签后源窗口关闭，目标窗口保持运行。
19. 跨窗口移动标签后再次验证浏览器点击、终端键盘焦点和中文输入法候选框。正在启动的新建窗格移动后应在目标窗口继续完成启动。
20. 拖动窗口内唯一标签到桌面空白处，确认创建新窗口并关闭源窗口。重启 DeskMeld 后确认窗口位置和大小恢复，启动标签仍按收藏设置执行。
21. 新建浏览器标签后确认标题随页面标题变化；PowerShell、Floe 会话和 WSL 分别显示 PowerShell 类型、会话名称和发行版名称，并显示对应内置图标。管理员 PowerShell 应带盾牌角标。手动重命名后不应被自动标题覆盖。
22. 最大化窗口后按住顶部标题栏拖动，确认先恢复普通尺寸并继续移动。验证 `Ctrl+Shift+W` 先关闭当前窗格，再逐级关闭标签页和窗口。存在多个顶层窗口时应用继续运行。

Chromium 的原生输入焦点应由浏览器 `Chrome_WidgetWin_1` 窗口接收。`Chrome_RenderWidgetHostHWND` 是网页的辅助 HWND，不能因为它覆盖网页区域就对它调用 `SetFocus`；这会绕开浏览器绑定的输入法上下文，导致拼音在独立组合窗口中显示、候选框退回左上角。网页中的具体输入框仍由浏览器处理真实鼠标点击来选择。

同一 Chromium UI 线程的不同浏览器窗口共享 TSF 状态，仅切换 Win32 焦点不足以恢复之前窗格的输入法文档。焦点转入窗格时，程序补充浏览器的失活/激活生命周期：仅在处理激活消息时临时清除 `WS_CHILD`，让 Chromium 处理它原本会忽略的 `WM_ACTIVATE`，随后恢复嵌入样式；不解除父子关系、不显示标题栏、不改变窗格布局。鼠标钩子使用独立消息线程，只将点击位置投递给主窗口，避免跨进程焦点操作或 UI Automation 阻塞导致钩子超时失效。

输入法回归需要在多个窗格分别测试 `input`、`textarea` 和 `contenteditable`：键入拼音后先检查候选框紧邻当前光标，再选择候选词并确认中文写入网页。随后切换标签页、移动主窗口、让其他应用获取焦点后点击网页，重复检查。记录使用的浏览器和输入法，不能将一种输入法的通过结果视为所有输入法均通过。

挂载的 Chromium 窗口设置 `WS_EX_NOACTIVATE`，避免网页辅助 HWND 的 `WM_MOUSEACTIVATE` 再次激活 WinForms 主窗口并抢走浏览器焦点；窗格点击的焦点切换由程序统一处理，关闭时恢复原始扩展样式。回归必须包含在同一窗格内连续输入、Enter 提交后重建并聚焦输入框、再次点击原输入框、Ctrl+A/Ctrl+C/Ctrl+V，不能每轮通过切换到其他窗格恢复焦点后再验证。

## 发布包

运行 `build.cmd` 后，从仓库根目录执行 `python tools/package-release.py` 生成 ZIP 和 SHA-256 校验文件。可传入 ZIP 路径自定义文件名。打包会检查所有终端运行库都存在，再校验 ZIP 内容。

发布包至少包含：

```text
DeskMeld.exe
DeskMeld.ico
DeskMeld.exe.config
runtime/
third-party/
LICENSE
README.md
docs/
```

发布包不包含用户的 `%LOCALAPPDATA%\DeskMeld` 数据，也不包含浏览器配置文件、登录信息或聊天记录。

版本号采用 `vMAJOR.MINOR.PATCH`。DeskMeld 自 `v0.2.0` 起使用当前名称。窗口挂载和批量发送仍受浏览器更新及网站结构影响。

## 自动验证

```bat
build.cmd test
build.cmd test --context-smoke
build.cmd test --feedback --browsers
build.cmd test --restore-browser
build.cmd test --terminal-keys
build.cmd test --terminal-clipboard
build.cmd test --wsl
build.cmd test --notifications
build.cmd test --floe
```

测试在独立临时配置下运行。基础测试验证配置迁移、迁移失败重试、删除旧配置、布局和 XML 兼容、多窗口共享收藏与设置、工作区跨窗口转移、启动中标签转移、窗口会话持久化及窗口生命周期，以及真实 ConPTY PowerShell 输入输出、缩放和自然退出。`--ui` 验证终端生命周期、标签页菜单和快捷键编辑。`--browsers` 启动独立临时浏览器配置，在本地测试页面验证 Cookie 隔离、Unicode 网页内容、窗口挂载和缩放。

`--context-smoke` 在独立测试进程中启动 `ApplicationContext` 和两个窗口，验证关闭一个窗口后消息循环继续运行，关闭最后一个窗口后正常退出。

`--restore-browser` 在 Edge 和 Chrome 已运行的情况下恢复收藏，同时打开一个独立浏览器窗口，检查它不会被误挂载，并核对收藏标签顺序、保存的嵌套布局、每个窗格的网页、标签切换时的可见性和隐私 Cookie 隔离。还会验证启动超时后才出现的临时窗会被关闭。

`--terminal-keys` 在前台测试窗口通过 Windows 键盘消息验证导航键、编辑键、部分功能键和组合键能到达 ConPTY，同时检查命令面板快捷键以及 PowerShell 的补全和光标编辑。

`--terminal-clipboard` 需要前台桌面和装有 Bash 的 WSL 发行版。它通过鼠标选区和真实按键验证 PowerShell 与 WSL 的复制、Unicode 粘贴和 Ctrl+C 中断，还检查 Bash 的多行粘贴在按 Enter 后执行。

`--wsl` 需要安装 WSL 和可交互的 Linux 发行版。它验证多个创建面板共用启动时查询的发行版列表、在指定目录运行 WSL 命令，以及在启动时恢复收藏的发行版和目录。

`--notifications` 验证 Codex 使用的 OSC 777/OSC 9 通知与裸响铃的流式解析、Chrome/Edge 收藏夹 JSON（含嵌套文件夹）解析、文件时间戳缓存失效，以及缓存命中时新窗格立即显示收藏。

`--floe` 验证 Floe 启动请求、Floe 会话 JSON 与全局缓存、AES-256-GCM 密码解密、keepalive/端口/私钥参数、askpass 命名管道，以及 PowerShell 创建面板左侧的 Floe 会话列表。若本机存在 `%LOCALAPPDATA%\Floe`，还会用真实配置验证读取和解密路径。

已在本次开发的 Windows 主机上通过 `build.cmd test --feedback --browsers`：基础 33 个断言、选中窗格边缘/布局专项断言、24 轮终端标签关闭压力测试，以及 Edge/Chrome 普通与隐私会话隔离、窗口嵌入验证。系统崩溃日志显示此前的终端销毁焦点回调崩溃时间为 21:50；修复后 24 轮压力测试未产生新的崩溃事件。浏览器日志中的 Chromium 系统组件警告不作为网站兼容性通过的证据。

自动验证没有模拟真实中文输入法选词、键盘选择文本、混合 DPI 或大量第三方 TUI 应用；这些仍按上面的清单人工验收。DevTools 写入 Unicode 网页内容不等同于中文输入法通过。

## 终端实现

显示控件与 ConPTY API 包装来自固定版本的第三方组件，详见 `third-party/README.md`。DeskMeld 的进程适配层向 `CreateProcessW` 传递完整的 `STARTUPINFOEX`，显式避免继承父控制台的标准输入输出，并使用 Job Object 管理终端子进程。连接层关闭父进程不再需要的管道端，在子进程退出时关闭伪控制台并排空输出，避免退出后管道始终不产生 EOF。

## 界面与关闭压力回归

```bat
build.cmd test --feedback
```

此回归会检查高亮线只覆盖与选中窗格接壤的边、外缘不高亮、卡片无悬空滚动条、标签数量增加和窗口变窄时标题自动收缩、工具入口保持固定可见、终端滚动条只在产生回滚后出现，并连续执行 24 次终端启动/输出/工作区切换/标签关闭。压力测试运行后会核对终端任务已结束，且没有未处理的 .NET 崩溃。
