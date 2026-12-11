using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Xml.Serialization;

internal static class BrowserSmoke
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder title, int length);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
    private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    public static void Run(string root, bool restoreOnly = false)
    {
        var server = new TcpListener(IPAddress.Loopback, 0); server.Start();
        var url = "http://127.0.0.1:" + ((IPEndPoint)server.LocalEndpoint).Port;
        var serving = Task.Run(() =>
        {
            try
            {
                while (true)
                {
                    var accepted = server.AcceptTcpClient();
                    Task.Run(() =>
                    {
                    try
                    {
                    using (var client = accepted)
                    using (var stream = client.GetStream())
                    {
                        stream.ReadTimeout = 10000;
                        var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
                        var request = reader.ReadLine(); string line; while (!String.IsNullOrEmpty(line = reader.ReadLine())) { }
                        var mode = request != null && request.Contains("private") ? "private" : "normal";
                        if (request != null)
                        {
                            var route = request.Split(' ')[1].Trim('/');
                            if (route.StartsWith("restore-", StringComparison.Ordinal)) mode = route;
                        }
                        var body = Encoding.UTF8.GetBytes("<!doctype html><meta charset='utf-8'><title>DeskMeld test " + mode + "</title><style>body{font:20px sans-serif;padding:24px}textarea{width:90%;height:120px}</style><h1>DeskMeld " + mode + "</h1><p>Browser embedding and session isolation test</p><textarea aria-label='输入测试' placeholder='输入测试'></textarea>");
                        var headers = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n");
                        stream.Write(headers, 0, headers.Length); stream.Write(body, 0, body.Length);
                    }
                    }
                    catch (IOException) { accepted.Dispose(); }
                    });
                }
            }
            catch (SocketException) { }
            catch (ObjectDisposedException) { }
        });
        try
        {
            var edge = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "Edge", "Application", "msedge.exe");
            var chrome = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google", "Chrome", "Application", "chrome.exe");
            if (restoreOnly)
            {
                CheckStartupRestore("msedge", edge, url, root);
                CheckStartupRestore("chrome", chrome, url, root);
            }
            else
            {
                CheckBrowser("msedge", edge, url, root);
                CheckBrowser("chrome", chrome, url, root);
            }
        }
        finally { server.Stop(); }
    }
    private static Process Launch(string executable, string profile, string arguments)
    {
        return Process.Start(new ProcessStartInfo { FileName = executable, Arguments = arguments + " --user-data-dir=\"" + profile + "\" --remote-debugging-port=0 --no-first-run --no-default-browser-check --disable-sync", UseShellExecute = false });
    }
    private static void CheckStartupRestore(string kind, string executable, string url, string root)
    {
        var directory = Path.Combine(root, kind); Directory.CreateDirectory(directory);
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, directory);
        var routes = new[] { "restore-first", "restore-bottom", "restore-right", "restore-private" };
        var panes = routes.Select(route => new PaneBookmark { Browser = kind, Url = url + "/" + route, PrivateMode = route.EndsWith("private") }).ToList();
        var favorites = new List<WorkspaceBookmark>
        {
            new WorkspaceBookmark { Name = "First", Panes = panes.Take(3).ToList(), Layout = new PaneLayoutBookmark {
                Direction = PaneSplitDirection.LeftRight, Ratio = 0.7,
                First = new PaneLayoutBookmark { Direction = PaneSplitDirection.TopBottom, Ratio = 0.4,
                    First = new PaneLayoutBookmark { PaneIndex = 0 }, Second = new PaneLayoutBookmark { PaneIndex = 1 } },
                Second = new PaneLayoutBookmark { PaneIndex = 2 } } },
            new WorkspaceBookmark { Name = "Second", Panes = panes.Skip(3).ToList() }
        };
        using (var file = File.Create(Path.Combine(directory, "workspaces.xml")))
            new XmlSerializer(typeof(List<WorkspaceBookmark>)).Serialize(file, favorites);

        var profile = Path.Combine(directory, "profile");
        var preferences = Path.Combine(profile, "Default");
        Directory.CreateDirectory(preferences);
        // An earlier browser session can leave a normal window mostly off-screen.
        File.WriteAllText(Path.Combine(preferences, "Preferences"),
            "{\"browser\":{\"window_placement\":{\"left\":-840,\"top\":-620,\"right\":60,\"bottom\":40,\"maximized\":false}}}");
        using (var process = Launch(executable, profile, BrowserLaunch.BuildArguments(kind, url + "/normal", false)))
        {
            Cdp cdp = null;
            try
            {
                cdp = ConnectDevTools(profile);
                var normal = Attach(cdp, url + "/normal");
                Evaluate(cdp, normal, "document.cookie='deskmeld=normal; path=/'");

                var decoy = IntPtr.Zero;
                using (var form = new MainForm(false, (browser, arguments) =>
                {
                    if (decoy == IntPtr.Zero)
                    {
                        using (Launch(executable, profile, BrowserLaunch.BuildArguments(kind, url + "/restore-decoy", false))) { }
                        decoy = FindWindow("DeskMeld test restore-decoy");
                    }
                    using (Launch(executable, profile, arguments)) { }
                }))
                {
                    var workspaces = (List<Workspace>)typeof(MainForm).GetField("workspaces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
                    form.WindowState = FormWindowState.Normal; form.Size = new Size(1100, 720); form.Show();
                    try
                    {
                        WaitUntil(() => workspaces.Sum(workspace => workspace.Tiles.Count) == 4, 45000, kind + ": favorites did not finish opening");
                        if (!workspaces[0].Visible || workspaces[1].Visible) throw new Exception(kind + ": startup did not select the first favorite");
                        WaitUntil(() => workspaces.All(workspace =>
                        {
                            var active = workspace.ActivePane as BrowserTile;
                            return active != null && workspace.Text.StartsWith("DeskMeld test " + new Uri(active.Url).AbsolutePath.Trim('/'));
                        }), 8000, kind + ": browser tabs did not adopt the active panes' page titles");
                        var expectedIcon = kind == "chrome" ? WorkspaceTabIcon.Chrome : WorkspaceTabIcon.Edge;
                        var expectedPrivateIcon = kind == "chrome" ? WorkspaceTabIcon.ChromePrivate : WorkspaceTabIcon.EdgePrivate;
                        if (workspaces[0].TabIcon != expectedIcon || workspaces[1].TabIcon != expectedPrivateIcon)
                            throw new Exception(kind + ": browser tabs use the wrong tab icon for normal or private mode");
                        var saved = workspaces[0].SaveLayout();
                        if (saved.Ratio != 0.7 || saved.First.Ratio != 0.4 || saved.First.Second.PaneIndex != 1) throw new Exception(kind + ": saved split layout changed");
                        var tiles = workspaces.SelectMany(workspace => workspace.Panes).Cast<BrowserTile>().ToArray();
                        var browserField = typeof(BrowserTile).GetField("browser", BindingFlags.Instance | BindingFlags.NonPublic);
                        var windows = tiles.Select(tile => (IntPtr)browserField.GetValue(tile)).ToArray();
                        for (var index = 0; index < tiles.Length; index++)
                        {
                            WaitUntil(() =>
                            {
                                var title = new StringBuilder(256);
                                GetWindowText(windows[index], title, title.Capacity);
                                return title.ToString().StartsWith("DeskMeld test " + routes[index]) &&
                                    tiles[index].BrowserMounted && tiles[index].Url == url + "/" + routes[index];
                            }, 8000, kind + ": wrong page or host for " + routes[index]);
                            if (index < 3 && !NativeMethods.IsChild(tiles[index].Handle, windows[index])) throw new Exception(kind + ": browser is outside the active tab");
                        }
                        if (NativeMethods.GetAncestor(decoy, 2) != decoy) throw new Exception(kind + ": captured an unrelated browser window");
                        var sourcePage = Attach(cdp, url + "/" + routes[0]);
                        Evaluate(cdp, sourcePage, "var link = document.createElement('a'); link.href='/restore-desktop'; link.target='_blank'; document.body.append(link); link.click();", true);
                        var desktopWindow = FindWindow("DeskMeld test restore-desktop");
                        WaitUntil(() =>
                        {
                            NativeMethods.NativeRect rect;
                            int cloaked;
                            if (NativeMethods.GetAncestor(desktopWindow, 2) != desktopWindow || !NativeMethods.IsWindowVisible(desktopWindow) ||
                                DwmGetWindowAttribute(desktopWindow, 14, out cloaked, sizeof(int)) != 0 || cloaked != 0 ||
                                !NativeMethods.GetWindowRect(desktopWindow, out rect)) return false;
                            var bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
                            var visible = Rectangle.Intersect(bounds, Screen.FromRectangle(bounds).WorkingArea);
                            return visible.Width >= 400 && visible.Height >= 300 &&
                                visible.Width >= bounds.Width * 3 / 4 && visible.Height >= bounds.Height * 3 / 4;
                        }, 5000, kind + ": the desktop browser opened with only part of its window visible");
                        if (NativeMethods.IsWindowVisible(windows[3])) throw new Exception(kind + ": browser on inactive tab is visible");
                        typeof(MainForm).GetMethod("SelectWorkspace", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, new[] { workspaces[1] });
                        Pump(300);
                        if (!NativeMethods.IsChild(tiles[3].Handle, windows[3]) || !NativeMethods.IsWindowVisible(windows[3]) ||
                            NativeMethods.IsWindowVisible(windows[0])) throw new Exception(kind + ": browser visibility did not follow tab switch");
                        var privatePage = Attach(cdp, url + "/restore-private");
                        if (Evaluate(cdp, privatePage, "document.cookie").Contains("deskmeld=normal")) throw new Exception(kind + ": restored private pane reused normal cookies");
                        CheckMixedPaneTitles(form, workspaces[1], tiles[3], cdp, privatePage);
                        Console.WriteLine("PASS " + kind + " warm startup, independent window visibility, saved layout, tab visibility and private pane");
                    }
                    finally { form.Close(); }
                }
                CheckAbandonedLaunch(kind, executable, profile, url, directory);
            }
            finally
            {
                if (cdp != null) { try { cdp.Call("Browser.close", new Dictionary<string, object>()); } catch { } cdp.Dispose(); }
                try { if (!process.WaitForExit(5000)) process.Kill(); } catch { }
            }
        }
    }

    private static void CheckMixedPaneTitles(MainForm form, Workspace workspace, BrowserTile browser, Cdp cdp, string page)
    {
        typeof(MainForm).GetMethod("AddPowerShell", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, null);
        var terminal = workspace.Panes.OfType<TerminalTile>().Single();
        workspace.ActivePane = browser;
        WaitUntil(() => workspace.Text.StartsWith("DeskMeld test restore-private"), 5000, "The active browser takes the mixed tab title");
        workspace.ActivePane = terminal;
        WaitUntil(() => workspace.Text == terminal.TabTitle, 5000, "The active PowerShell takes the mixed tab title");
        Evaluate(cdp, page, "document.title='Background browser title'");
        Pump(400);
        if (workspace.Text != terminal.TabTitle) throw new Exception("The background browser replaced the terminal title");
        workspace.ActivePane = browser;
        WaitUntil(() => workspace.Text.StartsWith("Background browser title"), 5000, "Switching back restores the web title");
        workspace.TitleLocked = true;
        workspace.Text = "Renamed tab";
        workspace.ActivePane = terminal;
        Pump(400);
        workspace.ActivePane = browser;
        Pump(400);
        if (workspace.Text != "Renamed tab") throw new Exception("Switching panes replaced the manual title");

        CheckCopyLink(form, workspace, browser, terminal, cdp, page);
    }

    private static void CheckCopyLink(MainForm form, Workspace workspace, BrowserTile browser, TerminalTile terminal, Cdp cdp, string page)
    {
        var tabs = (FlowLayoutPanel)typeof(MainForm).GetField("tabButtons", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
        var holder = tabs.Controls.Cast<Control>().Single(control => control.Tag == workspace);
        var menu = holder.ContextMenuStrip;
        var copy = menu.Items.Cast<ToolStripItem>().Single(item => item.Text == "复制链接");
        workspace.ActivePane = terminal;
        menu.Show(holder, new Point(0, holder.Height));
        if (copy.Visible) throw new Exception("Copy link is visible while the terminal is active");
        menu.Close();

        workspace.ActivePane = browser;
        var url = new UriBuilder(browser.Url) { Query = "copied=1", Fragment = "current" }.Uri.AbsoluteUri;
        Evaluate(cdp, page, "history.pushState(null, '', " + Json.Serialize(url) + "); document.title='Current link';");
        WaitUntil(() => browser.GetCurrentPageUrl() == url, 5000, browser.BrowserKind + ": the current page address is unavailable after navigation");
        var previous = Clipboard.GetDataObject();
        try
        {
            menu.Show(holder, new Point(0, holder.Height));
            if (!copy.Visible) throw new Exception("Copy link is missing for the active web pane");
            copy.PerformClick();
            WaitUntil(() => Clipboard.ContainsText() && Clipboard.GetText() == url, 5000, browser.BrowserKind + ": the menu did not copy the current page address");
        }
        finally
        {
            menu.Close();
            if (previous == null) Clipboard.Clear(); else Clipboard.SetDataObject(previous, true);
        }
    }

    private static void CheckAbandonedLaunch(string kind, string executable, string profile, string url, string directory)
    {
        var settings = Path.Combine(directory, "late-launch");
        Directory.CreateDirectory(settings);
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Static | BindingFlags.Public).SetValue(null, settings);
        var lateWindow = IntPtr.Zero;
        using (var launchDelay = new System.Windows.Forms.Timer { Interval = 750 })
        using (var form = new MainForm(false, (browser, arguments) =>
        {
            launchDelay.Tick += delegate
            {
                launchDelay.Stop();
                var address = arguments.Split('"')[1];
                var marker = new DirectoryInfo(Path.GetDirectoryName(new Uri(address).LocalPath)).Name;
                using (Launch(executable, profile, arguments)) { }
                // Observe the delayed HWND before the form's cleanup can run.
                var watch = Stopwatch.StartNew();
                while (lateWindow == IntPtr.Zero && watch.ElapsedMilliseconds < 10000)
                {
                    lateWindow = LookupWindow(marker);
                    if (lateWindow == IntPtr.Zero) Thread.Sleep(25);
                }
            };
            launchDelay.Start();
        }, browserLaunchTimeout: 250))
        {
            form.Show();
            try
            {
                var workspaces = (List<Workspace>)typeof(MainForm).GetField("workspaces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
                var launcher = workspaces[0].Launchers[0];
                typeof(MainForm).GetMethod("LauncherSubmitted", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(form, new object[] { launcher, kind, url + "/restore-abandoned" });
                WaitUntil(() => lateWindow != IntPtr.Zero, 15000, kind + ": delayed browser window did not appear");
                WaitUntil(() => !NativeMethods.IsWindow(lateWindow), 5000, kind + ": delayed browser window was left open");
                if (launcher.Busy || workspaces[0].Tiles.Count != 0) throw new Exception(kind + ": timed-out pane did not return to the launcher");
                Console.WriteLine("PASS " + kind + " closes a browser window that appears after timeout");
            }
            finally { form.Close(); }
        }
    }
    private static void CheckBrowser(string kind, string executable, string url, string root)
    {
        if (!File.Exists(executable)) throw new Exception("Browser is not installed: " + executable);
        var profile = Path.Combine(root, kind); Directory.CreateDirectory(profile);
        var process = Launch(executable, profile, BrowserLaunch.BuildArguments(kind, url + "/normal", false));
        Cdp cdp = null;
        try
        {
            cdp = ConnectDevTools(profile);
            var normal = Attach(cdp, url + "/normal");
            Evaluate(cdp, normal, "document.cookie='deskmeld=normal; path=/'; document.cookie");
            using (var helper = Launch(executable, profile, BrowserLaunch.BuildArguments(kind, url + "/private", true))) { }
            var privacy = Attach(cdp, url + "/private");
            var cookies = Evaluate(cdp, privacy, "document.cookie");
            if (cookies.Contains("deskmeld=normal")) throw new Exception(kind + ": private mode reused normal cookies");
            Evaluate(cdp, privacy, "document.cookie='deskmeld=private; path=/'; document.cookie");
            if (!Evaluate(cdp, normal, "document.cookie").Contains("deskmeld=normal")) throw new Exception(kind + ": private mode modified normal session");
            var normalWindow = FindWindow("DeskMeld test normal"); var privateWindow = FindWindow("DeskMeld test private");
            var runtime = new DeskMeldRuntime();
            using (var source = new MainForm(runtime, WindowLaunchMode.Primary, false, (browser, arguments) => { }, 1000))
            using (var target = new MainForm(runtime, WindowLaunchMode.Secondary, false, (browser, arguments) => { }, 1000))
            {
                source.WindowState = FormWindowState.Normal; source.Size = new Size(1200, 700); source.TopMost = true;
                target.WindowState = FormWindowState.Normal; target.Size = new Size(1100, 680); target.TopMost = true;
                source.Show(); target.Show(); runtime.ActivateWindow(source); Pump(200);
                var workspaces = (List<Workspace>)typeof(MainForm).GetField("workspaces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(source);
                var targetWorkspaces = (List<Workspace>)typeof(MainForm).GetField("workspaces", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
                var workspace = workspaces[0];
                var launcher = workspace.Launchers[0];
                var a = new BrowserTile(normalWindow, kind, url + "/normal", false);
                var b = new BrowserTile(privateWindow, kind, url + "/private", true);
                workspace.ReplacePane(launcher, a); workspace.Launchers.Remove(launcher); launcher.Dispose();
                workspace.Tiles.Add(a); workspace.AddPane(b, PaneSplitDirection.TopBottom); workspace.Tiles.Add(b);
                if (!a.MountBrowser() || !b.MountBrowser()) throw new Exception(kind + ": window mounting failed");
                a.ShowBrowser(); b.ShowBrowser();
                Pump(700); source.Size = new Size(1000, 760); Pump(500);
                if (!NativeMethods.IsChild(a.Handle, normalWindow) || !NativeMethods.IsChild(b.Handle, privateWindow)) throw new Exception(kind + ": window embedding failed");
                source.Activate(); NativeMethods.SetForegroundWindow(source.Handle); Pump(200);
                Evaluate(cdp, normal, "document.querySelector('textarea').value='DeskMeld 中文输入与复制测试'");
                var content = Evaluate(cdp, normal, "document.querySelector('textarea').value");
                if (!content.Contains("中文")) throw new Exception(kind + ": Unicode content did not survive");

                runtime.CompleteWorkspaceDrop(new WorkspaceDropRequest(source, target, workspace, 0));
                Pump(500);
                if (!targetWorkspaces.Contains(workspace) || !source.IsDisposed) throw new Exception(kind + ": workspace did not transfer to the second window");
                if (!a.BrowserMounted || !b.BrowserMounted || !a.Visible || !b.Visible) throw new Exception(kind + ": mounted browsers did not survive the window transfer");
                if (!NativeMethods.IsChild(a.Handle, normalWindow) || !NativeMethods.IsChild(b.Handle, privateWindow)) throw new Exception(kind + ": browser embedding changed after the window transfer");
                if (!Evaluate(cdp, normal, "document.querySelector('textarea').value").Contains("中文")) throw new Exception(kind + ": browser page reloaded during the window transfer");

                target.Activate(); NativeMethods.SetForegroundWindow(target.Handle); Pump(250);
                Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "screenshots"));
                using (var bitmap = new Bitmap(target.Width, target.Height))
                {
                    using (var graphics = Graphics.FromImage(bitmap)) graphics.CopyFromScreen(target.Location, Point.Empty, target.Size);
                    bitmap.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "screenshots", kind + "-embedded-multiwindow.png"));
                }
                a.CloseBrowser(); b.CloseBrowser(); target.Close();
            }
            runtime.Dispose();
            Console.WriteLine("PASS " + kind + " normal/private cookie isolation, Unicode content, embedding and cross-window transfer");
        }
        finally
        {
            if (cdp != null) { try { cdp.Call("Browser.close", new Dictionary<string, object>()); } catch { } cdp.Dispose(); }
            try { if (!process.WaitForExit(5000)) process.Kill(); } catch { } process.Dispose();
        }
    }
    private static Cdp ConnectDevTools(string profile)
    {
        var portFile = Path.Combine(profile, "DevToolsActivePort");
        string[] endpoint = null;
        WaitUntil(() =>
        {
            try { endpoint = File.ReadAllLines(portFile); return endpoint.Length >= 2; }
            catch (IOException) { return false; }
        }, 20000, "DevTools endpoint did not start: " + profile);
        return new Cdp("ws://127.0.0.1:" + endpoint[0] + endpoint[1]);
    }
    private static string Attach(Cdp cdp, string url)
    {
        string target = null;
        WaitUntil(() =>
        {
            var result = cdp.Call("Target.getTargets", new Dictionary<string, object>());
            foreach (Dictionary<string, object> item in (object[])result["targetInfos"]) if ((string)item["type"] == "page" && ((string)item["url"]).StartsWith(url)) { target = (string)item["targetId"]; return true; }
            return false;
        }, 15000, "Browser page did not open: " + url);
        var attached = cdp.Call("Target.attachToTarget", new Dictionary<string, object> { { "targetId", target }, { "flatten", true } });
        var session = (string)attached["sessionId"];
        WaitUntil(() => Evaluate(cdp, session, "document.readyState") == "complete" && Evaluate(cdp, session, "Boolean(document.querySelector('textarea'))") == "True", 10000, "Page did not finish loading");
        return session;
    }
    private static string Evaluate(Cdp cdp, string session, string expression, bool userGesture = false)
    {
        var result = cdp.Call("Runtime.evaluate", new Dictionary<string, object> { { "expression", expression }, { "returnByValue", true }, { "userGesture", userGesture } }, session);
        if (result.ContainsKey("exceptionDetails")) throw new Exception(Json.Serialize(result["exceptionDetails"]));
        var value = (Dictionary<string, object>)result["result"];
        return value.ContainsKey("value") ? Convert.ToString(value["value"]) : "";
    }
    private static IntPtr FindWindow(string title)
    {
        IntPtr found = IntPtr.Zero;
        WaitUntil(() => (found = LookupWindow(title)) != IntPtr.Zero, 5000, "Browser window not found: " + title);
        return found;
    }
    private static IntPtr LookupWindow(string title)
    {
        var found = IntPtr.Zero;
        NativeMethods.EnumWindows(delegate(IntPtr window, IntPtr state)
        {
            var name = new StringBuilder(512); GetWindowText(window, name, name.Capacity);
            var caption = name.ToString();
            if (!caption.StartsWith(title, StringComparison.Ordinal) &&
                caption.Replace('\\', '/').IndexOf("/" + title + "/launch.html", StringComparison.OrdinalIgnoreCase) < 0) return true;
            found = window;
            return false;
        }, IntPtr.Zero);
        return found;
    }
    private static void WaitUntil(Func<bool> condition, int timeout, string message)
    {
        var watch = Stopwatch.StartNew(); while (watch.ElapsedMilliseconds < timeout) { if (condition()) return; Pump(50); } throw new Exception(message);
    }
    private static void Pump(int milliseconds) { var watch = Stopwatch.StartNew(); while (watch.ElapsedMilliseconds < milliseconds) { Application.DoEvents(); Thread.Sleep(10); } }
    private sealed class Cdp : IDisposable
    {
        private readonly ClientWebSocket socket = new ClientWebSocket(); private int sequence;
        public Cdp(string endpoint) { socket.ConnectAsync(new Uri(endpoint), CancellationToken.None).GetAwaiter().GetResult(); }
        public Dictionary<string, object> Call(string method, Dictionary<string, object> parameters, string session = null)
        {
            var request = new Dictionary<string, object> { { "id", ++sequence }, { "method", method }, { "params", parameters } };
            if (session != null) request["sessionId"] = session;
            using (var timeout = new CancellationTokenSource(10000))
            {
                var bytes = Encoding.UTF8.GetBytes(Json.Serialize(request)); socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, timeout.Token).GetAwaiter().GetResult();
                while (true)
                {
                    using (var message = new MemoryStream())
                    {
                        WebSocketReceiveResult packet; var buffer = new byte[16384];
                        do { packet = socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token).GetAwaiter().GetResult(); if (packet.MessageType == WebSocketMessageType.Close) throw new IOException("Browser closed connection"); message.Write(buffer, 0, packet.Count); } while (!packet.EndOfMessage);
                        var result = (Dictionary<string, object>)Json.DeserializeObject(Encoding.UTF8.GetString(message.ToArray()));
                        if (!result.ContainsKey("id") || Convert.ToInt32(result["id"]) != sequence) continue;
                        if (result.ContainsKey("error")) throw new Exception(Json.Serialize(result["error"]));
                        return (Dictionary<string, object>)result["result"];
                    }
                }
            }
        }
        public void Dispose() { socket.Dispose(); }
    }
}
