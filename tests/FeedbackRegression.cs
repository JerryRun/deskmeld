using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Terminal.Wpf;

internal static class FeedbackRegression
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetGuiResources(IntPtr process, uint flags);
    private static string MemorySnapshot(string label)
    {
        using (var process = Process.GetCurrentProcess())
        {
            var hidden = process.Handle;
            var managed = GC.GetTotalMemory(true);
            return label + ": WS=" + Math.Round(process.WorkingSet64 / 1048576.0, 1) + "MB, Private=" +
                Math.Round(process.PrivateMemorySize64 / 1048576.0, 1) + "MB, Managed=" +
                Math.Round(managed / 1048576.0, 1) + "MB, Handles=" + process.HandleCount +
                ", GDI=" + GetGuiResources(hidden, 0) + ", USER=" + GetGuiResources(hidden, 1);
        }
    }

    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static object Call(object target, string name, params object[] args)
    {
        return target.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance, null, args.Select(a => a.GetType()).ToArray(), null).Invoke(target, args);
    }
    private static T Field<T>(object target, string name) { return (T)target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(target); }
    private static void Pump(int milliseconds) { var watch = Stopwatch.StartNew(); while (watch.ElapsedMilliseconds < milliseconds) { Application.DoEvents(); Thread.Sleep(10); } }
    private static void Until(Func<bool> condition, int timeout, string message) { var watch = Stopwatch.StartNew(); while (!condition() && watch.ElapsedMilliseconds < timeout) Pump(20); Check(condition(), message); }
    private static void Capture(Form form, string name)
    {
        form.Activate(); NativeMethods.SetForegroundWindow(form.Handle); Pump(200);
        Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "screenshots"));
        using (var bitmap = new Bitmap(form.Width, form.Height))
        {
            using (var graphics = Graphics.FromImage(bitmap)) graphics.CopyFromScreen(form.Location, Point.Empty, form.Size);
            bitmap.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "screenshots", name));
        }
    }

    public static void ApprovalGateway(string root)
    {
        using (var settings = new AgentGatewaySettingsDialog("http://localhost:1234", "test-token"))
        {
            settings.Show();
            var token = Field<TextBox>(settings, "token");
            var reveal = token.Parent.Controls.OfType<Button>().Single();
            Check(token.UseSystemPasswordChar && token.Right < reveal.Left, "The masked token has room for its reveal button");
            reveal.PerformClick();
            Check(!token.UseSystemPasswordChar && settings.Token == "test-token", "The eye reveals the existing token");
            reveal.PerformClick();
            Check(token.UseSystemPasswordChar, "The eye hides the token again");
        }

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var sockets = 0;
        var closeFirst = new TaskCompletionSource<bool>();
        var stop = new TaskCompletionSource<bool>();
        var server = Task.Run(async () =>
        {
            var connections = new List<Task>();
            while (true)
            {
                TcpClient client;
                try { client = await listener.AcceptTcpClientAsync(); }
                catch (ObjectDisposedException) { break; }
                catch (SocketException) { if (stop.Task.IsCompleted) break; throw; }
                connections.Add(ServeApprovalConnection(client, () => Interlocked.Increment(ref sockets), closeFirst.Task, stop.Task));
            }
            await Task.WhenAll(connections);
        });
        try
        {
            var address = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port;
            using (var service = new AgentApprovalService())
            using (var dropdown = new AgentApprovalDropdown(service, () => false))
            {
                service.Changed += dropdown.RefreshItems;
                dropdown.Show();
                var dot = Field<ApprovalConnectionDot>(dropdown, "connectionDot");
                var title = Field<Label>(dropdown, "countLabel");
                Check(title.Parent.Controls.OfType<Button>().Single().AccessibleName == "网关设置", "The header has no manual connection controls");
                Check(dot.Left > title.Right && !dot.Connected, "The red connection dot is visible next to the approvals title");
                service.Configure(address, "test-token");
                Until(() => dot.Connected, 5000, "A live WebSocket turns the dot green");
                closeFirst.SetResult(true);
                Until(() => !dot.Connected, 5000, "A dropped WebSocket turns the dot red");
                Until(() => dot.Connected && Volatile.Read(ref sockets) == 2, 5000, "A dropped WebSocket reconnects automatically");
                service.Changed -= dropdown.RefreshItems;
            }
            ApprovalButtonToggle(root, address);
        }
        finally { stop.SetResult(true); listener.Stop(); server.GetAwaiter().GetResult(); }
    }

    private static void ApprovalButtonToggle(string root, string address)
    {
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Public | BindingFlags.Static).SetValue(null, root);
        using (var form = new MainForm())
        {
            form.Runtime.AgentApprovals.Configure(address, "test-token");
            form.Show();
            var button = Field<ApprovalIndicatorButton>(form, "approvalButton");
            foreach (var state in new[] { FormWindowState.Maximized, FormWindowState.Normal })
            {
                form.WindowState = state;
                Pump(50);
                button.PerformClick();
                var dropdown = Field<AgentApprovalDropdown>(form, "approvalDropdown");
                Check(dropdown.Visible && dropdown.Owner == form && form.WindowState == state, "First approval click opens its list without changing the window state");
                button.PerformClick();
                Pump(50);
                var current = Field<AgentApprovalDropdown>(form, "approvalDropdown");
                Check(dropdown.IsDisposed && (current == null || !current.Visible) && form.Visible && form.WindowState == state,
                    "Repeating the approval click dismisses the list and keeps the owner visible in its original state");
            }
            form.Close();
        }
    }

    private static async Task ServeApprovalConnection(TcpClient client, Func<int> countSocket, Task closeFirst, Task stop)
    {
        using (client)
        using (var stream = client.GetStream())
        using (var reader = new StreamReader(stream, Encoding.ASCII))
        {
            string key = null;
            string line;
            while (!String.IsNullOrEmpty(line = await reader.ReadLineAsync()))
            {
                const string header = "Sec-WebSocket-Key:";
                if (line.StartsWith(header, StringComparison.OrdinalIgnoreCase)) key = line.Substring(header.Length).Trim();
            }
            if (key == null)
            {
                var response = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 11\r\nConnection: close\r\n\r\n{\"data\":[]}");
                await stream.WriteAsync(response, 0, response.Length);
                return;
            }
            var number = countSocket();
            string accept;
            using (var sha = SHA1.Create())
                accept = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
            var upgrade = Encoding.ASCII.GetBytes("HTTP/1.1 101 Switching Protocols\r\nConnection: Upgrade\r\nUpgrade: websocket\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n");
            await stream.WriteAsync(upgrade, 0, upgrade.Length);
            if (number == 1 && await Task.WhenAny(closeFirst, stop) == closeFirst)
            {
                var frame = new byte[] { 0x88, 2, 3, 232 };
                await stream.WriteAsync(frame, 0, frame.Length);
            }
            else await stop;
        }
    }
    public static void Borders()
    {
        using (var form = new Form { Size = new Size(1000, 700), TopMost = true })
        using (var workspace = new Workspace("Borders"))
        {
            form.Controls.Add(workspace);
            var a = new Panel { BackColor = Color.White }; var b = new Panel { BackColor = Color.White }; var c = new Panel { BackColor = Color.White };
            workspace.AddPane(a); workspace.AddPane(b); workspace.AddPane(c, PaneSplitDirection.TopBottom);
            form.Show(); Pump(100);
            var blue = Color.FromArgb(76, 194, 255).ToArgb(); var gray = Color.FromArgb(184, 191, 203).ToArgb();
            foreach (var active in new[] { b, c, a })
            {
                workspace.ActivePane = active; Pump(30);
                using (var bitmap = new Bitmap(workspace.Width, workspace.Height))
                {
                    workspace.DrawToBitmap(bitmap, workspace.ClientRectangle);
                    Check(bitmap.GetPixel(a.Right, b.Top + 20).ToArgb() == (active == b || active == a ? blue : gray), "Top half of ancestor separator must match only the adjacent active pane");
                    Check(bitmap.GetPixel(a.Right, c.Top + 20).ToArgb() == (active == c || active == a ? blue : gray), "Bottom half of ancestor separator must match only the adjacent active pane");
                    Check(bitmap.GetPixel(b.Left + 20, b.Bottom).ToArgb() == (active == a ? gray : blue), "Highlight selected pane internal horizontal edge");
                    Check(bitmap.GetPixel(0, 0).ToArgb() != blue && bitmap.GetPixel(bitmap.Width - 1, bitmap.Height - 1).ToArgb() != blue, "Never highlight outer work area edges");
                }
            }
            workspace.ActivePane = c; Capture(form, "selected-pane-edges.png"); form.Close();
        }
        Console.WriteLine("PASS selected pane edge segments and no outer highlight");
    }
    public static void TabsAndLauncher(string root)
    {
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Public | BindingFlags.Static).SetValue(null, Path.Combine(root, "feedback-ui"));
        using (var form = new MainForm())
        {
            form.WindowState = FormWindowState.Normal; form.Size = new Size(1150, 760); form.Show(); Pump(100);
            var workspaces = Field<List<Workspace>>(form, "workspaces");
            var initialStrip = Field<FlowLayoutPanel>(form, "tabButtons"); var initialActions = Field<Panel>(form, "tabActions");
            var originalWorkspace = workspaces[0];
            var initialHolder = initialStrip.Controls.Cast<Control>().Single(control => control.Tag == originalWorkspace);
            var initialTab = initialHolder.Controls.OfType<WorkspaceTabButton>().Single();
            Check(Convert.ToBoolean(typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form, null)),
                "The main window uses double buffering while switching content panes");
            Check(Math.Abs(initialActions.Left - initialHolder.Right - initialHolder.Margin.Right) <= 2, "Workspace actions follow the last tab while there is spare room");
            var launcher = workspaces[0].Launchers[0]; Capture(form, "new-pane-refined.png");
            var urlField = Field<TextBox>(launcher, "url"); urlField.SelectAll(); launcher.FocusBrowser(); Pump(50);
            Check(urlField.SelectionLength == 0 && urlField.SelectionStart == urlField.TextLength,
                "New pane address focus keeps the caret without selecting all text");
            launcher.SetStartupLoading("正在恢复测试工作区…");
            Check(Field<ToolChoiceButton[]>(launcher, "choices").All(choice => !choice.Visible), "Startup recovery hides the new-pane choices");
            Check(Field<LoadingIndicator>(launcher, "loader").Visible, "Startup recovery displays a loading indicator");
            var startupCard = Field<RoundedCard>(launcher, "card");
            Check(startupCard.BackColor == launcher.BackColor && startupCard.BorderColor == launcher.BackColor,
                "Startup recovery placeholder has no card border or background");
            launcher.SetError("测试完成");
            Check(startupCard.BackColor != launcher.BackColor, "Normal launcher restores the card background");
            launcher.SetBrowser("powershell"); Check(launcher.BrowserKind == "powershell", "Terminal tool selection"); Capture(form, "new-terminal-refined.png");
            launcher.SetBrowser("chrome"); launcher.SetPrivateMode(true); Check(launcher.PrivateMode, "Privacy toggle");
            launcher.Size = new Size(300, 620); launcher.PerformLayout();
            var card = launcher.Controls[0]; Check(card.Width <= launcher.ClientSize.Width, "Creation card fits a narrow pane");
            Call(form, "AddWorkspace", "新增标签稳定性");
            Check(ReferenceEquals(initialHolder, initialStrip.Controls.Cast<Control>().Single(control => control.Tag == originalWorkspace)),
                "Adding a tab reuses existing tab controls instead of rebuilding the strip");
            var stableWorkspace = workspaces.Last(); var stableLauncher = stableWorkspace.Launchers[0];
            Check(!stableLauncher.HorizontalScroll.Visible && !stableLauncher.VerticalScroll.Visible,
                "A newly created tab never paints a transient scrollbar frame");
            Check(!stableLauncher.IsHandleCreated || !stableLauncher.AutoScroll,
                "The new launcher defers native scrolling until it has a real pane size");
            Call(form, "MoveWorkspaceInTabStrip", stableWorkspace, 0);
            Check(ReferenceEquals(initialTab, initialStrip.Controls.Cast<Control>().Single(control => control.Tag == originalWorkspace).Controls.OfType<WorkspaceTabButton>().Single()),
                "Moving a tab preserves its existing tab controls");
            var stableHolder = initialStrip.Controls.Cast<Control>().Single(control => control.Tag == stableWorkspace);
            var stableTab = stableHolder.Controls.OfType<WorkspaceTabButton>().Single();
            Call(form, "CloseWorkspace", originalWorkspace); Pump(20);
            Check(workspaces.Contains(stableWorkspace) && ReferenceEquals(stableHolder, initialStrip.Controls.Cast<Control>().Single(control => control.Tag == stableWorkspace)) &&
                ReferenceEquals(stableTab, stableHolder.Controls.OfType<WorkspaceTabButton>().Single()),
                "Closing another tab preserves the selected tab controls");
            Call(form, "AddLauncher", (string)"https://example.org/", PaneSplitDirection.TopBottom); Pump(100);
            Call(form, "ClosePane", workspaces[0]); Pump(100);
            for (int i = 0; i < 11; i++) Call(form, "AddWorkspace", "工作区 " + (i + 2));
            Pump(100); var strip = Field<FlowLayoutPanel>(form, "tabButtons"); var actions = Field<Panel>(form, "tabActions");
            Check(strip.Controls.Count == 12, "All twelve workspaces have a tab header");
            Check(strip.Controls.Cast<Control>().All(c => c.Width < 180), "Headers shrink when there are many workspaces");
            Check(strip.Controls.Cast<Control>().All(c => c.Right <= strip.ClientSize.Width), "All tab headers fit before action controls");
            Check(strip.Controls.Cast<Control>().OfType<Panel>().Where(c => c.Tag is Workspace).SelectMany(holder => holder.Controls.OfType<Button>()).Where(button => button.AccessibleName != "关闭标签页").All(button => !button.AutoEllipsis), "Narrow workspace titles do not use ellipses");
            Check(strip.Controls.Cast<Control>().OfType<Panel>().Where(c => c.Tag is Workspace).All(holder => holder.Controls.OfType<Button>().Any(button => button.Text == ((Workspace)holder.Tag).Text && button.Width >= 24)), "Workspace names remain represented as tabs when the bar is full");
            var rootPanel = (TableLayoutPanel)form.Controls[0]; var header = (TableLayoutPanel)rootPanel.GetControlFromPosition(0, 0); var captions = (FlowLayoutPanel)header.GetControlFromPosition(1, 0);
            Check(captions.Padding.Left >= 58, "Window caption group leaves a draggable gap after workspace actions");
            Check(actions.Visible && actions.Right == actions.Parent.ClientSize.Width, "Workspace actions pin to the right when the tab strip fills");
            Capture(form, "tabs-twelve.png");
            form.Size = new Size(780, 650); Pump(100);
            Check(strip.Controls.Cast<Control>().All(c => c.Right <= strip.ClientSize.Width), "Headers adapt to window resize");
            Check(strip.Controls.Cast<Control>().OfType<Panel>().Where(c => c.Tag is Workspace).All(holder => holder.Controls.OfType<Button>().Any(button => button.Text == ((Workspace)holder.Tag).Text)), "Narrow title text remains associated with each workspace");
            Check(actions.Controls.Cast<Control>().All(c => c.Visible && c.Right <= actions.Width), "Both actions stay visible in a narrow window");
            Check(!workspaces.Last().Launchers[0].HorizontalScroll.Visible, "Narrow window with a fitting card must not have a stale horizontal scrollbar");
            CheckSelectedTabVisible(form, workspaces.Last());
            for (int i = 0; i < 4; i++) Call(form, "AddWorkspace", "新增工作区 " + (i + 13));
            Pump(150);
            Check(workspaces.Count == 16, "Workspaces can continue to be added after the tab strip reaches its minimum width");
            CheckSelectedTabVisible(form, workspaces.Last());
            Capture(form, "tabs-twelve-narrow.png");
            var lastHolder = strip.Controls[strip.Controls.Count - 1];
            ((Button)lastHolder.Controls.Cast<Control>().First(c => c.AccessibleName == "关闭标签页")).PerformClick(); Pump(100);
            Check(workspaces.Count == 15, "Closing through actual tab button works after overflow");
            form.Close(); Pump(100);
        }
        Console.WriteLine("PASS refined launcher, narrow layout, adaptive tab widths and reserved actions");
    }
    public static void InitialPowerShellTab()
    {
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Public | BindingFlags.Static).SetValue(null, Path.Combine(Path.GetTempPath(), "DeskMeld-initial-tab-" + Guid.NewGuid().ToString("N")));
        using (var form = new MainForm(null, WindowLaunchMode.Primary, false, (browser, arguments) => { }, 1000, true, true))
        {
            form.WindowState = FormWindowState.Normal; form.Size = new Size(1000, 700); form.Show(); Pump(100);
            var workspaces = Field<List<Workspace>>(form, "workspaces");
            Check(workspaces.Count == 1, "PowerShell fallback creates the initial tab immediately");
            var workspace = workspaces[0];
            Check(workspace.TabIcon != WorkspaceTabIcon.None, "The initial PowerShell tab has its icon before any pane is added");
            var strip = Field<FlowLayoutPanel>(form, "tabButtons");
            var tab = strip.Controls.Cast<Control>().Single(control => control.Tag == workspace).Controls.OfType<WorkspaceTabButton>().Single();
            Check(tab.IconKind == workspace.TabIcon, "The initial tab renders the PowerShell icon on first paint");
            using (var bitmap = new Bitmap(tab.Width, tab.Height))
            {
                tab.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                int colored = 0;
                for (int y = 4; y < bitmap.Height - 4; y++)
                    for (int x = 4; x < Math.Min(30, bitmap.Width); x++)
                    {
                        var pixel = bitmap.GetPixel(x, y);
                        if (Math.Max(pixel.R, Math.Max(pixel.G, pixel.B)) - Math.Min(pixel.R, Math.Min(pixel.G, pixel.B)) > 25) colored++;
                    }
                Check(colored > 10, "The initial PowerShell icon is actually painted into the tab, colored pixels=" + colored);
                Directory.CreateDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "screenshots"));
                bitmap.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "screenshots", "initial-admin-powershell-tab.png"));
            }
            form.Close(); Pump(50);
        }
        Console.WriteLine("PASS initial PowerShell icon");
    }
    public static void DropWindowIsPreparedBeforeShown()
    {
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Public | BindingFlags.Static).SetValue(null, Path.Combine(Path.GetTempPath(), "DeskMeld-drop-window-" + Guid.NewGuid().ToString("N")));
        var runtime = new DeskMeldRuntime();
        using (var source = new MainForm(runtime, WindowLaunchMode.Primary, false, (browser, arguments) => { }, 1000))
        {
            source.WindowState = FormWindowState.Normal; source.Size = new Size(900, 600);
            source.Location = new Point(20, 20); source.Show(); Pump(100);
            var workspaces = Field<List<Workspace>>(source, "workspaces");
            var workspace = workspaces[0];
            var target = source.CreateNewWindowForDrop(new Point(320, 260));
            Check(!target.Visible, "A drag-out window stays hidden until its first tab and pane are attached");
            Check(source.DetachWorkspaceForTransfer(workspace), "The dragged workspace detaches from its source window");
            target.AttachWorkspaceFromTransfer(workspace, 0);
            Check(!target.Visible && target.WorkspaceIndex(workspace) == 0,
                "The drag-out window is fully prepared before its first paint");
            target.Show(); Pump(100);
            Check(target.Visible && target.WorkspaceIndex(workspace) == 0, "The prepared drag-out window shows with the transferred tab");
            target.Close(); Pump(50);
        }
        runtime.Dispose();
        Console.WriteLine("PASS drag-out window prepared before show");
    }
    private static void CheckSelectedTabVisible(MainForm form, Workspace selected)
    {
        var strip = Field<FlowLayoutPanel>(form, "tabButtons"); var viewport = Field<Panel>(form, "tabViewport");
        var holder = strip.Controls.Cast<Control>().Single(control => control.Tag == selected);
        var visible = viewport.RectangleToScreen(viewport.ClientRectangle);
        var backward = Field<Button>(form, "tabBackward"); var forward = Field<Button>(form, "tabForward");
        if (backward.Visible) { visible.X += backward.Width; visible.Width -= backward.Width; }
        if (forward.Visible) visible.Width -= forward.Width;
        var tab = holder.RectangleToScreen(holder.ClientRectangle);
        Check(visible.Width > 0 && visible.IntersectsWith(tab), "The newly selected last tab stays visible after overflow");
    }
    public static void Scrollbar(string root)
    {
        using (var form = new Form { Size = new Size(900, 600), TopMost = true, Text = "DeskMeld terminal scrollbar test" })
        {
            var tile = new TerminalTile(root) { Dock = DockStyle.Fill };
            Check(!tile.ScrollbarVisible, "An unopened terminal has no scrollbar");
            form.Controls.Add(tile); form.Show();
            Until(() => tile.Session.TermProcIsStarted, 15000, "Terminal starts"); Pump(1500);
            Check(!tile.ScrollbarVisible, "A fresh PowerShell prompt does not show an empty scrollbar");
            var terminal = Field<TerminalControl>(tile, "terminal");
            ((ITerminalConnection)tile.Session).WriteInput("function prompt { $global:DeskMeldPromptCounter++; \"PS $PWD [$global:DeskMeldPromptCounter]> \" }\r");
            Pump(500);
            for (int i = 0; i < 4; i++) { ((ITerminalConnection)tile.Session).WriteInput("\r"); Pump(100); }
            Check(!tile.ScrollbarVisible, "A few blank Enter presses do not show a scrollbar before the screen fills");
            for (int i = 4; i < 80; i++) { ((ITerminalConnection)tile.Session).WriteInput("\r"); Pump(70); }
            Pump(500);
            var bar = (System.Windows.Controls.Primitives.ScrollBar)terminal.FindName("scrollbar");
            Check(tile.ScrollbarMaximum > 10, "Empty prompts create native scrollback history");
            Capture(form, "terminal-enter-prompts.png");
            bar.ApplyTemplate();
            var promptTrack = (System.Windows.Controls.Primitives.Track)bar.Template.FindName("PART_Track", bar);
            int promptContentBefore = TerminalContentHash(form);
            DragThumbToTop(promptTrack); Pump(200);
            Check(bar.Value < bar.Maximum / 4, "The native scrollbar moves through prompt-only scrollback");
            Check(TerminalContentHash(form) != promptContentBefore, "Prompt-only scrollback restores earlier PowerShell prompts");
            Capture(form, "terminal-enter-history-top.png");
            var container = terminal.FindName("termContainer");
            container.GetType().GetMethod("UserScroll", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(container, new object[] { (int)bar.Maximum });
            Pump(200);
            var beforeCommand = tile.ScrollbarMaximum;
            ((ITerminalConnection)tile.Session).WriteInput("123123\r");
            Until(() => tile.ScrollbarMaximum > beforeCommand, 10000, "A typed command followed by Enter adds to scrollback");
            Pump(300);
            ((ITerminalConnection)tile.Session).WriteInput("1..100 | ForEach-Object { Write-Output ('output line ' + $_) }\r");
            Until(() => tile.ScrollbarMaximum > 80, 15000, "Command output creates native terminal scrollback"); Pump(300);
            Capture(form, "terminal-thin-scrollbar.png");
            var fontPreference = TerminalPreferences.GetFont();
            Check(tile.TerminalFontFace == fontPreference.Item1 && tile.TerminalFontSize == fontPreference.Item2, "The saved Windows PowerShell font family and size are applied");
            var containerHost = terminal.FindName("termContainer") as System.Windows.Interop.HwndHost;
            var element = System.Windows.Automation.AutomationElement.FromHandle(containerHost.Handle);
            object pattern;
            Check(element.TryGetCurrentPattern(System.Windows.Automation.TextPattern.Pattern, out pattern), "Terminal exposes rendered text font information");
            var range = ((System.Windows.Automation.TextPattern)pattern).DocumentRange;
            Check(Convert.ToString(range.GetAttributeValue(System.Windows.Automation.TextPattern.FontNameAttribute)) == fontPreference.Item1, "Rendered terminal font family matches Windows PowerShell");
            bar.ApplyTemplate();
            var track = (System.Windows.Controls.Primitives.Track)bar.Template.FindName("PART_Track", bar);
            Check(track != null && track.Thumb.ActualHeight > 0, "Native terminal scrollbar has a working track and thumb");
            var handle = (System.Windows.Controls.Border)track.Thumb.Template.FindName("Handle", track.Thumb);
            Check(Math.Abs(handle.ActualWidth - 2) < 0.1, "The idle scrollbar thumb is a two-pixel line like Windows Terminal");
            Check(bar.Maximum > 50, "Repeated prompts produce a useful scrollback range");
            int before = TerminalContentHash(form);
            var thumb = track.Thumb;
            DragThumbToTop(track); Pump(250);
            Check(bar.Value < bar.Maximum / 4, "Dragging the real thumb scrolls to the top of the buffer");
            Check(TerminalContentHash(form) != before, "Dragging changes the terminal content, not only the thumb position");
            Capture(form, "terminal-scrolled-top.png");
            tile.Shutdown(); form.Controls.Remove(tile); tile.Dispose();
            Until(() => tile.SessionTask.IsCompleted, 10000, "Terminal shutdown finishes");
            form.Close();
        }
        Console.WriteLine("PASS auto-hidden terminal scrollbar and scrollback thumb");
    }
    private static void DragThumbToTop(System.Windows.Controls.Primitives.Track track)
    {
        var thumb = track.Thumb;
        var start = thumb.PointToScreen(new System.Windows.Point(thumb.ActualWidth / 2, thumb.ActualHeight / 2));
        var end = track.PointToScreen(new System.Windows.Point(track.ActualWidth / 2, 0));
        NativeMethods.SetCursorPos((int)start.X, (int)start.Y); NativeMethods.mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero); Pump(30);
        for (int step = 1; step <= 12; step++) { NativeMethods.SetCursorPos((int)start.X, (int)(start.Y + (end.Y - start.Y) * step / 12)); Pump(20); }
        NativeMethods.mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
    }
    private static int TerminalContentHash(Form form)
    {
        // Compare only text rows, away from the mouse, scrollbar and blinking cursor.
        var area = new Rectangle(form.PointToScreen(new Point(20, 50)), new Size(Math.Max(1, form.ClientSize.Width - 40), 140));
        using (var bitmap = new Bitmap(area.Width, area.Height))
        {
            using (var graphics = Graphics.FromImage(bitmap)) graphics.CopyFromScreen(area.Location, Point.Empty, area.Size);
            int hash = 17;
            unchecked { for (int y = 0; y < bitmap.Height; y += 2) for (int x = 0; x < bitmap.Width; x += 2) hash = hash * 31 + bitmap.GetPixel(x, y).ToArgb(); }
            return hash;
        }
    }
    public static void CloseStress(string root)
    {
        typeof(AppConfiguration).GetField("DirectoryPath", BindingFlags.Public | BindingFlags.Static).SetValue(null, Path.Combine(root, "stress-ui"));
        var terminalReferences = new List<WeakReference>();
        var terminalProcesses = new List<EasyWindowsTerminalControl.Internals.IProcess>();
        long managedBefore = 0;
        using (var form = new MainForm())
        {
            form.WindowState = FormWindowState.Normal; form.Size = new Size(1000, 650); form.Show(); Pump(100);
            managedBefore = GC.GetTotalMemory(true);
            Console.WriteLine(MemorySnapshot("memory before terminal close cycles"));
            var workspaces = Field<List<Workspace>>(form, "workspaces");
            for (int i = 0; i < 24; i++)
            {
                Call(form, "AddWorkspace", "Close stress " + i); Pump(10);
                var workspace = workspaces.Last(); var launcher = workspace.Launchers[0];
                launcher.SetBrowser("powershell"); launcher.SetUrl(root);
                Call(form, "LauncherSubmitted", launcher, "powershell", root);
                var terminal = workspace.Panes.OfType<TerminalTile>().Single();
                terminalReferences.Add(new WeakReference(terminal));
                if (terminal.Session.Process != null) terminalProcesses.Add(terminal.Session.Process);
                if (i % 3 != 0)
                {
                    Until(() => terminal.Session.TermProcIsStarted, 15000, "Stress terminal starts");
                    ((ITerminalConnection)terminal.Session).WriteInput("while ($true) { Write-Output 'DeskMeld close stress'; Start-Sleep -Milliseconds 5 }\r");
                    Pump(100);
                }
                if (i % 3 == 2) { Call(form, "SelectWorkspace", workspaces[0]); Pump(10); }
                var strip = Field<FlowLayoutPanel>(form, "tabButtons"); Pump(10);
                var holder = strip.Controls.Cast<Control>().Single(c => c.Tag == workspace);
                var close = holder.Controls.OfType<Button>().Single(c => c.AccessibleName == "关闭标签页"); close.PerformClick(); Pump(10);
                Check(!workspaces.Contains(workspace), "Closed terminal workspace must be removed");
                Console.WriteLine("PASS terminal close cycle " + (i + 1));
            }
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); Pump(1000);
            Console.WriteLine(MemorySnapshot("memory after terminal close cycles"));
            form.Close(); Pump(50);
        }
        Until(() => terminalProcesses.All(process => process == null || process.HasExited), 15000, "All closed terminal processes must exit");
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); Pump(1000);
        Console.WriteLine(MemorySnapshot("memory after terminal tasks finish"));
        var managedAfter = GC.GetTotalMemory(true);
        var aliveTerminals = terminalReferences.Count(reference => reference.IsAlive);
        Check(aliveTerminals == 0, "Closed terminal controls are collected, still alive=" + aliveTerminals);
        Check(managedAfter <= managedBefore + 16L * 1024 * 1024,
            "Managed memory returns after terminal close cycles, before=" + managedBefore + ", after=" + managedAfter);
        Check(terminalProcesses.All(process => process == null || process.HasExited), "No closed terminal process is left running");
        Console.WriteLine("PASS 24 close cycles: immediate startup, live output, and inactive workspaces");
    }
}
