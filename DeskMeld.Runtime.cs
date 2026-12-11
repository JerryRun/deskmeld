using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml.Serialization;


public sealed class WindowSessionBookmark
{
    public int Left { get; set; }
    public int Top { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public bool Maximized { get; set; }
    public bool Active { get; set; }
    public int SelectedIndex { get; set; }
    public List<WorkspaceBookmark> Workspaces { get; set; }
    public WindowSessionBookmark() { Workspaces = new List<WorkspaceBookmark>(); }
}

internal enum WindowLaunchMode
{
    Primary,
    Secondary
}

internal sealed class WorkspaceDragData
{
    public readonly MainForm Source;
    public readonly Workspace Workspace;
    public WorkspaceDragData(MainForm source, Workspace workspace) { Source = source; Workspace = workspace; }
}

internal sealed class WorkspaceDropRequest
{
    public readonly MainForm Source;
    public readonly MainForm Target;
    public readonly Workspace Workspace;
    public readonly int Index;
    public WorkspaceDropRequest(MainForm source, MainForm target, Workspace workspace, int index)
    {
        Source = source; Target = target; Workspace = workspace; Index = index;
    }
}

internal sealed class DeskMeldApplicationContext : ApplicationContext
{
    private readonly DeskMeldRuntime runtime;

    public DeskMeldApplicationContext(DeskMeldRuntime runtime)
    {
        this.runtime = runtime;
        runtime.AllWindowsClosed += RuntimeAllWindowsClosed;
    }

    private void RuntimeAllWindowsClosed()
    {
        runtime.AllWindowsClosed -= RuntimeAllWindowsClosed;
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && runtime != null) runtime.AllWindowsClosed -= RuntimeAllWindowsClosed;
        base.Dispose(disposing);
    }
}

internal sealed class DeskMeldRuntime : IDisposable
{
    internal const string WorkspaceDragFormat = "DeskMeld.WorkspaceTab";
    private const string SplitDownSetting = "splitDownShortcut=";
    private const string PowerShellSetting = "powerShellShortcut=";
    private readonly string settingsFile = Path.Combine(AppConfiguration.DirectoryPath, "settings.txt");
    private readonly string windowSessionFile = Path.Combine(AppConfiguration.DirectoryPath, "window-session.xml");
    private readonly List<MainForm> windows = new List<MainForm>();
    private readonly System.Windows.Forms.Timer sessionTimer = new System.Windows.Forms.Timer { Interval = 2000 };
    private string lastWindowSessionXml;
    private NativeMethods.KeyboardHookProc keyboardCallback;
    private IntPtr keyboardHook;
    private NativeMethods.KeyboardHookProc mouseCallback;
    private IntPtr mouseHook;
    private uint mouseHookThreadId;
    private NativeMethods.WinEventProc browserEventCallback;
    private IntPtr browserEventHook;
    private readonly HashSet<int> heldGlobalKeys = new HashSet<int>();
    private bool globalControlDown;
    private bool globalShiftDown;
    private bool globalAltDown;
    internal readonly AgentApprovalService AgentApprovals = new AgentApprovalService();

    internal readonly List<FavoriteItem> FavoriteItems = new List<FavoriteItem>();
    internal readonly List<WorkspaceBookmark> WorkspaceFavorites = new List<WorkspaceBookmark>();
    internal readonly Dictionary<BrowserLaunchPage, string> PendingBrowserWindows = new Dictionary<BrowserLaunchPage, string>();
    internal readonly Dictionary<Workspace, List<BrowserLauncherTile>> StartupPending = new Dictionary<Workspace, List<BrowserLauncherTile>>();
    internal readonly SemaphoreSlim BrowserLaunchLock = new SemaphoreSlim(1, 1);
    internal readonly Task<string[]> WslDistributions;
    internal readonly List<WindowSessionBookmark> RestoredWindowSessions = new List<WindowSessionBookmark>();
    internal bool FavoritesLoaded { get; set; }
    internal bool WorkspaceFavoritesLoaded { get; set; }
    internal bool SettingsLoaded { get; private set; }
    internal Keys BroadcastShortcut = Keys.Control | Keys.Shift | Keys.Enter;
    internal Keys SplitRightShortcut = Keys.Control | Keys.Shift | Keys.Oemplus;
    internal Keys SplitDownShortcut = Keys.None;
    internal Keys PowerShellShortcut = Keys.None;
    internal bool AutoOpenWorkspaceFavorites = true;
    internal MainForm ActiveWindow { get; private set; }
    internal WorkspaceDropRequest PendingDrop { get; set; }
    internal string LastDropError;
    internal event Action FavoritesChanged;
    internal event Action SettingsChanged;
    internal event Action AllWindowsClosed;

    internal int WindowCount { get { return windows.Count; } }
    internal IList<MainForm> Windows { get { return windows.AsReadOnly(); } }

    internal DeskMeldRuntime()
    {
        WslDistributions = WslShell.ListDistributionsAsync();
        WslDistributions.ContinueWith(task => Trace.WriteLine(task.Exception),
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        sessionTimer.Tick += delegate { SaveWindowSession(); };
    }

    internal void LoadWindowSession()
    {
        RestoredWindowSessions.Clear();
        if (!File.Exists(windowSessionFile)) return;
        try
        {
            using (var stream = File.OpenRead(windowSessionFile))
            {
                var sessions = (List<WindowSessionBookmark>)new XmlSerializer(typeof(List<WindowSessionBookmark>)).Deserialize(stream);
                if (sessions != null) RestoredWindowSessions.AddRange(sessions.Where(item => item != null && item.Workspaces != null));
            }
        }
        catch (Exception error) { Trace.WriteLine(error); }
    }

    internal void SaveWindowSession()
    {
        if (windows.Count == 0) return;
        try
        {
            var sessions = new List<WindowSessionBookmark>();
            var active = ActiveWindow;
            foreach (var window in windows.ToArray())
            {
                if (window.IsDisposed || window.Disposing) continue;
                var session = window.CaptureWindowSession();
                if (session == null || session.Workspaces.Count == 0) continue;
                session.Active = window == active;
                sessions.Add(session);
            }
            if (sessions.Count == 0) return;
            var serializer = new XmlSerializer(typeof(List<WindowSessionBookmark>));
            var text = new StringWriter();
            serializer.Serialize(text, sessions);
            var xml = text.ToString().Replace("encoding=\"utf-16\"", "encoding=\"utf-8\"");
            if (xml == lastWindowSessionXml) return;
            Directory.CreateDirectory(Path.GetDirectoryName(windowSessionFile));
            var temporary = windowSessionFile + ".tmp";
            File.WriteAllText(temporary, xml, new UTF8Encoding(false));
            if (File.Exists(windowSessionFile)) File.Replace(temporary, windowSessionFile, null);
            else File.Move(temporary, windowSessionFile);
            lastWindowSessionXml = xml;
        }
        catch (Exception error) { Trace.WriteLine(error); }
    }

    internal MainForm WindowForWorkspace(Workspace workspace)
    {
        if (workspace == null) return null;
        return windows.FirstOrDefault(window => !window.IsDisposed && !window.Disposing && window.WorkspaceIndex(workspace) >= 0);
    }

    internal MainForm WindowForLauncher(BrowserLauncherTile launcher)
    {
        if (launcher == null) return null;
        return windows.FirstOrDefault(window => !window.IsDisposed && !window.Disposing && window.ContainsLauncher(launcher));
    }

    internal MainForm WindowForPane(Control pane)
    {
        if (pane == null) return null;
        return windows.FirstOrDefault(window => !window.IsDisposed && !window.Disposing && window.ContainsPane(pane));
    }

    internal void RegisterWindow(MainForm window)
    {
        if (window == null || windows.Contains(window)) return;
        windows.Add(window);
        ActivateWindow(window);
        EnsureGlobalHooks();
        sessionTimer.Start();
    }

    internal void UnregisterWindow(MainForm window)
    {
        if (window == null) return;
        if (windows.Count == 1 && windows[0] == window) SaveWindowSession();
        windows.Remove(window);
        if (ActiveWindow == window) ActiveWindow = windows.LastOrDefault();
        if (windows.Count == 0)
        {
            sessionTimer.Stop();
            SaveWindowSession();
            DisposeGlobalHooks();
            var handler = AllWindowsClosed;
            if (handler != null) handler();
        }
    }

    internal void ActivateWindow(MainForm window)
    {
        if (window == null || window.IsDisposed || window.Disposing || !windows.Contains(window)) return;
        ActiveWindow = window;
        windows.Remove(window);
        windows.Add(window);
    }

    private void EnsureGlobalHooks()
    {
        if (keyboardHook == IntPtr.Zero)
        {
            keyboardCallback = HandleGlobalKeyboard;
            keyboardHook = NativeMethods.SetWindowsHookEx(13, keyboardCallback, NativeMethods.GetModuleHandle(null), 0);
            if (keyboardHook == IntPtr.Zero) Trace.WriteLine("Global keyboard hook failed: " + System.Runtime.InteropServices.Marshal.GetLastWin32Error());
        }
        if (mouseHookThreadId == 0)
        {
            var mouseThread = new System.Threading.Thread(delegate()
            {
                using (var context = new ApplicationContext())
                {
                    mouseHookThreadId = NativeMethods.GetCurrentThreadId();
                    mouseCallback = HandleGlobalMouse;
                    mouseHook = NativeMethods.SetWindowsHookEx(14, mouseCallback, NativeMethods.GetModuleHandle(null), 0);
                    try { Application.Run(context); }
                    finally
                    {
                        if (mouseHook != IntPtr.Zero) NativeMethods.UnhookWindowsHookEx(mouseHook);
                        mouseHook = IntPtr.Zero; mouseHookThreadId = 0;
                    }
                }
            });
            mouseThread.IsBackground = true;
            mouseThread.SetApartmentState(System.Threading.ApartmentState.STA);
            mouseThread.Start();
        }
        if (browserEventHook == IntPtr.Zero)
        {
            browserEventCallback = HandleGlobalWindowEvent;
            browserEventHook = NativeMethods.SetWinEventHook(0x8002, 0x800C, IntPtr.Zero, browserEventCallback, 0, 0, 2);
        }
    }

    private void DisposeGlobalHooks()
    {
        if (keyboardHook != IntPtr.Zero) { NativeMethods.UnhookWindowsHookEx(keyboardHook); keyboardHook = IntPtr.Zero; }
        if (browserEventHook != IntPtr.Zero) { NativeMethods.UnhookWinEvent(browserEventHook); browserEventHook = IntPtr.Zero; }
        if (mouseHookThreadId != 0) NativeMethods.PostThreadMessage(mouseHookThreadId, 0x0012, IntPtr.Zero, IntPtr.Zero);
        keyboardCallback = null; mouseCallback = null; browserEventCallback = null;
    }

    private IntPtr HandleGlobalKeyboard(int code, IntPtr message, IntPtr data)
    {
        try
        {
            if (code >= 0)
            {
                var key = System.Runtime.InteropServices.Marshal.ReadInt32(data);
                var eventType = message.ToInt64();
                var keyDown = eventType == 0x0100 || eventType == 0x0104;
                var keyUp = eventType == 0x0101 || eventType == 0x0105;
                if (IsGlobalControlKey(key)) globalControlDown = keyDown;
                if (IsGlobalShiftKey(key)) globalShiftDown = keyDown;
                if (IsGlobalAltKey(key)) globalAltDown = keyDown;
                if (keyUp && heldGlobalKeys.Remove(key)) return new IntPtr(1);
                if (keyDown && heldGlobalKeys.Contains(key)) return new IntPtr(1);

                var target = ActiveWindow;
                if (keyDown && target != null && !target.IsDisposed && !target.Disposing &&
                    target.HandleGlobalKeyboardHook(code, message, data, globalControlDown, globalShiftDown, globalAltDown))
                {
                    heldGlobalKeys.Add(key);
                    return new IntPtr(1);
                }
            }
        }
        catch (Exception error) { Trace.WriteLine(error); }
        return NativeMethods.CallNextHookEx(keyboardHook, code, message, data);
    }

    private static bool IsGlobalControlKey(int key) { return key == 0x11 || key == 0xA2 || key == 0xA3; }
    private static bool IsGlobalShiftKey(int key) { return key == 0x10 || key == 0xA0 || key == 0xA1; }
    private static bool IsGlobalAltKey(int key) { return key == 0x12 || key == 0xA4 || key == 0xA5; }

    private IntPtr HandleGlobalMouse(int code, IntPtr message, IntPtr data)
    {
        try
        {
            var eventType = message.ToInt64();
            if (code >= 0 && (eventType == 0x0201 || eventType == 0x0202 || eventType == 0x0204 || eventType == 0x0205))
            {
                var point = (NativeMethods.NativePoint)System.Runtime.InteropServices.Marshal.PtrToStructure(data, typeof(NativeMethods.NativePoint));
                var hit = NativeMethods.WindowFromPoint(point);
                var root = NativeMethods.GetAncestor(hit, 2);
                var target = windows.FirstOrDefault(window => window.Handle == root);
                if (target != null && !target.IsDisposed && !target.Disposing)
                {
                    var coordinates = unchecked((point.X & 0xffff) | (point.Y << 16));
                    NativeMethods.PostMessage(target.Handle, MainForm.PanePointerMessage, message, new IntPtr(coordinates));
                }
            }
        }
        catch (Exception error) { Trace.WriteLine(error); }
        return NativeMethods.CallNextHookEx(mouseHook, code, message, data);
    }

    private void HandleGlobalWindowEvent(IntPtr hook, uint eventId, IntPtr window, int objectId, int childId, uint thread, uint time)
    {
        foreach (var target in windows.ToArray())
        {
            if (target.IsDisposed || target.Disposing) continue;
            try { target.HandleBrowserWindowEvent(hook, eventId, window, objectId, childId, thread, time); }
            catch (Exception error) { Trace.WriteLine(error); }
        }
    }

    internal void NotifyFavoritesChanged()
    {
        var handler = FavoritesChanged;
        if (handler != null) handler();
    }

    internal void NotifySettingsChanged()
    {
        var handler = SettingsChanged;
        if (handler != null) handler();
    }

    internal void EnsureSettingsLoaded()
    {
        if (SettingsLoaded) return;
        SettingsLoaded = true;
        try
        {
            if (!File.Exists(settingsFile)) return;
            var values = File.ReadAllLines(settingsFile).Where(line => !String.IsNullOrWhiteSpace(line)).ToArray();
            if (values.Length > 0) LoadShortcut(values[0], value => SplitRightShortcut = value);
            if (values.Length > 1) LoadShortcut(values[1], value => BroadcastShortcut = value);
            if (values.Length > 2)
            {
                bool parsed;
                if (Boolean.TryParse(values[2].Trim(), out parsed)) AutoOpenWorkspaceFavorites = parsed;
            }
            foreach (var value in values.Skip(3))
            {
                if (value.StartsWith(SplitDownSetting, StringComparison.Ordinal))
                    LoadShortcut(value.Substring(SplitDownSetting.Length), shortcut => SplitDownShortcut = shortcut);
                else if (value.StartsWith(PowerShellSetting, StringComparison.Ordinal))
                    LoadShortcut(value.Substring(PowerShellSetting.Length), shortcut => PowerShellShortcut = shortcut);
            }
            AgentApprovals.LoadConfiguration(values);
        }
        catch { }
    }

    internal void SaveSettings(Keys broadcast, Keys splitRight, bool autoOpen, Keys splitDown, Keys powerShell)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(settingsFile));
        var lines = new List<string> {
            ((int)splitRight).ToString(),
            ((int)broadcast).ToString(),
            autoOpen.ToString(),
            SplitDownSetting + (int)splitDown,
            PowerShellSetting + (int)powerShell
        };
        if (AgentApprovals.Configured)
        {
            lines.Add("gatewayEndpoint=" + AgentApprovals.Endpoint);
            lines.Add("gatewayToken=" + AgentApprovals.ProtectedToken);
        }
        File.WriteAllLines(settingsFile, lines.ToArray());
        BroadcastShortcut = broadcast;
        SplitRightShortcut = splitRight;
        SplitDownShortcut = splitDown;
        PowerShellShortcut = powerShell;
        AutoOpenWorkspaceFavorites = autoOpen;
        NotifySettingsChanged();
    }

    private static void LoadShortcut(string value, Action<Keys> assign)
    {
        int raw;
        if (!Int32.TryParse(value, out raw)) return;
        var parsed = (Keys)raw;
        if ((parsed & Keys.KeyCode) != Keys.None && (parsed & Keys.Modifiers) != Keys.None) assign(parsed);
    }

    internal Task<int> QueueTerminalLaunch(TerminalLaunch request)
    {
        var target = ActiveWindow;
        if (target == null || target.IsDisposed || target.Disposing) return Task.FromResult(TerminalLaunch.HostUnavailable);
        return target.QueueTerminalLaunch(request);
    }

    internal void ClearTabDropIndicators()
    {
        foreach (var window in windows.ToArray())
            if (!window.IsDisposed && !window.Disposing) window.HideTabDropIndicator();
        PendingDrop = null;
    }

    internal void CompleteWorkspaceDrop(WorkspaceDropRequest request)
    {
        LastDropError = null;
        if (request == null || request.Source == null || request.Target == null || request.Workspace == null) return;
        if (request.Source.IsDisposed || request.Source.Disposing || request.Target.IsDisposed || request.Target.Disposing) return;
        if (request.Source == request.Target)
        {
            request.Target.MoveWorkspaceInTabStrip(request.Workspace, request.Index);
            return;
        }

        var sourceIndex = request.Source.WorkspaceIndex(request.Workspace);
        if (sourceIndex < 0 || !request.Source.DetachWorkspaceForTransfer(request.Workspace)) return;
        try
        {
            request.Target.AttachWorkspaceFromTransfer(request.Workspace, request.Index);
        }
        catch (Exception error)
        {
            LastDropError = error.ToString();
            Trace.WriteLine(error);
            if (request.Target.WorkspaceIndex(request.Workspace) >= 0)
                request.Target.DetachWorkspaceForTransfer(request.Workspace);
            if (!request.Source.IsDisposed && !request.Source.Disposing)
                request.Source.AttachWorkspaceFromTransfer(request.Workspace, sourceIndex);
            return;
        }
        request.Source.CloseIfEmpty();
    }

    internal void MoveWorkspaceToNewWindow(MainForm source, Workspace workspace, Point screenPoint)
    {
        if (source == null || workspace == null || source.IsDisposed || source.Disposing) return;
        var sourceIndex = source.WorkspaceIndex(workspace);
        if (sourceIndex < 0 || !source.DetachWorkspaceForTransfer(workspace)) return;
        MainForm target = null;
        try
        {
            target = source.CreateNewWindowForDrop(screenPoint);
            target.AttachWorkspaceFromTransfer(workspace, 0);
            // Show the target only after its first workspace and tab are in place,
            // so an empty white window never appears during the drop animation.
            target.Show();
            ActivateWindow(target);
            target.Activate();
        }
        catch (Exception error)
        {
            Trace.WriteLine(error);
            if (target != null && !target.IsDisposed) target.Close();
            if (!source.IsDisposed && !source.Disposing) source.AttachWorkspaceFromTransfer(workspace, sourceIndex);
            return;
        }
        source.CloseIfEmpty();
    }

    public void Dispose()
    {
        AgentApprovals.Dispose();
        sessionTimer.Stop();
        sessionTimer.Dispose();
        DisposeGlobalHooks();
        BrowserLaunchLock.Dispose();
        windows.Clear();
        ActiveWindow = null;
        FavoritesChanged = null;
        SettingsChanged = null;
        AllWindowsClosed = null;
    }
}
