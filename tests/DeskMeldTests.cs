using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml.Serialization;
using EasyWindowsTerminalControl;

internal static class DeskMeldTests
{
    private sealed class PumpSynchronizationContext : SynchronizationContext
    {
        private readonly Queue<Action> pending = new Queue<Action>();
        public override void Post(SendOrPostCallback callback, object state)
        {
            lock (pending) pending.Enqueue(delegate { callback(state); });
        }
        public override void Send(SendOrPostCallback callback, object state) { callback(state); }
        public void Pump()
        {
            while (true)
            {
                Action action;
                lock (pending)
                {
                    if (pending.Count == 0) break;
                    action = pending.Dequeue();
                }
                action();
            }
        }
    }

    private static string root;
    private static int assertions;
    [STAThread] private static int Main(string[] args)
    {
        if (args.Contains("--askpass-probe")) return SshAskPassChannel.Run(args);
        if (IsFakeSshInvocation()) return RunFakeSsh();
        if (args.Contains("--keyboard-probe")) return ReadTerminalKeys();
        if (args.Contains("--context-smoke")) return ApplicationContextSmoke();
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        NativeMethods.SetDllDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "runtime"));
        root = Path.Combine(Path.GetTempPath(), "DeskMeld-tests-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            if (args.Contains("--terminal-clipboard"))
            {
                var previous = Clipboard.GetDataObject();
                try
                {
                    Run("PowerShell terminal clipboard", PowerShellClipboard);
                    Run("WSL terminal clipboard", WslClipboard);
                }
                finally
                {
                    if (previous == null) Clipboard.Clear();
                    else Clipboard.SetDataObject(previous, true);
                }
                Console.WriteLine("PASS: " + assertions + " assertions");
                return 0;
            }
            if (args.Contains("--wsl"))
            {
                Run("WSL terminal and favorite restore", WslTerminal);
                Console.WriteLine("PASS: " + assertions + " assertions");
                return 0;
            }
        if (args.Contains("--notifications"))
        {
            Run("Terminal notifications and browser bookmarks", NotificationsAndBookmarks);
            Run("Browser bookmark cache", BookmarkCache);
            Run("Cached bookmarks show immediately", CachedBookmarksShowImmediately);
            Run("Terminal attention event", TerminalAttention);
            Console.WriteLine("PASS: " + assertions + " assertions");
            return 0;
        }
            if (args.Contains("--terminal-keys"))
            {
                Run("Native terminal keyboard input", TerminalKeyboard);
                Run("PowerShell terminal command editing", PowerShellEditing);
                Console.WriteLine("PASS: " + assertions + " assertions");
                return 0;
            }
            if (args.Contains("--restore-browser"))
            {
                Run("Browser startup restore", () => BrowserSmoke.Run(NewRoot("restore-browser"), true));
                return 0;
            }
            if (args.Contains("--gateway"))
            {
                Run("Approval gateway connection, token visibility and repeated clicks", () => FeedbackRegression.ApprovalGateway(NewRoot("approvals-popup")));
                return 0;
            }
            if (args.Contains("--menus"))
            {
                Run("Independent favorite and startup options", MainWindow);
                Run("Editing a command shortcut", CommandShortcut);
                Run("Title bar clicks and dragging", TitleBarClicks);
                Console.WriteLine("PASS: " + assertions + " assertions");
                return 0;
            }
            if (args.Contains("--floe"))
            {
                Run("Floe terminal launch", FloeTerminalLaunch);
                Run("Floe SSH configuration and password", FloeSshConfiguration);
                Run("Floe SSH askpass pipe", FloeSshAskPass);
                Run("Floe SSH launcher list", FloeSshLauncherList);
                Run("Live Floe SSH configuration", FloeSshLiveConfiguration);
                Run("Floe SSH end-to-end launch", FloeSshEndToEndLaunch);
                Run("Live Floe SSH session launch", FloeSshLiveSessionLaunch);
                Run("Terminal host startup", TerminalHostStartup);
                Run("Saved workspace launch", SavedWorkspaceLaunch);
                Console.WriteLine("PASS: " + assertions + " assertions");
                return 0;
            }
            Run("Configuration migration", Migration);
            Run("Migration retry and cleanup", MigrationRetry);
            Run("Nested layout and XML roundtrip", Layout);
            Run("Malformed and legacy layouts", InvalidLayout);
            Run("Windows PowerShell font preferences", FontPreferences);
            Run("DeskMeld launch request validation", TerminalLaunchArguments);
            Run("ConPTY PowerShell output and resize", Pty);
            Run("Single-process multiple windows", MultiWindow);
            if (args.Contains("--ui"))
            {
                Run("Embedded terminal lifecycle", TerminalLifecycle);
                Run("Terminal cross-window transfer", TerminalCrossWindow);
                Run("Tab drag between windows", TabDragBetweenWindows);
                Run("Tab drag outside creates a window", TabDragOutsideCreatesWindow);
                Run("Maximized window restores for drag", MaximizedWindowRestoresForDrag);
                Run("Close-pane shortcut cascade", ClosePaneShortcutCascade);
                Run("Tab selection focuses terminal", TabClickFocusesTerminal);
                Run("Independent favorite and startup options", MainWindow);
                Run("Editing a command shortcut", CommandShortcut);
            }
            if (args.Contains("--feedback"))
            {
                Run("Pane selection borders", FeedbackRegression.Borders);
                Run("Initial PowerShell icon", FeedbackRegression.InitialPowerShellTab);
                Run("Drag-out window preparation", FeedbackRegression.DropWindowIsPreparedBeforeShown);
                Run("Tabs and creation UI", () => FeedbackRegression.TabsAndLauncher(root));
                Run("Terminal scrollbar", () => FeedbackRegression.Scrollbar(root));
                Run("Terminal close stress", () => FeedbackRegression.CloseStress(root));
            }
            if (args.Contains("--browsers")) Run("Browser privacy and embedding", () => BrowserSmoke.Run(NewRoot("browsers")));
            Console.WriteLine("PASS: " + assertions + " assertions"); return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally
        {
            try { foreach (var file in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal); Directory.Delete(root, true); } catch { }
        }
    }
    private static int ApplicationContextSmoke()
    {
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        NativeMethods.SetDllDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "runtime"));
        var directory = Path.Combine(Path.GetTempPath(), "DeskMeld-context-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(directory);
        try
        {
            typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, directory);
            using (var runtime = new DeskMeldRuntime())
            using (var context = new DeskMeldApplicationContext(runtime))
            {
                var first = new MainForm(runtime, WindowLaunchMode.Primary, false, (browser, arguments) => { }, 1000);
                var second = new MainForm(runtime, WindowLaunchMode.Secondary, false, (browser, arguments) => { }, 1000);
                first.Show(); second.Show();
                bool survivedFirstClose = false;
                using (var timer = new System.Windows.Forms.Timer { Interval = 250 })
                {
                    timer.Tick += delegate
                    {
                        timer.Stop();
                        var keyHandler = typeof(MainForm).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic);
                        keyHandler.Invoke(first, new object[] { new Message(), Keys.Control | Keys.Shift | Keys.W });
                        Application.DoEvents();
                        survivedFirstClose = runtime.WindowCount == 1 && !second.IsDisposed;
                        if (!survivedFirstClose) return;
                        second.Close();
                    };
                    timer.Start();
                    Application.Run(context);
                }
                if (!survivedFirstClose || runtime.WindowCount != 0) return 1;
            }
            Console.WriteLine("PASS application context multi-window lifecycle");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { try { Directory.Delete(directory, true); } catch { } }
    }

    private static void Run(string label, Action test) { test(); Console.WriteLine("PASS " + label); }
    private static void FontPreferences()
    {
        var font = TerminalPreferences.ReadFontSettings(@"{
          // Settings copied from a Terminal with a different default shell.
          ""defaultProfile"": ""wsl"", ""backgroundImage"": ""https://example.org/a/*b*/"",
          ""profiles"": { ""defaults"": {""font"": {""face"": ""Consolas"", ""size"": 13,}},
            ""list"": [ {""guid"":""wsl"",""font"":{""face"":""Other Font"",""size"":20}},
              {""guid"":""ps"", ""commandline"":""powershell.exe -NoLogo"", ""font"":{""size"":14,}}, ]},}");
        Check(font.Item1 == "Consolas" && font.Item2 == 14, "Inherit defaults then Windows PowerShell overrides, without using WSL settings");
        font = TerminalPreferences.ReadFontSettings(@"{""profiles"":{""list"":[{""guid"":""{61c54bbd-c2c6-5271-96e7-009a87ff44bf}"",""fontFace"":""Cascadia Code"",""fontSize"":16}]}}");
        Check(font.Item1 == "Cascadia Code" && font.Item2 == 16, "Recognize built-in PowerShell profile and legacy font settings");
    }
    private static void NotificationsAndBookmarks()
    {
        var parser = new TerminalNotificationParser();
        var first = parser.Feed("\x1b]777;noti");
        var second = parser.Feed("fy;Codex;Task complete\x07");
        Check(first.Count == 0, "Split OSC notification waits for the terminator");
        Check(second.Count == 1 && second[0].Title == "Codex" && second[0].Message == "Task complete" && !second[0].IsBell, "Codex OSC notification is detected");
        var bell = parser.Feed("done\a");
        Check(bell.Count == 1 && bell[0].IsBell, "A bare terminal bell is detected");
        Check(parser.Feed("\x1b]0;window title\x07").Count == 0, "Window title OSC is not a notification");
        Check(parser.Feed("\x1b]9;4;1;50\x07").Count == 0, "Taskbar progress OSC is not a notification");
        Check(parser.Feed("\x1b]9;ready\x07").Count == 1, "OSC 9 notification is detected");

        var roots = BrowserBookmarks.ParseProfile(@"{
          ""roots"": {
            ""bookmark_bar"": { ""type"": ""folder"", ""name"": ""收藏夹栏"", ""children"": [
              { ""type"": ""url"", ""name"": ""GitHub"", ""url"": ""https://github.com/"" },
              { ""type"": ""folder"", ""name"": ""工具"", ""children"": [
                { ""type"": ""url"", ""name"": ""Codex"", ""url"": ""https://chatgpt.com/codex"" } ] } ] },
            ""other"": { ""type"": ""folder"", ""name"": ""其他收藏夹"", ""children"": [] }
          } }");
        Check(roots.Count == 2 && roots[0].Name == "收藏夹栏" && roots[0].Children.Count == 2, "Browser bookmark roots are parsed");
        Check(roots[0].Children[1].Children[0].Url == "https://chatgpt.com/codex", "Nested browser bookmarks are parsed");

        using (var form = new Form { Width = 900, Height = 640, ShowInTaskbar = false })
        using (var launcher = new BrowserLauncherTile(Task.FromResult(new string[0])) { Dock = DockStyle.Fill })
        {
            form.Controls.Add(launcher); form.Show();
            var hint = (Label)typeof(BrowserLauncherTile).GetField("bookmarkHint", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(launcher);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 15000 && hint.Text == "正在读取收藏夹…") { Application.DoEvents(); Thread.Sleep(20); }
            Check(hint.Text != "正在读取收藏夹…", "Browser bookmark loading finishes asynchronously");
            launcher.Dock = DockStyle.None; launcher.Size = new Size(300, 620); launcher.PerformLayout();
            Check(launcher.Controls[0].Width <= launcher.ClientSize.Width, "Bookmark panel keeps the creation card inside a narrow pane");
            form.Close();
        }
    }
    private static void TerminalAttention()
    {
        var shell = Path.Combine(Environment.GetEnvironmentVariable("ProgramFiles") ?? "", "PowerShell", "7", "pwsh.exe");
        if (!File.Exists(shell)) shell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var command = "\"" + shell + "\" -NoLogo -NoProfile -Command \"[Console]::Out.Write([char]27 + ']777;notify;Codex;Task complete' + [char]7); Start-Sleep -Milliseconds 500\"";
        using (var form = new Form { Width = 760, Height = 420, ShowInTaskbar = false })
        using (var tile = new TerminalTile(root, command) { Dock = DockStyle.Fill })
        {
            var notifications = new List<TerminalNotification>();
            tile.Attention += delegate(TerminalNotification notification) { lock (notifications) notifications.Add(notification); };
            form.Controls.Add(tile); form.Show();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 15000) { lock (notifications) if (notifications.Count > 0) break; Application.DoEvents(); Thread.Sleep(20); }
            TerminalNotification received;
            lock (notifications) received = notifications.Count > 0 ? notifications[0] : null;
            Check(received != null && received.Title == "Codex" && received.Message == "Task complete", "Codex notification reaches the terminal pane event");
            form.Close();
        }
    }
    private static void BookmarkCache()
    {
        var directory = NewRoot("bookmark-cache"); var profile = Path.Combine(directory, "Default"); Directory.CreateDirectory(profile);
        var bookmarks = Path.Combine(profile, "Bookmarks");
        File.WriteAllText(bookmarks, @"{
          ""roots"": { ""bookmark_bar"": { ""type"": ""folder"", ""name"": ""收藏夹栏"", ""children"": [
            { ""type"": ""url"", ""name"": ""One"", ""url"": ""https://example.org/one"" } ] } } }");
        BrowserBookmarks.ClearCache();
        var first = BrowserBookmarks.LoadFrom(directory, "bookmark-cache-test");
        var second = BrowserBookmarks.LoadFrom(directory, "bookmark-cache-test");
        Check(ReferenceEquals(first, second) && first.Count == 1, "Repeated bookmark loads reuse the cached model");
        File.WriteAllText(bookmarks, @"{
          ""roots"": { ""bookmark_bar"": { ""type"": ""folder"", ""name"": ""收藏夹栏"", ""children"": [
            { ""type"": ""url"", ""name"": ""One"", ""url"": ""https://example.org/one"" },
            { ""type"": ""url"", ""name"": ""Two"", ""url"": ""https://example.org/two"" } ] } } }");
        File.SetLastWriteTimeUtc(bookmarks, DateTime.UtcNow.AddMinutes(1));
        var third = BrowserBookmarks.LoadFrom(directory, "bookmark-cache-test");
        Check(!ReferenceEquals(first, third) && third[0].Children.Count == 2, "Changed bookmark files invalidate the cache");
    }
    private static void CachedBookmarksShowImmediately()
    {
        var cached = BrowserBookmarks.Load("msedge");
        if (cached.Count == 0) return;
        using (var launcher = new BrowserLauncherTile(Task.FromResult(new string[0])))
        {
            var hint = (Label)typeof(BrowserLauncherTile).GetField("bookmarkHint", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(launcher);
            Check(hint.Text.Contains("个网址") && hint.Text != "正在读取收藏夹…", "Cached bookmarks are displayed without another read");
        }
    }
    private static void TerminalLaunchArguments()
    {
        var script = Path.Combine(NewRoot("launch"), "ssh helper.ps1");
        File.WriteAllText(script, "Write-Host 'ready'");
        var request = TerminalLaunch.Parse(new[] { TerminalLaunch.Option, "split-down", "test server", root, TerminalLaunch.DefaultShell, script });
        Check(request.Placement == "split-down" && request.Title == "test server", "Preserve the requested pane placement and title");
        Check(request.WorkingDirectory == root && request.Command.Contains("-NoExit -ExecutionPolicy Bypass -File"), "Run the trusted SSH helper in the requested directory");
        Check(request.Command.Contains("\"" + script + "\""), "Quote helper paths containing spaces");
        bool invalidPlacement = false;
        try { TerminalLaunch.Parse(new[] { TerminalLaunch.Option, "tab-right", "x", root, TerminalLaunch.DefaultShell, "" }); }
        catch (ArgumentException) { invalidPlacement = true; }
        Check(invalidPlacement, "Reject unsupported placement values");
    }
    private static void Check(bool value, string message) { assertions++; if (!value) throw new Exception(message); }
    private static string NewRoot(string name) { var path = Path.Combine(root, name); Directory.CreateDirectory(path); return path; }
    private static void Migration()
    {
        var path = NewRoot("migration"); var old = Path.Combine(path, "AgentDock"); var current = Path.Combine(path, "DeskMeld"); Directory.CreateDirectory(old);
        File.WriteAllText(Path.Combine(old, "favorites.txt"), "测试收藏|https://example.org/");
        File.WriteAllText(Path.Combine(old, "workspaces.xml"), "<saved-layout />"); File.WriteAllText(Path.Combine(old, "settings.txt"), "123\n456\nFalse");
        AppConfiguration.MigrateLegacyConfiguration(path);
        Check(!Directory.Exists(old), "Empty legacy directory must be removed");
        Check(File.ReadAllText(Path.Combine(current, "favorites.txt")).Contains("测试收藏"), "Unicode favorites must survive");
        Check(File.Exists(Path.Combine(current, "workspaces.xml")), "Workspace configuration must migrate");
        Check(File.ReadAllText(Path.Combine(current, "settings.txt")).EndsWith("False"), "Settings must survive");
        File.WriteAllText(Path.Combine(current, "favorites.txt"), "new favorites"); Directory.CreateDirectory(old);
        File.WriteAllText(Path.Combine(old, "favorites.txt"), "outdated"); File.WriteAllText(Path.Combine(old, "keep.me"), "unrelated");
        AppConfiguration.MigrateLegacyConfiguration(path);
        Check(File.ReadAllText(Path.Combine(current, "favorites.txt")) == "new favorites", "Do not overwrite new settings");
        Check(!File.Exists(Path.Combine(old, "favorites.txt")) && File.Exists(Path.Combine(old, "keep.me")), "Clean known files only");
        File.Delete(Path.Combine(current, "favorites.txt")); File.WriteAllText(Path.Combine(old, "favorites.txt"), "outdated");
        AppConfiguration.MigrateLegacyConfiguration(path);
        Check(!File.Exists(Path.Combine(current, "favorites.txt")), "One-time migration must not resurrect deleted data");
    }
    private static void MigrationRetry()
    {
        var path = NewRoot("retry"); var old = Path.Combine(path, "AgentDock"); var current = Path.Combine(path, "DeskMeld");
        Directory.CreateDirectory(old); Directory.CreateDirectory(Path.Combine(current, "settings.txt"));
        File.WriteAllText(Path.Combine(old, "favorites.txt"), "first"); File.WriteAllText(Path.Combine(old, "settings.txt"), "settings");
        bool failed = false;
        try { AppConfiguration.MigrateLegacyConfiguration(path); } catch (IOException) { failed = true; }
        Check(failed, "Interrupted migration should report failure");
        Check(File.Exists(Path.Combine(old, "favorites.txt")), "No cleanup before all copies succeed");
        Check(!File.Exists(Path.Combine(current, ".migrated-AgentDock")), "Do not mark failed copy complete");
        Check(Directory.GetFiles(current, "*.tmp").Length == 0, "Temporary copies must be cleaned");
        Directory.Delete(Path.Combine(current, "settings.txt"));
        File.WriteAllText(Path.Combine(current, "favorites.txt"), "current");
        AppConfiguration.MigrateLegacyConfiguration(path);
        Check(File.ReadAllText(Path.Combine(current, "favorites.txt")) == "current", "Retry preserves current data");
        Check(!Directory.Exists(old) && File.ReadAllText(Path.Combine(current, "settings.txt")) == "settings", "Retry must complete");
        var intermediate = Path.Combine(path, "WebPane"); Directory.CreateDirectory(intermediate); File.WriteAllText(Path.Combine(intermediate, "favorites.txt"), "intermediate");
        AppConfiguration.MigrateLegacyConfiguration(path);
        Check(!Directory.Exists(intermediate), "Intermediate product configuration must be cleaned");
    }
    private static Workspace ThreePanes(out Panel a, out Panel b, out Panel c)
    {
        var workspace = new Workspace("Test") { Size = new Size(1000, 600), Dock = DockStyle.None };
        a = new Panel(); b = new Panel(); c = new Panel();
        workspace.AddPane(a); workspace.AddPane(b); workspace.AddPane(c, PaneSplitDirection.TopBottom);
        return workspace;
    }
    private static void Layout()
    {
        Panel a, b, c;
        using (var w = ThreePanes(out a, out b, out c))
        {
            Check(a.Left == 0 && a.Height == 600, "Left leaf spans full height");
            Check(b.Left == c.Left && b.Bottom < c.Top, "Right subtree stacks vertically");
            Check(a.Right < b.Left && c.Right == 1000 && c.Bottom == 600, "No overlaps or outer gutters");
            var saved = w.SaveLayout(); saved.Ratio = 0.7; saved.Second.Ratio = 0.3;
            Check(w.RestoreLayout(saved), "Nested layout can restore");
            Check(Math.Abs(a.Width - 699) <= 1, "Custom split ratio is applied");
            w.Size = new Size(1200, 800);
            Check(Math.Abs(a.Width - 839) <= 1, "Resizing preserves proportional allocation");
            var bookmark = new WorkspaceBookmark { Name = "Test", Layout = w.SaveLayout(), Panes = new List<PaneBookmark> { new PaneBookmark { Browser = "msedge", PrivateMode = true }, new PaneBookmark { Kind = "terminal", Browser = "powershell", WorkingDirectory = root }, new PaneBookmark { Browser = "chrome" } } };
            var serializer = new XmlSerializer(typeof(WorkspaceBookmark)); var text = new StringWriter(); serializer.Serialize(text, bookmark);
            var loaded = (WorkspaceBookmark)serializer.Deserialize(new StringReader(text.ToString()));
            Check(loaded.Panes[0].PrivateMode && loaded.Panes[1].Kind == "terminal", "Pane modes survive XML roundtrip");
            Check(loaded.Layout.Second.Direction == PaneSplitDirection.TopBottom && loaded.Layout.Ratio == 0.7, "Nested structure and ratios survive XML");
            var replacement = new Panel(); w.ReplacePane(b, replacement); b.Dispose();
            Check(w.Panes[1] == replacement && replacement.Top == 0 && replacement.Left == c.Left, "Launcher replacement retains its leaf");
            w.RemovePane(c); c.Dispose();
            Check(replacement.Height == 800 && w.SaveLayout().Second.PaneIndex == 1, "Closing leaf collapses only its branch");
            w.RemovePane(a); a.Dispose();
            Check(replacement.Bounds == w.Canvas.ClientRectangle && w.Canvas.Controls.Count == 1, "Removing last branch removes its divider");
        }
    }
    private static void InvalidLayout()
    {
        Panel a, b, c;
        using (var w = ThreePanes(out a, out b, out c))
        {
            Check(!w.RestoreLayout(null), "Legacy bookmark uses linear fallback");
            Check(Math.Abs(a.Width - b.Width) <= 5 && Math.Abs(b.Width - c.Width) <= 5, "Legacy panes restore equally");
            var malformed = w.SaveLayout(); malformed.Second.First.PaneIndex = 0;
            Check(!w.RestoreLayout(malformed), "Reject duplicate leaves");
            malformed = w.SaveLayout(); malformed.Ratio = Double.NaN;
            Check(!w.RestoreLayout(malformed), "Reject non-finite ratios");
            w.Size = new Size(2, 2); w.LayoutPanes();
            Check(w.Panes.All(p => p.Width >= 0 && p.Height >= 0), "Tiny windows have nonnegative geometry");
        }
    }
    private static void Pty()
    {
        var session = new TerminalSession();
        session.TerminalOutput += delegate(object sender, Microsoft.Terminal.Wpf.TerminalOutputEventArgs e)
        {
            if (e.Data.Contains("[c")) ((Microsoft.Terminal.Wpf.ITerminalConnection)session).WriteInput("\x1b[?1;0c");
            if (e.Data.Contains("[6n")) ((Microsoft.Terminal.Wpf.ITerminalConnection)session).WriteInput("\x1b[1;1R");
        };
        session.TermReady += delegate { session.Resize(100, 35); };
        var command = "\"" + Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe") + "\" -NoLogo -NoProfile";
        session.TermReady += delegate { ((Microsoft.Terminal.Wpf.ITerminalConnection)session).WriteInput("Write-Output 'DESKMELD_PTY_OK'; Write-Output ([char]0x4E2D); exit\r"); };
        var task = Task.Run(() => session.Start(command, 80, 24, true, root));
        if (!Wait(task, 15000)) { var pendingOutput = session.GetConsoleText(); try { session.StopExternalTermOnly(); } catch { } throw new Exception("ConPTY did not finish: " + pendingOutput); }
        task.GetAwaiter().GetResult();
        var output = session.GetConsoleText();
        Check(output.Contains("DESKMELD_PTY_OK"), "ConPTY must capture real PowerShell output");
        Check(output.Contains("中"), "ConPTY output is Unicode");
        Check(session.Process.HasExited, "PowerShell child exits");
    }
    private static void DragWorkspaceTab(MainForm source, Workspace workspace, Point start, Point finish)
    {
        using (var ready = new ManualResetEvent(false))
        using (var startDrag = new ManualResetEvent(false))
        {
            var dragDriver = new Thread(delegate()
            {
                NativeMethods.SetCursorPos(start.X, start.Y); Thread.Sleep(100);
                NativeMethods.mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
                ready.Set();
                startDrag.WaitOne(2000);
                Thread.Sleep(250);
                for (var step = 1; step <= 20; step++)
                {
                    NativeMethods.SetCursorPos(start.X + (finish.X - start.X) * step / 20, start.Y + (finish.Y - start.Y) * step / 20);
                    Thread.Sleep(45);
                }
                NativeMethods.mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
            });
            dragDriver.IsBackground = true; dragDriver.Start();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (!ready.WaitOne(10) && watch.ElapsedMilliseconds < 2000) Pump(10);
            startDrag.Set();
            typeof(MainForm).GetMethod("BeginTabDrag", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(source, new object[] { workspace });
            while (!dragDriver.Join(10)) Pump(10);
            Pump(300);
        }
    }

    private static void Pump(int milliseconds)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < milliseconds) { Application.DoEvents(); Thread.Sleep(10); }
    }

    private static bool Wait(Task task, int milliseconds)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted && watch.ElapsedMilliseconds < milliseconds) { Application.DoEvents(); Thread.Sleep(20); }
        return task.IsCompleted;
    }
    private static void FloeTerminalLaunch()
    {
        var directory = NewRoot("floe");
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, directory);
        using (var form = new MainForm())
        {
            form.Show();
            var workspaces = (List<Workspace>)typeof(MainForm).GetField("workspaces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
            foreach (var placement in new[] { "new-tab", "split-right", "split-down" })
            {
                var script = Path.Combine(directory, placement + " launch.ps1");
                var marker = placement + ".txt";
                File.WriteAllText(script, "Set-Content -LiteralPath '" + marker + "' -Value 'FLOE_TERMINAL_OK'");
                var request = TerminalLaunch.Parse(new[] { TerminalLaunch.Option, placement, "Floe test", directory, "powershell.exe", script });
                var opened = form.QueueTerminalLaunch(request);
                Check(Wait(opened, 8000), placement + " request should complete");
                Check(opened.Result == 0, placement + " request returned " + opened.Result);

                var workspace = workspaces.Last();
                var terminal = (TerminalTile)workspace.ActivePane;
                Check(workspace.Text == request.Title && terminal.TabTitle == request.Title,
                    "Floe terminal tabs use the requested session title");
                Check(workspace.TabIcon == WorkspaceTabIcon.Floe, "Floe terminal tabs use the Floe icon");
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var markerPath = Path.Combine(directory, marker);
                while (!File.Exists(markerPath) && watch.ElapsedMilliseconds < 15000) { Application.DoEvents(); Thread.Sleep(20); }
                Check(File.Exists(markerPath), placement + " should run the PowerShell script in the requested directory");
                Check(workspaces.Count == 2, placement + " should preserve the existing workspaces");
                if (placement == "split-right")
                    Check(terminal.Left >= workspace.Panes[0].Right, "Right split goes beside the active pane");
                if (placement == "split-down")
                    Check(terminal.Top >= workspace.Panes[1].Bottom, "Down split goes below the active pane");
            }
            form.Close();
        }
    }

    private const string FloeTestKey = "0123456789abcdef0123456789abcdef";
    private const string FloeTestPassword = "P@ss word 中文";
    private const string FloeTestSecret = "ZGVza21lbGR0ZXN00cEQjJOU84v9I/uQzPiIO1Ohe5t/WCoCbffWpG0CfE0";

    private static void FloeSshConfiguration()
    {
        var directory = NewRoot("floe-ssh-config");
        WriteFloeFixture(directory, false);
        FloeSshSessions.ClearCache();
        var first = FloeSshSessions.LoadFrom(directory);
        var second = FloeSshSessions.LoadFrom(directory);
        Check(ReferenceEquals(first, second) && first.Sessions.Count == 2, "Repeated Floe SSH loads reuse the cached configuration");
        Check(first.ConfigFound && String.IsNullOrEmpty(first.Error), "Read the Floe session configuration without starting Floe");
        var password = first.Sessions.Find(item => item.ID == "session-password");
        var key = first.Sessions.Find(item => item.ID == "session-key");
        Check(password != null && password.Port == 2222 && password.HasPassword, "Parse password session metadata");
        Check(key != null && key.AuthMethod == "key" && key.PrivateKey.EndsWith("id_ed25519"), "Parse SSH key session metadata");
        Check(key.TerminalAutoPassword, "Missing terminal_auto_password defaults to enabled");
        Check(FloeSshSessions.DecryptPassword(directory, password) == FloeTestPassword, "Decrypt Floe AES-256-GCM password");
        Check(FloeSecretCipher.Decrypt(Encoding.UTF8.GetBytes(FloeTestKey), FloeTestSecret + "=") == FloeTestPassword,
            "Decrypt a padded Floe secret for backward compatibility");
        var tree = FloeSshSessions.BuildTree(first.Sessions);
        Check(tree.Count == 2 && tree[0].Children.Count > 0, "Group SSH sessions for the launcher");
        Check(tree.SelectMany(node => node.Children).Any(node => node.Payload == "session-password"), "SSH tree rows carry the session ID");

        var args = FloeSshLauncher.BuildArguments(password);
        Check(String.Join("|", args.ToArray()) == "-o|StrictHostKeyChecking=accept-new|-o|ServerAliveInterval=30|-o|ServerAliveCountMax=4|-p|2222|root@host.example",
            "Build the same SSH keepalive and port arguments as Floe");
        var keyArgs = FloeSshLauncher.BuildArguments(key);
        Check(keyArgs.Contains("-i") && keyArgs.Contains(key.PrivateKey), "Use the saved private key");

        WriteFloeFixture(directory, true);
        var third = FloeSshSessions.LoadFrom(directory);
        Check(!ReferenceEquals(first, third) && third.Sessions.Count == 1, "Changed Floe configuration invalidates the cache");
    }

    private static void FloeSshAskPass()
    {
        using (var server = new SshAskPassServer("s3cret"))
        {
            using (var client = new NamedPipeClientStream(".", server.PipeName, PipeDirection.In))
            using (var response = new MemoryStream())
            {
                client.Connect(5000);
                client.CopyTo(response);
                Check(Encoding.UTF8.GetString(response.ToArray()) == "s3cret", "Askpass pipe returns the decrypted password");
            }

            var start = new System.Diagnostics.ProcessStartInfo
            {
                FileName = Application.ExecutablePath,
                Arguments = "--askpass-probe",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            start.EnvironmentVariables[SshAskPassServer.PipeEnvironment] = server.PipeName;
            using (var process = System.Diagnostics.Process.Start(start))
            {
                var output = process.StandardOutput.ReadToEnd();
                var error = process.StandardError.ReadToEnd();
                Check(process.WaitForExit(5000), "Askpass helper exits");
                Check(process.ExitCode == 0 && output.Trim() == "s3cret", "Askpass helper returns the password on stdout: " + error);
            }

            var deskMeld = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DeskMeld.exe");
            if (File.Exists(deskMeld))
            {
                var releaseStart = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = deskMeld,
                    Arguments = "Password:",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                releaseStart.EnvironmentVariables[SshAskPassServer.PipeEnvironment] = server.PipeName;
                using (var process = System.Diagnostics.Process.Start(releaseStart))
                {
                    var output = process.StandardOutput.ReadToEnd();
                    var error = process.StandardError.ReadToEnd();
                    Check(process.WaitForExit(5000), "Release askpass helper exits");
                    Check(process.ExitCode == 0 && output.Trim() == "s3cret", "Release askpass helper returns the password on stdout: " + error);
                }
            }

            var directory = NewRoot("floe-ssh-script");
            var previous = AppConfiguration.DirectoryPath;
            typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, directory);
            try
            {
                var session = new FloeSshSession { ID = "session-script", Name = "Script", Host = "host.example", Port = 22, User = "root", AuthMethod = "password", TerminalAutoPassword = true };
                using (var secondServer = new SshAskPassServer("s3cret"))
                {
                    var scriptPath = FloeSshLauncher.WriteScript(session, secondServer, FloeSshLauncher.BuildArguments(session));
                    var script = File.ReadAllText(scriptPath);
                    Check(script.Contains("SSH_ASKPASS_REQUIRE") && script.Contains(secondServer.PipeName), "Generated SSH script uses the askpass pipe");
                    Check(!script.Contains("s3cret"), "Generated SSH script never contains the password");
                    File.Delete(scriptPath);
                }
            }
            finally
            {
                typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, previous);
            }
        }
    }

    private static void FloeSshLauncherList()
    {
        var directory = NewRoot("floe-ssh-ui");
        WriteFloeFixture(directory, false);
        FloeSshSessions.ClearCache();
        using (var form = new Form { Width = 900, Height = 620, ShowInTaskbar = false })
        using (var launcher = new BrowserLauncherTile(Task.FromResult(new string[0]), directory) { Dock = DockStyle.Fill })
        {
            launcher.SetBrowser("powershell");
            form.Controls.Add(launcher); form.Show();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var hint = (Label)typeof(BrowserLauncherTile).GetField("bookmarkHint", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(launcher);
            var title = (Label)typeof(BrowserLauncherTile).GetField("bookmarkTitle", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(launcher);
            while (!hint.Text.Contains("个 Floe 会话") && watch.ElapsedMilliseconds < 5000) { Application.DoEvents(); Thread.Sleep(20); }
            Check(title.Text == "Floe 会话", "PowerShell launcher shows the Floe session panel");
            Check(hint.Text == "2 个 Floe 会话", "PowerShell launcher lists both saved Floe sessions");
            var bookmarkCard = (Control)typeof(BrowserLauncherTile).GetField("bookmarkCard", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(launcher);
            Check(bookmarkCard.Visible, "Floe session panel is visible beside the PowerShell fields");
            var mainCard = (Control)typeof(BrowserLauncherTile).GetField("card", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(launcher);
            var floeHint = (LinkLabel)typeof(BrowserLauncherTile).GetField("floeHint", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(launcher);
            Check(floeHint.Visible && floeHint.Parent == launcher && floeHint.Top >= mainCard.Bottom &&
                floeHint.Text.Contains("github.com/JerryRun/floe"),
                "PowerShell launcher links to the Floe GitHub repository below the creation card");
            form.Close();
        }
    }

    private static void FloeSshLiveConfiguration()
    {
        var directory = FloeSshSessions.DefaultDirectory;
        if (!File.Exists(Path.Combine(directory, "sessions.json"))) return;
        var result = FloeSshSessions.LoadFrom(directory);
        Check(result.ConfigFound && String.IsNullOrEmpty(result.Error), "Read the live Floe SSH configuration");
        var failures = new List<string>();
        var decrypted = 0;
        foreach (var item in result.Sessions)
        {
            if (!item.HasPassword || !item.TerminalAutoPassword) continue;
            try
            {
                var value = FloeSshSessions.DecryptPassword(directory, item);
                if (value == null) failures.Add(item.ID + ": null"); else decrypted++;
            }
            catch (Exception error) { failures.Add(item.ID + " (" + item.Name + "): " + error.Message); }
        }
        Check(failures.Count == 0, "Decrypt every live Floe password session: " + String.Join(" | ", failures.ToArray()));
        Console.WriteLine("Live Floe passwords decrypted: " + decrypted);
        var session = result.Sessions.Find(item => item.HasPassword && item.TerminalAutoPassword && item.Secret.Length % 4 != 0) ??
            result.Sessions.Find(item => item.HasPassword && item.TerminalAutoPassword);
        if (session == null) return;
        var password = FloeSshSessions.DecryptPassword(directory, session);
        Check(password != null && password.Length >= 0, "Decrypt a live Floe password");
    }

    private static bool IsFakeSshInvocation()
    {
        return !String.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DESKMELD_FAKE_SSH_RESULT"));
    }

    private static int RunFakeSsh()
    {
        var result = Environment.GetEnvironmentVariable("DESKMELD_FAKE_SSH_RESULT");
        var askPass = Environment.GetEnvironmentVariable("SSH_ASKPASS");
        var log = result + ".log";
        try { File.AppendAllText(log, "started askpass=" + askPass + " pipe=" + Environment.GetEnvironmentVariable(SshAskPassServer.PipeEnvironment) + "\r\n"); } catch { }
        if (String.IsNullOrWhiteSpace(result) || String.IsNullOrWhiteSpace(askPass)) return 2;
        try
        {
            var start = new System.Diagnostics.ProcessStartInfo
            {
                FileName = askPass,
                Arguments = "--askpass-probe Password:",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            using (var process = System.Diagnostics.Process.Start(start))
            {
                try { File.AppendAllText(log, "askpass-started pid=" + process.Id + "\r\n"); } catch { }
                var outputTask = process.StandardOutput.ReadToEndAsync();
                var errorTask = process.StandardError.ReadToEndAsync();
                var exited = process.WaitForExit(5000);
                try { File.AppendAllText(log, "askpass-waited exited=" + exited + "\r\n"); } catch { }
                var output = outputTask.Wait(1000) ? outputTask.Result : "";
                var error = errorTask.Wait(1000) ? errorTask.Result : "";
                if (!exited) { try { process.Kill(); } catch { } }
                File.WriteAllText(result, output.Trim(), new UTF8Encoding(false));
                try { File.AppendAllText(log, "askpass exit=" + (exited ? process.ExitCode.ToString() : "<timeout>") + " output=" + output.Trim() + " error=" + error.Trim() + "\r\n"); } catch { }
                return exited ? process.ExitCode : 124;
            }
        }
        catch (Exception error)
        {
            try { File.AppendAllText(log, "exception=" + error + "\r\n"); } catch { }
            return 3;
        }
    }

    private static void FloeSshEndToEndLaunch()
    {
        var directory = NewRoot("floe-ssh-e2e");
        WriteFloeFixture(directory, false);
        FloeSshSessions.ClearCache();
        var session = FloeSshSessions.LoadFrom(directory).Sessions.Find(item => item.ID == "session-password");
        RunFloeSshLaunch(directory, session, FloeTestPassword, "fixture");
    }

    private static void FloeSshLiveSessionLaunch()
    {
        var directory = FloeSshSessions.DefaultDirectory;
        if (!File.Exists(Path.Combine(directory, "sessions.json"))) return;
        FloeSshSessions.ClearCache();
        var session = FloeSshSessions.LoadFrom(directory).Sessions.Find(item => item.HasPassword && item.TerminalAutoPassword);
        if (session == null) return;
        RunFloeSshLaunch(directory, session, FloeSshSessions.DecryptPassword(directory, session), "live");
    }

    private static void TerminalHostStartup()
    {
        var directory = NewRoot("terminal-host-startup");
        var previous = AppConfiguration.DirectoryPath;
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, directory);
        try
        {
            File.WriteAllLines(Path.Combine(directory, "settings.txt"), new[] { "196795", "196621", "True", "True", "240" });
            var bookmarks = new[]
            {
                new WorkspaceBookmark { Id = "startup-a", Name = "Startup A", OpenOnStartup = true, Panes = new List<PaneBookmark> { new PaneBookmark { Browser = "msedge", Launcher = true } } },
                new WorkspaceBookmark { Id = "startup-b", Name = "Startup B", OpenOnStartup = true, Panes = new List<PaneBookmark> { new PaneBookmark { Browser = "chrome", Launcher = true } } },
            };
            var serializer = new XmlSerializer(typeof(WorkspaceBookmark[]));
            using (var writer = new StreamWriter(Path.Combine(directory, "workspaces.xml"))) serializer.Serialize(writer, bookmarks);
            using (var normal = new MainForm())
            {
                var workspaces = (List<Workspace>)typeof(MainForm).GetField("workspaces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(normal);
                Check(workspaces.Count == 2, "Normal startup restores startup workspaces");
            }
            using (var terminalHost = new MainForm(true))
            {
                var workspaces = (List<Workspace>)typeof(MainForm).GetField("workspaces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(terminalHost);
                Check(workspaces.Count == 1, "Terminal host skips startup workspace restore");
            }
        }
        finally { typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, previous); }
    }

    private static void SavedWorkspaceLaunch()
    {
        var directory = NewRoot("saved-workspace-launch");
        var previous = AppConfiguration.DirectoryPath;
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, directory);
        try
        {
            File.WriteAllLines(Path.Combine(directory, "settings.txt"), new[] { "196795", "196621", "True", "True", "240" });
            var bookmarks = new[]
            {
                new WorkspaceBookmark
                {
                    Id = "saved-terminal", Name = "Saved terminal", OpenOnStartup = false,
                    Panes = new List<PaneBookmark> { new PaneBookmark { Browser = "powershell", Launcher = false, WorkingDirectory = directory } }
                }
            };
            var serializer = new XmlSerializer(typeof(WorkspaceBookmark[]));
            using (var writer = new StreamWriter(Path.Combine(directory, "workspaces.xml"))) serializer.Serialize(writer, bookmarks);
            using (var form = new MainForm())
            {
                form.Show(); Application.DoEvents();
                var saved = ((List<WorkspaceBookmark>)typeof(MainForm).GetField("workspaceFavorites", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form)).Single(item => item.Id == "saved-terminal");
                Invoke(form, "OpenWorkspaceFavorite", saved);
                var workspaces = (List<Workspace>)typeof(MainForm).GetField("workspaces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
                var workspace = workspaces.Last();
                var watch = System.Diagnostics.Stopwatch.StartNew();
                while (!(workspace.ActivePane is TerminalTile) && watch.ElapsedMilliseconds < 8000)
                { Application.DoEvents(); Thread.Sleep(20); }
                Check(workspace.ActivePane is TerminalTile, "Opening a saved workspace starts its deferred pane");
                form.Close();
            }
        }
        finally { typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, previous); }
    }

    private static void RunFloeSshLaunch(string directory, FloeSshSession session, string expectedPassword, string label)
    {
        Check(FloeSshSessions.DecryptPassword(directory, session) == expectedPassword, label + " password decrypts before launch");
        var fakeDirectory = NewRoot("fake-ssh");
        var fakeSsh = Path.Combine(fakeDirectory, "ssh.exe");
        File.Copy(Application.ExecutablePath, fakeSsh, true);
        foreach (var dll in Directory.GetFiles(AppDomain.CurrentDomain.BaseDirectory, "*.dll"))
            File.Copy(dll, Path.Combine(fakeDirectory, Path.GetFileName(dll)), true);
        var resultPath = Path.Combine(fakeDirectory, "askpass-result.txt");
        if (File.Exists(resultPath)) File.Delete(resultPath);
        if (File.Exists(resultPath + ".log")) File.Delete(resultPath + ".log");

        var previousPath = Environment.GetEnvironmentVariable("PATH");
        var previousResult = Environment.GetEnvironmentVariable("DESKMELD_FAKE_SSH_RESULT");
        var previousConfiguration = AppConfiguration.DirectoryPath;
        Environment.SetEnvironmentVariable("PATH", fakeDirectory + ";" + previousPath);
        Environment.SetEnvironmentVariable("DESKMELD_FAKE_SSH_RESULT", resultPath);
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, NewRoot("floe-ssh-e2e-settings"));
        var previousContext = SynchronizationContext.Current;
        var pump = new PumpSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(pump);
        try
        {
            using (var form = new MainForm())
            {
                form.Show();
                form.Activate();
                Application.DoEvents();
                var workspaces = (List<Workspace>)typeof(MainForm).GetField("workspaces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
                var workspace = workspaces.Last();
                var launcher = workspace.Launchers[0];
                typeof(BrowserLauncherTile).GetProperty("FloeDataDirectory", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .SetValue(launcher, directory, null);
                launcher.SetBrowser("powershell");
                typeof(MainForm).GetMethod("SshSessionSelected", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(form, new object[] { launcher, session });
                var watch = System.Diagnostics.Stopwatch.StartNew();
                while (!(workspace.ActivePane is TerminalTile) && watch.ElapsedMilliseconds < 8000) { pump.Pump(); Application.DoEvents(); Thread.Sleep(20); }
                var status = (Label)typeof(BrowserLauncherTile).GetField("status", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(launcher);
                Check(workspace.ActivePane is TerminalTile, "Clicking an SSH session replaces the launcher with a terminal: " +
                    workspace.ActivePane.GetType().Name + ", panes=" + workspace.Panes.Count + ", status=" + status.Text);
                var terminalForWait = workspace.ActivePane as TerminalTile;
                watch.Restart();
                while (terminalForWait != null && terminalForWait.Session.Process == null && watch.ElapsedMilliseconds < 15000) { pump.Pump(); Application.DoEvents(); Thread.Sleep(20); }
                watch.Restart();
                while (!File.Exists(resultPath) && watch.ElapsedMilliseconds < 30000) { pump.Pump(); Application.DoEvents(); Thread.Sleep(20); }
                var terminalOutput = workspace.ActivePane is TerminalTile ? ((TerminalTile)workspace.ActivePane).Session.GetConsoleText() : "";
                var resultText = File.Exists(resultPath) ? File.ReadAllText(resultPath) : "<missing>";
                var logText = File.Exists(resultPath + ".log") ? File.ReadAllText(resultPath + ".log") : "<missing>";
                var terminal = workspace.ActivePane as TerminalTile;
                var terminalStatus = terminal == null ? "" : Convert.ToString(typeof(TerminalTile).GetField("status", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(terminal) is Label
                    ? ((Label)typeof(TerminalTile).GetField("status", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(terminal)).Text : "");
                var processState = terminal == null || terminal.Session.Process == null ? "<no-process>" : (terminal.Session.Process.HasExited ? "<exited>" : "<running>");
                Check(File.Exists(resultPath) && File.ReadAllText(resultPath) == expectedPassword,
                    label + " SSH launch supplies the decrypted password through askpass: " + resultText + " | " + terminalOutput +
                    " | log=" + logText + " | status=" + terminalStatus + " | process=" + processState);
                form.Close();
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", previousPath);
            Environment.SetEnvironmentVariable("DESKMELD_FAKE_SSH_RESULT", previousResult);
            typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, previousConfiguration);
            SynchronizationContext.SetSynchronizationContext(previousContext);
        }
    }

    private static void WriteFloeFixture(string directory, bool oneSession)
    {
        File.WriteAllText(Path.Combine(directory, "session.key"), FloeTestKey, new UTF8Encoding(false));
        var sessions = oneSession
            ? @"[{ ""id"": ""session-password"", ""name"": ""测试服务器"", ""protocol"": ""sftp"", ""host"": ""host.example"", ""port"": 2222, ""user"": ""root"", ""auth_method"": ""password"", ""secret"": """ + FloeTestSecret + @""", ""group"": ""我的设备"", ""terminal_auto_password"": true }]"
            : @"[
              { ""id"": ""session-password"", ""name"": ""测试服务器"", ""protocol"": ""sftp"", ""host"": ""host.example"", ""port"": 2222, ""user"": ""root"", ""auth_method"": ""password"", ""secret"": """ + FloeTestSecret + @""", ""group"": ""我的设备"", ""ssh_keep_alive"": true, ""server_alive_interval"": 30, ""server_alive_count_max"": 4, ""terminal_auto_password"": true },
              { ""id"": ""session-key"", ""name"": ""Key 服务器"", ""protocol"": ""sftp"", ""host"": ""key.example"", ""port"": 22, ""user"": ""cat"", ""auth_method"": ""key"", ""private_key"": ""C:\\keys\\id_ed25519"", ""group"": ""NAS"", ""terminal_auto_password"": true },
              { ""id"": ""session-ftp"", ""name"": ""FTP"", ""protocol"": ""ftp"", ""host"": ""ftp.example"", ""port"": 21, ""user"": ""anonymous"", ""group"": ""其他"" }
            ]";
        File.WriteAllText(Path.Combine(directory, "sessions.json"), sessions, new UTF8Encoding(false));
    }
    private static void TerminalLifecycle()
    {
        var form = new Form { Size = new Size(700, 400), StartPosition = FormStartPosition.CenterScreen, Text = "DeskMeld terminal verification" };
        var tile = new TerminalTile(root) { Dock = DockStyle.Fill };
        var received = new System.Text.StringBuilder();
        tile.Session.TerminalOutput += delegate(object sender, Microsoft.Terminal.Wpf.TerminalOutputEventArgs e) { lock (received) received.Append(e.Data); };
        form.Controls.Add(tile); form.Show();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while ((tile.Session.Process == null || !tile.Session.TermProcIsStarted) && watch.ElapsedMilliseconds < 15000) { Application.DoEvents(); Thread.Sleep(20); }
        Check(tile.Session.Process != null && !tile.Session.Process.HasExited, "Embedded terminal starts PowerShell");
        tile.Visible = false; Application.DoEvents(); tile.Visible = true; Application.DoEvents();
        Check(!tile.Session.Process.HasExited, "Hiding workspace keeps terminal session alive");
        form.Size = new Size(900, 520); Application.DoEvents();
        var ready = System.Diagnostics.Stopwatch.StartNew();
        while (ready.ElapsedMilliseconds < 5000) { Application.DoEvents(); Thread.Sleep(20); }
        ((Microsoft.Terminal.Wpf.ITerminalConnection)tile.Session).WriteInput("Write-Output 'DESKMELD_INTERACTIVE_OK'\r");
        ready.Restart();
        while (ready.ElapsedMilliseconds < 5000) { Application.DoEvents(); Thread.Sleep(20); }
        string captured; lock (received) captured = received.ToString();
        File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "terminal-capture.txt"), captured);
        Check(captured.Contains("DESKMELD_INTERACTIVE_OK"), "Interactive command output must reach the terminal renderer");
        Capture(form, "terminal.png");
        tile.Dispose();
        Check(Wait(tile.SessionTask, 10000), "Closing terminal must finish its session task");
        Check(tile.Session.Process.HasExited, "Closing terminal must terminate its child");
        form.Dispose();
    }

    private static void TerminalCrossWindow()
    {
        var directory = NewRoot("terminal-multi-window");
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, directory);
        var runtime = new DeskMeldRuntime();
        using (var source = new MainForm(runtime, WindowLaunchMode.Primary, false, (browser, arguments) => { }, 1000))
        using (var target = new MainForm(runtime, WindowLaunchMode.Secondary, false, (browser, arguments) => { }, 1000))
        {
            source.WindowState = FormWindowState.Normal; source.Size = new Size(900, 600);
            target.WindowState = FormWindowState.Normal; target.Size = new Size(900, 600);
            source.Show(); target.Show(); runtime.ActivateWindow(source); Application.DoEvents();
            var workspaces = (List<Workspace>)typeof(MainForm).GetField("workspaces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(source);
            var targetWorkspaces = (List<Workspace>)typeof(MainForm).GetField("workspaces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
            var workspace = workspaces[0];
            var launcher = workspace.Launchers[0];
            launcher.SetBrowser("powershell"); launcher.SetUrl(root);
            typeof(MainForm).GetMethod("LauncherSubmitted", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(source, new object[] { launcher, "powershell", root });
            var terminal = workspace.Panes.OfType<TerminalTile>().Single();
            Check(workspace.Text == "PowerShell" || workspace.Text == "管理员:PowerShell", "PowerShell tabs use the PowerShell title");
            Check(workspace.TabIcon == (Program.IsAdministrator() ? WorkspaceTabIcon.PowerShellAdmin : WorkspaceTabIcon.PowerShell),
                "PowerShell tabs use the PowerShell icon");
            var received = new StringBuilder();
            terminal.Session.TerminalOutput += delegate(object sender, Microsoft.Terminal.Wpf.TerminalOutputEventArgs args) { lock (received) received.Append(args.Data); };
            var started = System.Diagnostics.Stopwatch.StartNew();
            while (!terminal.Session.TermProcIsStarted && started.ElapsedMilliseconds < 15000) { Application.DoEvents(); Thread.Sleep(20); }
            Check(terminal.Session.Process != null && !terminal.Session.Process.HasExited, "Terminal starts before the window transfer");
            started.Restart();
            while (started.ElapsedMilliseconds < 2500) { Application.DoEvents(); Thread.Sleep(20); }
            ((Microsoft.Terminal.Wpf.ITerminalConnection)terminal.Session).WriteInput("Write-Output 'DESKMELD_BEFORE_TRANSFER'\r");
            started.Restart();
            while (started.ElapsedMilliseconds < 8000)
            {
                lock (received) if (received.ToString().Contains("DESKMELD_BEFORE_TRANSFER")) break;
                Application.DoEvents(); Thread.Sleep(20);
            }
            lock (received) Check(received.ToString().Contains("DESKMELD_BEFORE_TRANSFER"), "Terminal accepts commands before the window transfer");

            runtime.CompleteWorkspaceDrop(new WorkspaceDropRequest(source, target, workspace, 0));
            Application.DoEvents();
            Check(targetWorkspaces.Contains(workspace) && source.IsDisposed, "Terminal workspace transfers to the target window");
            Check(!terminal.Session.Process.HasExited && workspace.Panes.Contains(terminal), "Terminal process and pane survive the window transfer");
            started.Restart();
            while (started.ElapsedMilliseconds < 1200) { Application.DoEvents(); Thread.Sleep(20); }
            ((Microsoft.Terminal.Wpf.ITerminalConnection)terminal.Session).WriteInput("Write-Output 'DESKMELD_AFTER_TRANSFER'\r");
            started.Restart();
            while (started.ElapsedMilliseconds < 8000)
            {
                lock (received) if (received.ToString().Contains("DESKMELD_AFTER_TRANSFER")) break;
                Application.DoEvents(); Thread.Sleep(20);
            }
            lock (received) Check(received.ToString().Contains("DESKMELD_AFTER_TRANSFER"), "The moved terminal accepts commands in the target window");

            target.Close(); Application.DoEvents();
            Check(Wait(terminal.SessionTask, 10000), "Closing the target finishes the transferred terminal session");
            Check(terminal.Session.Process.HasExited, "Closing the target terminates the transferred terminal child");
        }
        runtime.Dispose();
    }

    private static void TabDragBetweenWindows()
    {
        var directory = NewRoot("tab-drag-multi-window");
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, directory);
        var runtime = new DeskMeldRuntime();
        using (var source = new MainForm(runtime, WindowLaunchMode.Primary, false, (browser, arguments) => { }, 1000))
        using (var target = new MainForm(runtime, WindowLaunchMode.Secondary, false, (browser, arguments) => { }, 1000))
        {
            var screen = Screen.PrimaryScreen.WorkingArea;
            source.WindowState = FormWindowState.Normal; source.Size = new Size(760, 520);
            target.WindowState = FormWindowState.Normal; target.Size = new Size(760, 520);
            source.Location = new Point(screen.Left + 20, screen.Top + 20);
            target.Location = new Point(Math.Min(screen.Right - target.Width - 20, source.Right + 20), screen.Top + 20);
            source.Show(); target.Show(); runtime.ActivateWindow(source);
            source.Activate(); NativeMethods.SetForegroundWindow(source.Handle); Pump(300);
            var sourceWorkspaces = (List<Workspace>)typeof(MainForm).GetField("workspaces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(source);
            var targetWorkspaces = (List<Workspace>)typeof(MainForm).GetField("workspaces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
            var workspace = sourceWorkspaces[0];
            var strip = (FlowLayoutPanel)typeof(MainForm).GetField("tabButtons", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(source);
            var holder = strip.Controls.Cast<Control>().Single(control => control.Tag == workspace);
            var title = holder.Controls.OfType<Button>().Single(button => button.AccessibleName != "关闭标签页");
            var start = title.PointToScreen(new Point(Math.Min(60, title.Width / 2), title.Height / 2));
            var targetStrip = (FlowLayoutPanel)typeof(MainForm).GetField("tabButtons", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
            var finish = targetStrip.PointToScreen(new Point(24, targetStrip.Height / 2));

            var completed = System.Diagnostics.Stopwatch.StartNew();
            for (var attempt = 0; attempt < 3 && !targetWorkspaces.Contains(workspace) && !source.IsDisposed; attempt++)
            {
                source.Activate(); NativeMethods.SetForegroundWindow(source.Handle); Pump(250);
                DragWorkspaceTab(source, workspace, start, finish);
                completed.Restart();
                while (!targetWorkspaces.Contains(workspace) && completed.ElapsedMilliseconds < 5000) Pump(50);
            }
            Check(targetWorkspaces.Contains(workspace) && !sourceWorkspaces.Contains(workspace),
                "Dragging a tab with the mouse transfers it to the other window");
            Check(source.IsDisposed && runtime.WindowCount == 1, "Dragging the source window's last tab closes that window");
            target.Close(); Application.DoEvents();
        }
        runtime.Dispose();
    }

    private static void WslTerminal()
    {
        var configuration = NewRoot("wsl-settings");
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, configuration);
        string distribution;
        using (var form = new MainForm())
        {
            var discovery = (Task<string[]>)typeof(MainForm).GetField("wslDistributions", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
            Check(discovery != null && Wait(discovery, 12000), "Discover installed WSL distributions before opening any pane");
            var installed = discovery.GetAwaiter().GetResult();
            distribution = installed[0];
            Check(WslShell.BuildCommand(null, " ").EndsWith(" --cd ~"), "Default WSL opens its home directory");
            Check(WslShell.BuildCommand(distribution, "/tmp/path with spaces").EndsWith(" --cd \"/tmp/path with spaces\""),
                "Preserve spaces in Linux directories");
            form.Show();
            var first = (Workspace)Invoke(form, "CurrentWorkspace");
            Invoke(form, "SaveWorkspaceOptions", first, true, true);
            Invoke(form, "AddWorkspace", "WSL test");
            var workspace = (Workspace)Invoke(form, "CurrentWorkspace");
            var launcher = workspace.Launchers[0];
            var queryField = typeof(BrowserLauncherTile).GetField("distributionTask", BindingFlags.Instance | BindingFlags.NonPublic);
            Check(ReferenceEquals(queryField.GetValue(first.Launchers[0]), discovery) && ReferenceEquals(queryField.GetValue(launcher), discovery),
                "Both launchers reuse the startup distribution query");
            launcher.SetBrowser(WslShell.Kind);
            var dropdown = (DarkSelect)typeof(BrowserLauncherTile).GetField("distributions", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(launcher);
            Check(dropdown.Items.Cast<string>().SequenceEqual(installed), "Only installed distributions appear in the WSL dropdown");
            Check(launcher.WslDistribution == distribution, "Preselect the first installed WSL distribution");
            launcher.SetUrl("/tmp");
            Invoke(launcher, "SubmitValue");
            CheckWslPane(workspace, distribution, "/tmp");
            Check(workspace.Text == distribution, "WSL tabs use the selected distribution name");
            Check(workspace.TabIcon == WorkspaceTabIcon.Wsl, "WSL tabs use the WSL icon");
            Invoke(form, "SaveWorkspaceOptions", workspace, true, true);
            form.Close();
        }
        using (var form = new MainForm())
        {
            form.Show();
            var workspaces = (List<Workspace>)typeof(MainForm).GetField("workspaces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
            Check(workspaces.Count == 2 && workspaces[0].Visible && !workspaces[1].Visible, "Keep the first favorite active when a WSL favorite restores");
            var workspace = workspaces[1];
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (!(workspace.ActivePane is TerminalTile) && watch.ElapsedMilliseconds < 12000)
            { Application.DoEvents(); Thread.Sleep(20); }
            Check(workspace.ActivePane is TerminalTile, "Restore the WSL pane while its workspace is inactive");
            Invoke(form, "SelectWorkspace", workspace);
            CheckWslPane(workspace, distribution, "/tmp");
            form.Close();
        }
    }

    private static void CheckWslPane(Workspace workspace, string distribution, string directory)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!(workspace.ActivePane is TerminalTile) && watch.ElapsedMilliseconds < 12000)
        { Application.DoEvents(); Thread.Sleep(20); }
        var tile = workspace.ActivePane as TerminalTile;
        Check(tile != null && tile.Kind == WslShell.Kind && tile.WslDistribution == distribution &&
            tile.WorkingDirectory == directory, "Keep the requested distribution and Linux directory in the pane");
        var received = new StringBuilder();
        tile.Session.TerminalOutput += delegate(object sender, Microsoft.Terminal.Wpf.TerminalOutputEventArgs e)
        { lock (received) received.Append(e.Data); };
        watch.Restart();
        while (!tile.Session.TermProcIsStarted && watch.ElapsedMilliseconds < 12000)
        { Application.DoEvents(); Thread.Sleep(20); }
        Check(tile.Session.TermProcIsStarted, "Start a WSL process under ConPTY");
        ((Microsoft.Terminal.Wpf.ITerminalConnection)tile.Session).WriteInput("printf '\\nDESK%s:%s\\n' MELD_WSL \"$(pwd)\"\r");
        Check(WaitForText(received, "DESKMELD_WSL:" + directory, 15000), "Linux shell executes in the requested directory");
    }
    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint key, uint type);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr LoadKeyboardLayout(string layout, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr ActivateKeyboardLayout(IntPtr layout, uint flags);
    [DllImport("kernel32.dll")] private static extern IntPtr GetStdHandle(int which);
    [DllImport("kernel32.dll")] private static extern bool GetConsoleMode(IntPtr handle, out uint mode);
    [DllImport("kernel32.dll")] private static extern bool SetConsoleMode(IntPtr handle, uint mode);
    [DllImport("kernel32.dll")] private static extern bool ReadConsoleInputW(IntPtr handle, out ConsoleInputRecord record, uint length, out uint read);

    [StructLayout(LayoutKind.Explicit, Size = 20)]
    private struct ConsoleInputRecord
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(4)] public int KeyDown;
        [FieldOffset(10)] public ushort Key;
        [FieldOffset(14)] public ushort Character;
        [FieldOffset(16)] public uint Modifiers;
    }

    private static int ReadTerminalKeys()
    {
        var input = GetStdHandle(-10);
        uint mode;
        if (!GetConsoleMode(input, out mode) || !SetConsoleMode(input, mode & ~0x201u)) return 1;
        Console.WriteLine("DESKMELD_KEYBOARD_READY");
        ConsoleInputRecord record;
        uint read;
        while (ReadConsoleInputW(input, out record, 1, out read) && read == 1)
        {
            if (record.Type != 1 || record.KeyDown == 0) continue;
            var modifiers = ((record.Modifiers & 3) != 0 ? 1 : 0) |
                ((record.Modifiers & 16) != 0 ? 2 : 0) | ((record.Modifiers & 12) != 0 ? 4 : 0);
            Console.WriteLine("DESKMELD_KEY:{0}:{1}:{2}", (ConsoleKey)record.Key, modifiers, record.Character);
        }
        return 0;
    }

    private static void TerminalKeyboard()
    {
        var command = "\"" + Application.ExecutablePath + "\" --keyboard-probe";
        WithKeyboardTerminal(command, "DESKMELD_KEYBOARD_READY", CheckTerminalKeys);
    }

    private static void PowerShellEditing()
    {
        var script = Path.Combine(root, "editing.ps1");
        File.WriteAllText(script, @"Import-Module PSReadLine -ErrorAction Stop
Set-PSReadLineOption -EditMode Windows
function Get-DeskMeldKeyboardProbe { Set-Content -LiteralPath 'completion.txt' -Value 'OK' }
Write-Output 'DESKMELD_SHELL_READY'
");
        var command = "\"" + TerminalLaunch.DefaultShell + "\" -NoLogo -NoProfile -NoExit -ExecutionPolicy Bypass -File \"" + script + "\"";
        WithKeyboardTerminal(command, "DESKMELD_SHELL_READY", (form, tile, received) =>
        {
            var input = (Microsoft.Terminal.Wpf.ITerminalConnection)tile.Session;
            // Wait for an interactive prompt before typing through ConPTY.
            Check(WaitForText(received, "PS ", 6000), "PowerShell interactive prompt is ready");
            input.WriteInput("Get-DeskMeldKeyb");
            Check(WaitForText(received, "Get-DeskMeldKeyb", 6000), "PowerShell receives the completion prefix");
            SendTerminalTestKey(Keys.Tab);
            Check(WaitForText(received, "Get-DeskMeldKeyboardProbe", 6000), "PowerShell completes the command in the editor");
            lock (received) received.Clear();
            SendTerminalTestKey(Keys.Enter);
            Check(WaitForTextFile(Path.Combine(root, "completion.txt"), "OK"), "Tab completes a PowerShell command");
            Check(WaitForText(received, "PS ", 6000), "PowerShell is ready for the next command");

            input.WriteInput("Set-Content -LiteralPath 'arrow.txt' -Value 'O'");
            Check(WaitForText(received, "arrow.txt", 6000), "PowerShell receives the command to edit");
            SendTerminalTestKey(Keys.Home);
            SendTerminalTestKey(Keys.End);
            SendTerminalTestKey(Keys.Left);
            SendTerminalTestKey(Keys.Left);
            SendTerminalTestKey(Keys.Right);
            SendTerminalTestKey(Keys.Shift | Keys.K);
            SendTerminalTestKey(Keys.Enter);
            Check(WaitForTextFile(Path.Combine(root, "arrow.txt"), "OK"), "Cursor movement edits the PowerShell command in place");
        });
    }

    private static void PowerShellClipboard()
    {
        var script = Path.Combine(root, "clipboard.ps1");
        File.WriteAllText(script, @"Import-Module PSReadLine -ErrorAction Stop
Set-PSReadLineOption -EditMode Windows
function global:prompt { 'DMPS> ' }
[Console]::Clear()
Write-Output 'DESKMELD_COPY_TEST'
");
        var command = "\"" + TerminalLaunch.DefaultShell + "\" -NoLogo -NoProfile -NoExit -ExecutionPolicy Bypass -File \"" + script + "\"";
        WithKeyboardTerminal(command, "DMPS> ", (form, tile, received) =>
        {
            CheckTerminalCopy(form, tile);
            CheckTerminalPaste(form, tile, received, "'DM_PASTE:{0}' -f '你好'", "DM_PASTE:你好");
            SendTerminalClipboardTestKey(form, tile, Keys.Enter);
            Check(WaitForText(received, "DM_PASTE:你好", 5000), "Pasted Unicode executes in PowerShell after Enter");
            CheckTerminalInterrupt(form, tile, received, "Write-Output ('DM_PROCESS:' + 'running'); Start-Sleep -Seconds 30", "DMPS> ");
        });
    }

    private static void WslClipboard()
    {
        var discovery = WslShell.ListDistributionsAsync();
        Check(Wait(discovery, 12000), "Discover an installed WSL distribution for the clipboard test");
        var distribution = discovery.GetAwaiter().GetResult()[0];
        var command = WslShell.BuildCommand(distribution, "/tmp") + " --exec /bin/bash --noprofile --norc -i";
        WithKeyboardTerminal(command, "bash-", (form, tile, received) =>
        {
            var input = (Microsoft.Terminal.Wpf.ITerminalConnection)tile.Session;
            input.WriteInput("PS1='DMWSL> '; printf '\\033[2J\\033[HDESKMELD_%s\\n' COPY_TEST\r");
            Check(WaitForText(received, "DESKMELD_COPY_TEST", 5000), "Bash prints selectable text");
            CheckTerminalCopy(form, tile);
            var multiline = "printf '\\nDM_PASTE:%s\\n' '你好'\r\nprintf '\\nDM_PASTE:%s\\n' 'completion'";
            CheckTerminalPaste(form, tile, received, multiline, "DM_PASTE:你好");
            SendTerminalClipboardTestKey(form, tile, Keys.Enter);
            Check(WaitForText(received, "DM_PASTE:你好", 5000) && WaitForText(received, "DM_PASTE:completion", 5000),
                "Bash executes both pasted Unicode lines after Enter");
            CheckTerminalInterrupt(form, tile, received, "printf '\\nDM_PROCESS:%s\\n' running; sleep 30", "DMWSL> ");
        }, WslShell.Kind, distribution);
    }

    private static void CheckTerminalCopy(MainForm form, TerminalTile tile)
    {
        const string marker = "DESKMELD_COPY_TEST";
        Clipboard.SetText("Clipboard copy test sentinel");
        var element = System.Windows.Automation.AutomationElement.FromHandle(NativeMethods.GetFocus());
        var pattern = (System.Windows.Automation.TextPattern)element.GetCurrentPattern(System.Windows.Automation.TextPattern.Pattern);
        System.Windows.Rect[] bounds = null;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        do
        {
            Application.DoEvents();
            var range = pattern.DocumentRange.FindText(marker, false, false);
            bounds = range == null ? null : range.GetBoundingRectangles();
            if (bounds != null && bounds.Length == 1 && !bounds[0].IsEmpty) break;
            Thread.Sleep(20);
        } while (watch.ElapsedMilliseconds < 5000);
        Check(bounds != null && bounds.Length == 1 && !bounds[0].IsEmpty, "Copy marker is visible on one terminal row");
        var rectangle = bounds[0];
        var halfCell = rectangle.Width / marker.Length / 2;
        var y = (int)(rectangle.Top + rectangle.Height / 2);
        var cursor = Cursor.Position;
        try
        {
            Cursor.Position = new Point((int)(rectangle.Left + halfCell), y);
            NativeMethods.mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
            Application.DoEvents();
            Thread.Sleep(50);
            Cursor.Position = new Point((int)(rectangle.Right - halfCell), y);
            Application.DoEvents();
            Thread.Sleep(50);
            NativeMethods.mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
            Application.DoEvents();
            SendTerminalClipboardTestKey(form, tile, Keys.Control | Keys.C);
        }
        finally { Cursor.Position = cursor; }
        Check(Clipboard.GetText() == marker, "Ctrl+C copies the selected terminal text");
    }

    private static void CheckTerminalPaste(MainForm form, TerminalTile tile, StringBuilder received, string text, string result)
    {
        Clipboard.SetText(text, TextDataFormat.UnicodeText);
        SendTerminalClipboardTestKey(form, tile, Keys.Control | Keys.V);
        Check(!WaitForText(received, result, 500), "Ctrl+V inserts text without submitting it");
    }

    private static void CheckTerminalInterrupt(MainForm form, TerminalTile tile, StringBuilder received, string command, string prompt)
    {
        var input = (Microsoft.Terminal.Wpf.ITerminalConnection)tile.Session;
        Check(WaitForText(received, prompt, 5000), "Terminal prompt is ready for the interrupt test");
        input.WriteInput(command + "\r");
        Check(WaitForText(received, "DM_PROCESS:running", 5000), "Shell starts a long-running command");
        lock (received) received.Clear();
        SendTerminalClipboardTestKey(form, tile, Keys.Control | Keys.C);
        Check(WaitForText(received, prompt, 5000), "Ctrl+C without a selection interrupts the command");
    }

    private static void SendTerminalClipboardTestKey(MainForm form, TerminalTile tile, Keys key)
    {
        Check(NativeMethods.GetForegroundWindow() == form.Handle && tile.HasTerminalKeyboardFocus,
            "The terminal has keyboard focus before " + key);
        SendTerminalTestKey(key);
    }

    private static bool WaitForTextFile(string file, string expected)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 5000)
        {
            Application.DoEvents();
            try { if (File.Exists(file) && File.ReadAllText(file).Trim() == expected) return true; }
            catch (IOException) { }
            Thread.Sleep(10);
        }
        return false;
    }

    private static void WithKeyboardTerminal(string command, string ready, Action<MainForm, TerminalTile, StringBuilder> check, string kind = "powershell", string distribution = null)
    {
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, NewRoot(Guid.NewGuid().ToString("N")));
        using (var form = new MainForm { WindowState = FormWindowState.Normal, Size = new Size(800, 500), TopMost = true })
        using (var tile = new TerminalTile(root, command, kind, distribution) { Dock = DockStyle.Fill })
        {
            var received = new StringBuilder();
            tile.Session.TerminalOutput += delegate(object sender, Microsoft.Terminal.Wpf.TerminalOutputEventArgs e)
            { lock (received) received.Append(e.Data); };
            var workspace = (Workspace)Invoke(form, "CurrentWorkspace");
            workspace.ReplacePane(workspace.Panes[0], tile);
            form.Show();
            form.Activate();
            NativeMethods.SetForegroundWindow(form.Handle);
            Check(WaitForText(received, ready, 12000), "Terminal keyboard probe is ready");
            if (NativeMethods.GetForegroundWindow() != form.Handle)
            {
                var center = form.PointToScreen(new Point(form.ClientSize.Width / 2, form.ClientSize.Height / 2));
                var hit = NativeMethods.WindowFromPoint(new NativeMethods.NativePoint { X = center.X, Y = center.Y });
                if (NativeMethods.IsChild(tile.Handle, hit))
                {
                    var cursor = Cursor.Position;
                    try
                    {
                        Cursor.Position = center;
                        NativeMethods.mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
                        NativeMethods.mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
                        Application.DoEvents();
                    }
                    finally { Cursor.Position = cursor; }
                }
            }
            var focus = System.Diagnostics.Stopwatch.StartNew();
            do
            {
                form.Activate();
                NativeMethods.SetForegroundWindow(form.Handle);
                tile.FocusTerminal();
                Application.DoEvents();
                if (NativeMethods.GetForegroundWindow() == form.Handle && NativeMethods.IsChild(tile.Handle, NativeMethods.GetFocus())) break;
                Thread.Sleep(30);
            } while (focus.ElapsedMilliseconds < 4000);
            Check(NativeMethods.GetForegroundWindow() == form.Handle && NativeMethods.IsChild(tile.Handle, NativeMethods.GetFocus()),
                "Keyboard focus is inside the foreground terminal pane");

            // Foreground activation can restore the user's IME. Use an English
            // layout for the raw-key checks, then restore the prior layout.
            var english = LoadKeyboardLayout("00000409", 0);
            Check(english != IntPtr.Zero, "English keyboard layout is available");
            var previous = ActivateKeyboardLayout(english, 0);
            Application.DoEvents();
            try { check(form, tile, received); }
            finally { if (previous != IntPtr.Zero) ActivateKeyboardLayout(previous, 0); }
            form.Close();
        }
    }

    private static void CheckTerminalKeys(MainForm form, TerminalTile tile, StringBuilder received)
    {
        var cases = new[] {
            Tuple.Create(Keys.Tab, "Tab", 0, 9), Tuple.Create(Keys.Shift | Keys.Tab, "Tab", 2, 9),
            Tuple.Create(Keys.Right, "RightArrow", 0, 0), Tuple.Create(Keys.Left, "LeftArrow", 0, 0),
            Tuple.Create(Keys.Up, "UpArrow", 0, 0), Tuple.Create(Keys.Down, "DownArrow", 0, 0),
            Tuple.Create(Keys.Control | Keys.Right, "RightArrow", 4, 0),
            Tuple.Create(Keys.Alt | Keys.Left, "LeftArrow", 1, 0),
            Tuple.Create(Keys.Home, "Home", 0, 0), Tuple.Create(Keys.End, "End", 0, 0),
            Tuple.Create(Keys.PageUp, "PageUp", 0, 0), Tuple.Create(Keys.PageDown, "PageDown", 0, 0),
            Tuple.Create(Keys.Insert, "Insert", 0, 0), Tuple.Create(Keys.Delete, "Delete", 0, 0),
            Tuple.Create(Keys.Escape, "Escape", 0, 27), Tuple.Create(Keys.Back, "Backspace", 0, 8),
            Tuple.Create(Keys.Enter, "Enter", 0, 13), Tuple.Create(Keys.F1, "F1", 0, 0),
            Tuple.Create(Keys.F10, "F10", 0, 0), Tuple.Create(Keys.F12, "F12", 0, 0),
            Tuple.Create(Keys.Control | Keys.A, "A", 4, 1), Tuple.Create(Keys.Control | Keys.C, "C", 4, 3),
            Tuple.Create(Keys.A, "A", 0, 97), Tuple.Create(Keys.Shift | Keys.A, "A", 2, 65),
            Tuple.Create(Keys.Alt | Keys.B, "B", 1, 98)
        };
        var failures = new List<string>();
        foreach (var item in cases)
        {
            lock (received) received.Clear();
            var focused = NativeMethods.GetFocus();
            if (!NativeMethods.IsChild(tile.Handle, focused) || NativeMethods.GetForegroundWindow() != form.Handle)
                throw new Exception("The test terminal lost foreground focus before " + item.Item1);
            SendTerminalTestKey(item.Item1);
            var expected = "DESKMELD_KEY:" + item.Item2 + ":" + item.Item3 + ":" + item.Item4;
            if (!WaitForText(received, expected, 1200))
            {
                lock (received)
                    failures.Add(item.Item1 + " expected " + expected + ", focus " + focused + " -> " + NativeMethods.GetFocus() + ", output " + received);
            }
        }
        Check(failures.Count == 0, String.Join("\n", failures));
        Console.WriteLine("PASS " + cases.Length + " real keyboard cases");

        var paletteOpened = false;
        using (var timer = new System.Windows.Forms.Timer { Interval = 25 })
        {
            timer.Tick += delegate
            {
                var palette = Application.OpenForms.OfType<CommandPaletteDialog>().FirstOrDefault();
                if (palette == null) return;
                paletteOpened = true;
                palette.Close();
            };
            timer.Start();
            SendTerminalTestKey(Keys.Control | Keys.Shift | Keys.P);
            Check(paletteOpened, "The DeskMeld command palette shortcut still works with terminal focus");
        }
    }

    private static bool WaitForText(StringBuilder received, string expected, int timeout)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < timeout)
        {
            Application.DoEvents();
            lock (received) if (received.ToString().Contains(expected)) return true;
            Thread.Sleep(10);
        }
        return false;
    }

    private static void SendTerminalTestKey(Keys keyData)
    {
        var keys = new List<Keys>();
        if ((keyData & Keys.Control) != 0) keys.Add(Keys.ControlKey);
        if ((keyData & Keys.Shift) != 0) keys.Add(Keys.ShiftKey);
        if ((keyData & Keys.Alt) != 0) keys.Add(Keys.Menu);
        keys.Add(keyData & Keys.KeyCode);
        foreach (var key in keys) SendTerminalTestKeyEvent(key, false);
        for (var i = keys.Count - 1; i >= 0; i--) SendTerminalTestKeyEvent(keys[i], true);
    }

    private static void SendTerminalTestKeyEvent(Keys key, bool released)
    {
        var scan = MapVirtualKey((uint)key, 4);
        var flags = (scan & 0xff00) == 0xe000 ? 1u : 0u;
        if (released) flags |= 2;
        var input = new NativeMethods.InputEvent { Type = 1, Payload = new NativeMethods.InputPayload {
            Keyboard = new NativeMethods.KeyboardInput { Key = (ushort)key, ScanCode = (ushort)(scan & 0xff), Flags = flags } } };
        if (NativeMethods.SendInput(1, new[] { input }, Marshal.SizeOf(typeof(NativeMethods.InputEvent))) != 1)
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Unable to send keyboard input");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 35) { Application.DoEvents(); Thread.Sleep(3); }
    }
    private static object Invoke(object target, string name, params object[] arguments) { return target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic, null, arguments.Select(a => a.GetType()).ToArray(), null).Invoke(target, arguments); }
    private static void TabDragOutsideCreatesWindow()
    {
        var directory = NewRoot("tab-drag-new-window");
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, directory);
        var runtime = new DeskMeldRuntime();
        using (var source = new MainForm(runtime, WindowLaunchMode.Primary, false, (browser, arguments) => { }, 1000))
        {
            var screen = Screen.PrimaryScreen.WorkingArea;
            source.WindowState = FormWindowState.Normal; source.Size = new Size(760, 520);
            source.Location = new Point(screen.Left + 20, screen.Top + 20);
            source.Show(); source.Activate(); NativeMethods.SetForegroundWindow(source.Handle); Pump(300);
            var sourceWorkspaces = (List<Workspace>)typeof(MainForm).GetField("workspaces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(source);
            var workspace = sourceWorkspaces[0];
            var strip = (FlowLayoutPanel)typeof(MainForm).GetField("tabButtons", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(source);
            var holder = strip.Controls.Cast<Control>().Single(control => control.Tag == workspace);
            var title = holder.Controls.OfType<Button>().Single(button => button.AccessibleName != "关闭标签页");
            var start = title.PointToScreen(new Point(Math.Min(60, title.Width / 2), title.Height / 2));
            var finish = new Point(screen.Right - 80, screen.Bottom - 80);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (var attempt = 0; attempt < 3 && !source.IsDisposed; attempt++)
            {
                source.Activate(); NativeMethods.SetForegroundWindow(source.Handle); Pump(250);
                DragWorkspaceTab(source, workspace, start, finish);
                watch.Restart();
                while (runtime.WindowCount == 1 && watch.ElapsedMilliseconds < 5000) Pump(50);
                if (source.IsDisposed) break;
            }
            Pump(300);
            var created = runtime.Windows.SingleOrDefault();
            Check(source.IsDisposed && created != null && !created.IsDisposed,
                "Dropping the source window's last tab on the desktop creates a new window");
            if (created != null)
            {
                var createdWorkspaces = (List<Workspace>)typeof(MainForm).GetField("workspaces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(created);
                Check(createdWorkspaces.Count == 1 && createdWorkspaces[0] == workspace, "The dragged workspace becomes the only tab in the new window");
                created.Close(); Pump(50);
            }
        }
        runtime.Dispose();
    }

    private static void ClosePaneShortcutCascade()
    {
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, NewRoot("close-pane-shortcut"));
        using (var form = new MainForm())
        {
            form.Show(); Application.DoEvents();
            var workspace = (Workspace)Invoke(form, "CurrentWorkspace");
            workspace.AddPane(new Panel());
            Check(workspace.Panes.Count == 2, "Close-pane test starts with two panes");
            var keyHandler = typeof(MainForm).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic);
            Check((bool)keyHandler.Invoke(form, new object[] { new Message(), Keys.Control | Keys.Shift | Keys.W }),
                "Ctrl+Shift+W is handled for closing a pane");
            Application.DoEvents();
            Check(workspace.Panes.Count == 1 && !form.IsDisposed, "Ctrl+Shift+W closes one pane and keeps the application open");
            keyHandler.Invoke(form, new object[] { new Message(), Keys.Control | Keys.Shift | Keys.W });
            Application.DoEvents();
            Check(form.IsDisposed, "Closing the final pane eventually closes its empty window");
        }
    }

    private static void TabClickFocusesTerminal()
    {
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, NewRoot("tab-terminal-focus"));
        var shell = Path.Combine(Environment.GetEnvironmentVariable("ProgramFiles") ?? "", "PowerShell", "7", "pwsh.exe");
        if (!File.Exists(shell)) shell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var command = "\"" + shell + "\" -NoLogo -NoProfile -Command \"Start-Sleep -Seconds 30\"";
        using (var form = new MainForm { WindowState = FormWindowState.Normal, Size = new Size(900, 600), TopMost = true })
        {
            form.Show(); form.Activate(); NativeMethods.SetForegroundWindow(form.Handle); Pump(200);
            var workspaces = (List<Workspace>)typeof(MainForm).GetField("workspaces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
            var workspace = workspaces[0];
            var previous = workspace.Panes[0] as BrowserLauncherTile;
            var terminal = new TerminalTile(root, command);
            workspace.ReplacePane(previous, terminal);
            workspace.Launchers.Remove(previous); previous.Dispose();
            var started = System.Diagnostics.Stopwatch.StartNew();
            while (!terminal.Session.TermProcIsStarted && started.ElapsedMilliseconds < 12000) { Application.DoEvents(); Thread.Sleep(20); }
            Check(terminal.Session.TermProcIsStarted, "Terminal starts before the tab-focus regression");
            Invoke(form, "AddWorkspace", "second tab");
            Pump(200);
            var second = workspaces.Last();
            second.Launchers[0].FocusBrowser(); Pump(100);
            var strip = (FlowLayoutPanel)typeof(MainForm).GetField("tabButtons", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
            var button = strip.Controls.Cast<Control>().Single(control => control.Tag == workspace).Controls.OfType<WorkspaceTabButton>().Single();
            form.Activate(); NativeMethods.SetForegroundWindow(form.Handle);
            button.PerformClick();
            var focus = System.Diagnostics.Stopwatch.StartNew();
            do
            {
                Application.DoEvents(); Thread.Sleep(20);
                if (NativeMethods.GetForegroundWindow() == form.Handle && terminal.HasTerminalKeyboardFocus) break;
            } while (focus.ElapsedMilliseconds < 4000);
            Check(NativeMethods.GetForegroundWindow() == form.Handle && terminal.HasTerminalKeyboardFocus,
                "Clicking a PowerShell/WSL tab moves keyboard focus into the terminal without an extra pane click");
            form.Close(); Pump(100);
        }
    }

    private static void MaximizedWindowRestoresForDrag()
    {
        var directory = NewRoot("maximized-window-drag");
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, directory);
        using (var form = new MainForm())
        {
            form.Show(); form.WindowState = FormWindowState.Maximized; Pump(250);
            var point = new Point(Screen.FromControl(form).WorkingArea.Left + Screen.FromControl(form).WorkingArea.Width / 2,
                Screen.FromControl(form).WorkingArea.Top + 12);
            typeof(MainForm).GetMethod("PrepareWindowForDrag", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(form, new object[] { point });
            Application.DoEvents();
            Check(form.WindowState == FormWindowState.Normal, "Dragging a maximized title bar restores the window first");
            Check(point.X >= form.Left && point.X <= form.Right && form.Top <= point.Y,
                "The restored window stays under the pointer for native window dragging");
            form.Close();
        }
    }

    private static void TitleBarClicks()
    {
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, NewRoot("title-bar-clicks"));
        using (var form = new MainForm { TopMost = true })
        {
            form.Show(); form.Activate(); NativeMethods.SetForegroundWindow(form.Handle); Pump(200);
            var captions = ((Control)typeof(MainForm).GetField("maximizeButton", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form)).Parent;
            ClickTitleBar(captions, 1);
            Check(form.WindowState == FormWindowState.Maximized, "Single click keeps the window maximized");
            Pump(SystemInformation.DoubleClickTime + 50);
            ClickTitleBar(captions, 2);
            Check(form.WindowState == FormWindowState.Normal, "Double click restores the window once");
            Pump(SystemInformation.DoubleClickTime + 50);
            ClickTitleBar(captions, 1);
            Check(form.WindowState == FormWindowState.Normal, "Single click keeps the window restored");
            Pump(SystemInformation.DoubleClickTime + 50);
            ClickTitleBar(captions, 2);
            Check(form.WindowState == FormWindowState.Maximized, "Double click maximizes the restored window");
            Pump(SystemInformation.DoubleClickTime + 50);
            var point = new Point(24, captions.Height / 2);
            var coordinates = new IntPtr(point.X | (point.Y << 16));
            NativeMethods.SendMessage(captions.Handle, 0x0201, new IntPtr(1), coordinates);
            typeof(Control).GetMethod("OnMouseMove", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(captions, new object[] { new MouseEventArgs(MouseButtons.Left, 0, point.X + 1, point.Y, 0) });
            Check(form.WindowState == FormWindowState.Maximized, "Movement inside the drag threshold does not restore the window");
            NativeMethods.SendMessage(captions.Handle, 0x0202, IntPtr.Zero, coordinates);
            form.Close();
        }
        MaximizedWindowRestoresForDrag();
    }

    private static void ClickTitleBar(Control captions, int count)
    {
        var coordinates = new IntPtr(24 | (captions.Height / 2 << 16));
        for (var i = 0; i < count; i++)
        {
            NativeMethods.SendMessage(captions.Handle, i == 0 ? 0x0201u : 0x0203u, new IntPtr(1), coordinates);
            NativeMethods.SendMessage(captions.Handle, 0x0202, IntPtr.Zero, coordinates);
        }
    }

    private static void MultiWindow()
    {
        var directory = NewRoot("multi-window");
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, directory);
        var runtime = new DeskMeldRuntime();
        using (var first = new MainForm(runtime, WindowLaunchMode.Primary, false, (browser, arguments) => { }, 1000))
        using (var second = new MainForm(runtime, WindowLaunchMode.Secondary, false, (browser, arguments) => { }, 1000))
        {
            first.Show(); second.Show(); Application.DoEvents();
            var firstWorkspaces = (List<Workspace>)typeof(MainForm).GetField("workspaces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(first);
            var secondWorkspaces = (List<Workspace>)typeof(MainForm).GetField("workspaces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(second);
            Check(runtime.WindowCount == 2 && runtime.Windows.Contains(first) && runtime.Windows.Contains(second),
                "Multiple top-level windows share one runtime");
            Check(firstWorkspaces.Count == 1 && secondWorkspaces.Count == 1,
                "Each window starts with an independent tab collection");
            runtime.SaveWindowSession();
            using (var multiSessionRuntime = new DeskMeldRuntime())
            {
                multiSessionRuntime.LoadWindowSession();
                Check(multiSessionRuntime.RestoredWindowSessions.Count == 2, "Window session persistence records every open window");
            }

            var keyHandler = typeof(MainForm).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic);
            Check((bool)keyHandler.Invoke(second, new object[] { new Message(), Keys.Control | Keys.Shift | Keys.N }),
                "The new-window shortcut is handled by a window");
            Application.DoEvents();
            Check(runtime.WindowCount == 3, "The new-window shortcut creates another top-level window");
            var extraWindow = runtime.Windows.Last();
            Check((bool)keyHandler.Invoke(extraWindow, new object[] { new Message(), Keys.Control | Keys.Shift | Keys.W }),
                "The close-window shortcut is handled by a window");
            Application.DoEvents();
            Check(extraWindow.IsDisposed && runtime.WindowCount == 2, "The close-window shortcut closes only the active window");

            var secondMenu = (ContextMenuStrip)typeof(MainForm).GetField("favorites", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(second);
            Invoke(second, "SetWorkspaceFavorite", secondWorkspaces[0], true);
            Application.DoEvents();
            var firstMenu = (ContextMenuStrip)typeof(MainForm).GetField("favorites", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(first);
            var firstSaved = firstMenu.Items.Cast<ToolStripItem>().OfType<ToolStripMenuItem>().Single(item => item.Text == "已收藏标签页");
            var secondSaved = secondMenu.Items.Cast<ToolStripItem>().OfType<ToolStripMenuItem>().Single(item => item.Text == "已收藏标签页");
            Check(firstSaved.DropDownItems.Count == 1 && secondSaved.DropDownItems.Count == 1,
                "Favorite changes appear in every open window");

            var shortcutCommand = GetWorkspaceCommand(second, "splitRightCommand");
            Check(Invoke(second, "ApplyCommandShortcut", shortcutCommand, Keys.Control | Keys.Alt | Keys.K) == null,
                "Save a shared command shortcut from the second window");
            Check(GetWorkspaceCommand(first, "splitRightCommand").Shortcut == (Keys.Control | Keys.Alt | Keys.K),
                "Shortcut changes propagate to the first window");

            var workspace = firstWorkspaces[0];
            var originalPane = workspace.ActivePane;
            var loadingLauncher = workspace.Launchers[0];
            loadingLauncher.SetBusy("moving");
            runtime.CompleteWorkspaceDrop(new WorkspaceDropRequest(first, second, workspace, secondWorkspaces.Count));
            Application.DoEvents();
            Check(secondWorkspaces.Contains(workspace) && workspace.Launchers.Contains(loadingLauncher) && loadingLauncher.Busy,
                "A busy launcher can move to the target window without losing its loading state; first=" + firstWorkspaces.Contains(workspace) +
                ", second=" + secondWorkspaces.Contains(workspace) + ", launchers=" + workspace.Launchers.Count +
                ", busy=" + loadingLauncher.Busy + ", error=" + runtime.LastDropError);
            loadingLauncher.SetError("moved");
            Check(!firstWorkspaces.Contains(workspace) && secondWorkspaces.Contains(workspace),
                "A workspace transfers between top-level windows without rebuilding it");
            Check(workspace.ActivePane == originalPane && !workspace.IsDisposed,
                "Workspace panes and active state survive the transfer");
            Check(first.IsDisposed && runtime.WindowCount == 1 && runtime.ActiveWindow == second,
                "Closing the empty source window leaves the target window running");
            runtime.SaveWindowSession();
            Check(File.Exists(Path.Combine(directory, "window-session.xml")), "Window session file is written");
            using (var restoredRuntime = new DeskMeldRuntime())
            {
                var sessionPath = Path.Combine(directory, "window-session.xml");
                List<WindowSessionBookmark> direct;
                using (var stream = File.OpenRead(sessionPath)) direct = (List<WindowSessionBookmark>)new XmlSerializer(typeof(List<WindowSessionBookmark>)).Deserialize(stream);
                Check(direct.Count == 1 && direct[0].Workspaces.Count == 2, "Window session XML roundtrip preserves windows and tabs");
                restoredRuntime.LoadWindowSession();
                Check(restoredRuntime.RestoredWindowSessions.Count == 1 &&
                    restoredRuntime.RestoredWindowSessions[0].Workspaces.Count >= 1,
                    "Window bounds and tab sessions load for the next application start, sessions=" + restoredRuntime.RestoredWindowSessions.Count);
                using (var restoredForm = new MainForm(restoredRuntime, WindowLaunchMode.Primary, false, (browser, arguments) => { }, 1000, false))
                {
                    restoredForm.RestoreWindowSession(restoredRuntime.RestoredWindowSessions[0]);
                    var restoredWorkspaces = (List<Workspace>)typeof(MainForm).GetField("workspaces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(restoredForm);
                    Check(restoredWorkspaces.Count == 2, "Saved window tabs restore into the application window");
                }
            }
            bool allClosed = false;
            runtime.AllWindowsClosed += delegate { allClosed = true; };
            second.Close(); Application.DoEvents();
            Check(allClosed && runtime.WindowCount == 0,
                "The application exits only after the final window closes");
        }
        runtime.Dispose();
    }

    private static void MainWindow()
    {
        var directory = NewRoot("ui");
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, directory);
        File.WriteAllLines(Path.Combine(directory, "settings.txt"), new[] { "196795", "196621", "True", "True", "240" });
        var workspacesField = typeof(MainForm).GetField("workspaces", BindingFlags.Instance | BindingFlags.NonPublic);
        var tabsField = typeof(MainForm).GetField("tabButtons", BindingFlags.Instance | BindingFlags.NonPublic);
        var menuField = typeof(MainForm).GetField("favorites", BindingFlags.Instance | BindingFlags.NonPublic);
        using (var form = new MainForm())
        {
            form.WindowState = FormWindowState.Normal; form.Size = new Size(1100, 700); form.Show(); Application.DoEvents();
            var tabStrip = (FlowLayoutPanel)tabsField.GetValue(form);
            Check(tabStrip.FlowDirection == FlowDirection.LeftToRight, "Old vertical settings have no effect");
            Check(tabStrip.Controls[0].Width == 240, "A workspace tab uses the wider default when space is available");
            var firstTabButton = tabStrip.Controls[0].Controls.OfType<WorkspaceTabButton>().First();
            Check(firstTabButton.IconKind == WorkspaceTabIcon.Edge, "The rendered tab button receives the Edge icon kind");
            using (var renderedTab = new Bitmap(firstTabButton.Width, firstTabButton.Height))
            {
                firstTabButton.DrawToBitmap(renderedTab, new Rectangle(Point.Empty, renderedTab.Size));
                int colored = 0;
                for (int y = 4; y < renderedTab.Height - 4; y++)
                    for (int x = 4; x < Math.Min(30, renderedTab.Width); x++)
                    {
                        var pixel = renderedTab.GetPixel(x, y);
                        if (Math.Max(pixel.R, Math.Max(pixel.G, pixel.B)) - Math.Min(pixel.R, Math.Min(pixel.G, pixel.B)) > 25) colored++;
                    }
                Check(colored > 10, "The tab icon is actually painted into the tab button, colored pixels=" + colored);
            }
            var workspaces = (List<Workspace>)workspacesField.GetValue(form);
            Check(workspaces[0].TabIcon == WorkspaceTabIcon.Edge, "The default browser launcher uses the browser tab icon");
            Invoke(form, "SetWorkspaceName", workspaces[0], "Favorite only");
            Check(workspaces[0].TitleLocked, "Manual tab rename disables automatic title updates");
            Application.DoEvents();
            Check(!TabMenuEnabled(tabStrip, 0, "启动时打开"), "Startup is disabled before favoriting");
            ClickTabMenu(tabStrip, 0, "收藏标签页");
            Invoke(form, "AddWorkspace", "Removed favorite"); Application.DoEvents();
            ClickTabMenu(tabStrip, 1, "收藏标签页");
            Check(TabMenuEnabled(tabStrip, 1, "启动时打开"), "Adding a favorite enables startup");
            ClickTabMenu(tabStrip, 1, "启动时打开");
            ClickTabMenu(tabStrip, 1, "取消收藏");
            Check(workspaces.Count == 2 && !workspaces[1].IsDisposed, "Unfavoriting leaves the current tab open");
            Check(!TabMenuEnabled(tabStrip, 1, "启动时打开"), "Unfavoriting disables startup");
            Invoke(form, "AddWorkspace", "Startup favorite"); Application.DoEvents();
            ClickTabMenu(tabStrip, 2, "收藏标签页");
            ClickTabMenu(tabStrip, 2, "启动时打开");
            var savedTabs = (ToolStripMenuItem)((ContextMenuStrip)menuField.GetValue(form)).Items.Cast<ToolStripItem>().Single(item => item.Text == "已收藏标签页");
            Check(savedTabs.DropDownItems.Count == 2 && savedTabs.DropDownItems[0].Text == "Favorite only", "Only favorites appear in the dropdown");
            var fallbackMethod = typeof(MainForm).Assembly.GetType("Program").GetMethod("NeedsAdministratorFallback", BindingFlags.Static | BindingFlags.NonPublic);
            Check(!(bool)fallbackMethod.Invoke(null, new object[] { false }), "A favorite marked open-on-startup disables the administrator PowerShell fallback");
            var history = (ToolStripMenuItem)((ContextMenuStrip)menuField.GetValue(form)).Items.Cast<ToolStripItem>().Single(item => item.Text == "历史访问记录");
            Check(history.Enabled && history.DropDownItems.Cast<ToolStripItem>().Any(item => item.Text == "GitHub"),
                "Visited pages appear under the history submenu");
            Check(!((ContextMenuStrip)menuField.GetValue(form)).Items.Cast<ToolStripItem>().Any(item => item.Text == "GitHub"),
                "History items are not flattened into the top-level menu");
            var about = ((ContextMenuStrip)menuField.GetValue(form)).Items.Cast<ToolStripItem>().Single(item => item.Text == "关于 DeskMeld");
            using (var closeAbout = new System.Windows.Forms.Timer { Interval = 120 })
            {
                string link = null;
                closeAbout.Tick += delegate
                {
                    var dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(item => item.Text == "关于 DeskMeld");
                    if (dialog == null) return;
                    var projectLink = dialog.Controls.OfType<LinkLabel>().SingleOrDefault();
                    if (projectLink != null) link = projectLink.Text;
                    var picture = (Bitmap)dialog.Controls.OfType<PictureBox>().Single().Image;
                    Check(picture.GetPixel(70, 100).B > 180, "About uses the original logo image");
                    var close = dialog.Controls.OfType<Button>().Single();
                    Check(close.Text == "关闭" && close.ForeColor.R > 190 && close.BackColor.R < 80, "About close label is visible on the dark button");
                    dialog.Close();
                };
                closeAbout.Start();
                about.PerformClick();
                Check(link == "https://github.com/JerryRun/deskmeld", "About opens and shows the project URL");
            }
            var splitRight = GetWorkspaceCommand(form, "splitRightCommand");
            Check(Invoke(form, "ApplyCommandShortcut", splitRight, Keys.Control | Keys.Shift | Keys.P) != null, "Reject a shortcut reserved for the palette");
            Check(Invoke(form, "ApplyCommandShortcut", splitRight, Keys.Control | Keys.Alt | Keys.K) == null, "Save an available shortcut");
            form.Close();
        }
        using (var restarted = new MainForm())
        {
            var restored = (List<Workspace>)workspacesField.GetValue(restarted);
            Check(restored.Count == 1 && restored[0].Text == "Startup favorite", "Unfavoriting removes automatic startup");
            Check(GetWorkspaceCommand(restarted, "splitRightCommand").Shortcut == (Keys.Control | Keys.Alt | Keys.K), "Reload the edited shortcut after restarting");
        }
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, NewRoot("admin-powershell-fallback"));
        using (var fallbackRuntime = new DeskMeldRuntime())
        using (var fallback = new MainForm(fallbackRuntime, WindowLaunchMode.Primary, false, (browser, arguments) => { }, 1000, true, true))
        {
            var fallbackWorkspaces = (List<Workspace>)workspacesField.GetValue(fallback);
            Check(fallbackWorkspaces.Count == 1 && fallbackWorkspaces[0].Panes.Count == 1 && fallbackWorkspaces[0].Panes[0] is TerminalTile,
                "Without startup favorites DeskMeld opens a PowerShell pane instead of the launcher");
            Check(fallbackWorkspaces[0].Text == "PowerShell" || fallbackWorkspaces[0].Text == "管理员:PowerShell",
                "The fallback PowerShell tab has the expected title");
            Check(fallbackWorkspaces[0].TabIcon == (Program.IsAdministrator() ? WorkspaceTabIcon.PowerShellAdmin : WorkspaceTabIcon.PowerShell),
                "The fallback PowerShell tab uses the PowerShell icon");
            fallback.Close();
        }
    }
    private static bool TabMenuEnabled(FlowLayoutPanel tabs, int index, string text)
    {
        var menu = tabs.Controls[index].ContextMenuStrip;
        menu.Show(tabs.Controls[index], new Point(0, 32));
        Application.DoEvents();
        var enabled = menu.Items.Cast<ToolStripItem>().Single(item => item.Text == text && item.Visible).Enabled;
        menu.Close();
        Application.DoEvents();
        return enabled;
    }
    private static void ClickTabMenu(FlowLayoutPanel tabs, int index, string text)
    {
        var menu = tabs.Controls[index].ContextMenuStrip;
        menu.Show(tabs.Controls[index], new Point(0, 32));
        Application.DoEvents();
        menu.Items.Cast<ToolStripItem>().Single(item => item.Text == text && item.Visible).PerformClick();
        menu.Close();
        Application.DoEvents();
    }
    private static void CommandShortcut()
    {
        bool executed = false;
        Keys saved = Keys.None;
        var commands = new[] { new WorkspaceCommand("示例", "快捷键编辑测试", () => { executed = true; }) };
        using (var form = new Form())
        using (var palette = new CommandPaletteDialog(commands, (name, shortcut) => { saved = shortcut; return null; }))
        using (var timer = new System.Windows.Forms.Timer { Interval = 120 })
        {
            bool opened = false;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            timer.Tick += delegate
            {
                var editor = Application.OpenForms.OfType<ShortcutSettingsDialog>().FirstOrDefault();
                if (editor != null)
                {
                    Check(!((Button)editor.AcceptButton).Enabled, "An empty shortcut cannot be saved");
                    editor.Activate();
                    editor.Controls.OfType<TextBox>().Single().Focus();
                    typeof(ShortcutSettingsDialog).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(editor, new object[] { new Message(), Keys.Control | Keys.Alt | Keys.Enter });
                    ((Button)editor.AcceptButton).PerformClick();
                    return;
                }
                if (!opened)
                {
                    opened = true;
                    var list = palette.Controls.OfType<ListBox>().Single();
                    typeof(CommandPaletteDialog).GetMethod("HandleCommandClick", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(palette, new object[] { list, new MouseEventArgs(MouseButtons.Left, 1, 24, 16, 0) });
                    var buttons = palette.Controls.OfType<Button>().ToArray();
                    Check(buttons.Length == 2 && buttons.All(button => button.Text.Length == 0 && button.Image != null), "Palette actions display icons");
                    var edit = buttons.Single(button => button.AccessibleName.StartsWith("编辑快捷键"));
                    Check(edit.Enabled, "A command without a shortcut can be edited");
                    edit.PerformClick();
                }
                else if (saved != Keys.None || watch.ElapsedMilliseconds > 5000) palette.Close();
            };
            form.Show(); timer.Start(); palette.ShowDialog(form); timer.Stop();
            Check(saved == (Keys.Control | Keys.Alt | Keys.Enter), "The shortcut button captures modified Enter");
            Check(!executed && palette.SelectedCommand == null, "Editing a shortcut does not execute its command");
            form.Close();
        }
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, NewRoot("command-shortcuts"));
        var downShortcut = Keys.Control | Keys.Alt | Keys.K;
        var powerShellShortcut = Keys.Control | Keys.Shift | Keys.F8;
        using (var form = new MainForm())
        {
            var splitDown = GetWorkspaceCommand(form, "splitDownCommand");
            var powerShell = GetWorkspaceCommand(form, "powerShellCommand");
            Check(splitDown.Shortcut == Keys.None && powerShell.Shortcut == Keys.None, "Both commands start without a shortcut");
            Check(Invoke(form, "ApplyCommandShortcut", splitDown, downShortcut) == null, "Save a shortcut for the down split");
            Check(Invoke(form, "ApplyCommandShortcut", powerShell, downShortcut) != null, "Reject a shortcut already assigned to the down split");
            Check(Invoke(form, "ApplyCommandShortcut", powerShell, powerShellShortcut) == null, "Save a shortcut to open PowerShell");
        }
        using (var form = new MainForm())
        {
            form.Show();
            var workspace = (Workspace)Invoke(form, "CurrentWorkspace");
            var keyHandler = typeof(MainForm).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic);
            Check((bool)keyHandler.Invoke(form, new object[] { new Message(), downShortcut }), "Restarted app handles the saved down shortcut");
            Check(workspace.Panes.Count == 2 && workspace.SaveLayout().Direction == PaneSplitDirection.TopBottom, "The down shortcut creates a vertical split");
            Check((bool)keyHandler.Invoke(form, new object[] { new Message(), powerShellShortcut }), "Restarted app handles the saved PowerShell shortcut");
            Check(workspace.ActivePane is TerminalTile, "The PowerShell shortcut opens a terminal pane");
            form.Close();
        }
    }

    private static WorkspaceCommand GetWorkspaceCommand(MainForm form, string name)
    {
        return (WorkspaceCommand)typeof(MainForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
    }
    private static void Capture(Form form, string name)
    {
        Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "screenshots"));
        using (var bitmap = new Bitmap(form.Width, form.Height))
        {
            using (var graphics = Graphics.FromImage(bitmap)) graphics.CopyFromScreen(form.Location, Point.Empty, form.Size);
            bitmap.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "screenshots", name));
        }
    }
}
