# 第三方组件

终端显示复用 Windows Terminal 的 WPF/原生控件，使用 EasyWindowsTerminalControl 提供的 ConPTY API 包装。DeskMeld 自行管理伪控制台会话、输入输出管道、进程与 Job Object 的生命周期，不启动或挂载 Windows Terminal 应用。

| 包 | 固定版本 | 用途 |
| --- | --- | --- |
| EasyWindowsTerminalControl | 1.0.38 | ConPTY API 与管道包装 |
| CI.Microsoft.Terminal.Wpf | 1.25.260303002 | Windows Terminal WPF/原生显示控件的社区打包 |
| Microsoft.Windows.Console.ConPTY | 1.24.260710001 | ConPTY 原生运行时 |
| System.Memory | 4.6.3 | .NET Framework 兼容依赖 |
| System.Buffers | 4.6.1 | .NET Framework 兼容依赖 |
| System.Numerics.Vectors | 4.6.1 | .NET Framework 兼容依赖 |
| System.Runtime.CompilerServices.Unsafe | 6.1.2 | .NET Framework 兼容依赖 |

这些包声明使用 MIT 许可证。许可证及 Windows Terminal 的第三方声明随本目录分发。具体版权以各文件及包元数据为准。

`tools/RestoreTerminal.cs` 固定包版本和 SHA-512，直接从 NuGet 下载并校验，只提取 x64 所需文件。不需要安装 NuGet CLI 或 .NET SDK。构建缓存位于 `.packages`，可离线复用。

Windows Terminal 的嵌入式控件仍在演进，因此采用固定版本，并将终端集成隔离在 `DeskMeld.Terminal*.cs` 中。

## 标签页图标

标签页的浏览器、PowerShell、WSL、Floe 图标、消息铃铛和各类角标取自以下开源图标集，原始 SVG 文件保存在 `tab-icons`，通过 Iconify 接口下载：

| 图标 | 来源 | 许可证 |
| --- | --- | --- |
| Edge | [Remix Icon](https://remixicon.com) `edge-new-fill` | Apache 2.0 |
| Chrome | [SVG Logos](https://github.com/gilbarbara/logos) `chrome` | CC0 1.0 |
| PowerShell | [Devicon](https://devicon.dev) `powershell` | MIT |
| WSL（Linux 企鹅） | [Material Design Icons](https://pictogrammers.com/library/mdi/) `linux` | Apache 2.0 |
| Floe（终端窗口与 `>_` 提示符，表示历史 SSH 会话） | [Remix Icon](https://remixicon.com) `terminal-box-fill` | Apache 2.0 |
| 隐私模式网页的挂锁角标 | [Remix Icon](https://remixicon.com) `lock-2-fill` | Apache 2.0 |
| 管理员 PowerShell 的盾牌角标 | [Remix Icon](https://remixicon.com) `shield-check-fill` | Apache 2.0 |
| 终端消息铃铛（白色线条） | [Material Design Icons](https://pictogrammers.com/library/mdi/) `bell-outline` | Apache 2.0 |

GDI+ 不能绘制 SVG，因此 `tools/tab-icons.py` 把这些 SVG 的路径转换为贝塞尔曲线数据并生成 `DeskMeld.TabIconPaths.cs`，应用运行时不读取图标文件。为适应深色标签栏，部分形状的填充色做了替换。修改或替换图标后重新运行 `python3 tools/tab-icons.py`；加 `--preview <png>` 可以先预览效果。
