using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Automation;
using System.Xml.Serialization;

internal static class AppConfiguration
{
    public static readonly string DirectoryPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskMeld");
    public static void MigrateLegacyConfiguration(string localApplicationData)
    {
        var destination = Path.Combine(localApplicationData, "DeskMeld");
        foreach (var legacyName in new[] { "WebPane", "AgentDock" })
        {
            var source = Path.Combine(localApplicationData, legacyName);
            if (!Directory.Exists(source)) continue;
            Directory.CreateDirectory(destination);
            var marker = Path.Combine(destination, ".migrated-" + legacyName);
            var names = new[] { "favorites.txt", "workspaces.xml", "settings.txt" };
            if (!File.Exists(marker))
            {
                foreach (var name in names)
                {
                    var oldFile = Path.Combine(source, name); var newFile = Path.Combine(destination, name);
                    if (!File.Exists(oldFile) || File.Exists(newFile)) continue;
                    var temporary = newFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    try { File.Copy(oldFile, temporary); File.Move(temporary, newFile); }
                    finally { if (File.Exists(temporary)) File.Delete(temporary); }
                }
                File.WriteAllText(marker, "1");
            }
            foreach (var name in names) File.Delete(Path.Combine(source, name));
            if (Directory.GetFileSystemEntries(source).Length == 0) Directory.Delete(source);
        }
    }
}

internal static class BrowserLaunch
{
    public static string BuildArguments(string browser, string url, bool privateMode)
    {
        return (privateMode ? (browser == "chrome" ? "--incognito " : "--inprivate ") : "") + "--app=\"" + url.Replace("\"", "") + "\"";
    }
}

internal static class NativeMethods
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool SetDllDirectory(string path);
    [StructLayout(LayoutKind.Sequential)]
    public struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MinMaxInfo
    {
        public NativePoint Reserved;
        public NativePoint MaxSize;
        public NativePoint MaxPosition;
        public NativePoint MinTrackSize;
        public NativePoint MaxTrackSize;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct NativeRect { public int Left; public int Top; public int Right; public int Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    public struct GuiThreadInfo
    {
        public int Size; public int Flags; public IntPtr Active; public IntPtr Focus; public IntPtr Capture;
        public IntPtr MenuOwner; public IntPtr MoveSize; public IntPtr Caret; public NativeRect CaretBounds;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct KeyboardInput
    {
        public ushort Key; public ushort ScanCode; public uint Flags; public uint Time; public UIntPtr ExtraInfo;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct MouseInput
    {
        public int X; public int Y; public uint Data; public uint Flags; public uint Time; public UIntPtr ExtraInfo;
    }
    [StructLayout(LayoutKind.Explicit)]
    public struct InputPayload
    {
        [FieldOffset(0)] public KeyboardInput Keyboard;
        [FieldOffset(0)] public MouseInput Mouse;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct InputEvent { public uint Type; public InputPayload Payload; }
    [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint count, InputEvent[] inputs, int size);
    public static bool SendControlShortcut(ushort key)
    {
        var inputs = new[] {
            new InputEvent { Type = 1, Payload = new InputPayload { Keyboard = new KeyboardInput { Key = 0x11 } } },
            new InputEvent { Type = 1, Payload = new InputPayload { Keyboard = new KeyboardInput { Key = key } } },
            new InputEvent { Type = 1, Payload = new InputPayload { Keyboard = new KeyboardInput { Key = key, Flags = 2 } } },
            new InputEvent { Type = 1, Payload = new InputPayload { Keyboard = new KeyboardInput { Key = 0x11, Flags = 2 } } }
        };
        return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(InputEvent))) == inputs.Length;
    }

    public const int GWL_STYLE = -16;
    public const int GWL_EXSTYLE = -20;
    public const long WS_CHILD = 0x40000000L;
    public const long WS_VISIBLE = 0x10000000L;
    public const long WS_CLIPSIBLINGS = 0x04000000L;
    public const long WS_CLIPCHILDREN = 0x02000000L;
    public const long WS_MINIMIZE = 0x20000000L;
    public const long WS_MAXIMIZE = 0x01000000L;
    public const long WS_THICKFRAME = 0x00040000L;
    public const long WS_MAXIMIZEBOX = 0x00010000L;
    public const long WS_EX_NOACTIVATE = 0x08000000L;
    public const long WS_EX_TOOLWINDOW = 0x00000080L;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_FRAMECHANGED = 0x0020;
    public const uint SWP_SHOWWINDOW = 0x0040;
    public const int SW_HIDE = 0;
    public const int SW_SHOW = 5;
    public const int SW_SHOWNA = 8;
    public const uint WM_CLOSE = 0x0010;
    public delegate bool EnumWindowsProc(IntPtr handle, IntPtr state);
    public delegate bool EnumChildWindowsProc(IntPtr handle, IntPtr state);
    public delegate IntPtr KeyboardHookProc(int code, IntPtr message, IntPtr data);
    public delegate void WinEventProc(IntPtr hook, uint eventId, IntPtr window, int objectId, int childId, uint thread, uint time);
    [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WinEventProc callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    public static void CloakWindow(IntPtr window, bool cloak) { var value = cloak ? 1 : 0; DwmSetWindowAttribute(window, 13, ref value, 4); }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr handle, out NativeRect rectangle);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr handle, out NativeRect rectangle);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr handle, ref NativePoint point);
    [DllImport("user32.dll")] public static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
    [DllImport("user32.dll")] public static extern bool IsChild(IntPtr parent, IntPtr child);
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern int GetSystemMetricsForDpi(int index, uint dpi);
    public static int CaptionHeight(IntPtr window) { try { return GetSystemMetricsForDpi(4, GetDpiForWindow(window)); } catch (EntryPointNotFoundException) { return GetSystemMetrics(4); } }
    [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int hook, KeyboardHookProc callback, IntPtr module, uint thread);
    [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr handle);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint x, uint y, uint data, UIntPtr extra);
    [DllImport("user32.dll")] public static extern IntPtr SetFocus(IntPtr handle);
    [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint attach, uint attachTo, bool attachState);
    [DllImport("user32.dll")] public static extern IntPtr GetFocus();
    [DllImport("user32.dll")] public static extern IntPtr SetActiveWindow(IntPtr handle);
    [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(NativePoint point);
    [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr handle, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr handle, uint command);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string module);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc callback, IntPtr state);
    [DllImport("user32.dll")] public static extern bool EnumChildWindows(IntPtr parent, EnumChildWindowsProc callback, IntPtr state);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr handle);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr handle);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr handle, StringBuilder text, int length);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr handle, StringBuilder text, int length);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);
    [DllImport("user32.dll")] public static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr handle, int x, int y, int width, int height, bool repaint);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr handle, int command);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr", SetLastError = true)] private static extern IntPtr GetWindowLongPtr64(IntPtr handle, int index);
    [DllImport("user32.dll", EntryPoint = "GetWindowLong", SetLastError = true)] private static extern IntPtr GetWindowLong32(IntPtr handle, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr", SetLastError = true)] private static extern IntPtr SetWindowLongPtr64(IntPtr handle, int index, IntPtr value);
    [DllImport("user32.dll", EntryPoint = "SetWindowLong", SetLastError = true)] private static extern IntPtr SetWindowLong32(IntPtr handle, int index, IntPtr value);
    public static IntPtr GetStyle(IntPtr handle) { return IntPtr.Size == 8 ? GetWindowLongPtr64(handle, GWL_STYLE) : GetWindowLong32(handle, GWL_STYLE); }
    public static void SetStyle(IntPtr handle, IntPtr style) { if (IntPtr.Size == 8) SetWindowLongPtr64(handle, GWL_STYLE, style); else SetWindowLong32(handle, GWL_STYLE, style); }
    public static IntPtr GetExtendedStyle(IntPtr handle) { return IntPtr.Size == 8 ? GetWindowLongPtr64(handle, GWL_EXSTYLE) : GetWindowLong32(handle, GWL_EXSTYLE); }
    public static void SetExtendedStyle(IntPtr handle, IntPtr style) { if (IntPtr.Size == 8) SetWindowLongPtr64(handle, GWL_EXSTYLE, style); else SetWindowLong32(handle, GWL_EXSTYLE, style); }
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr handle, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool PostThreadMessage(uint thread, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SendMessageTimeout(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll")] public static extern bool ReleaseCapture();
    [DllImport("user32.dll")] public static extern bool LockWindowUpdate(IntPtr handle);
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr handle, uint message, IntPtr wParam, string lParam);
}

internal sealed class BrowserTile : Panel
{
    private readonly IntPtr browser;
    private readonly IntPtr originalStyle;
    private readonly IntPtr originalExtendedStyle;
    private readonly Rectangle originalBounds;
    private readonly uint processId;
    internal uint ProcessId { get { return processId; } }
    private readonly bool chromiumFrame;
    private uint attachedThreadId;
    private uint inputThreadId;
    private bool inputActivationPending;
    private bool browserActivationInitialized;
    private readonly Panel browserViewport = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Color.Black };
    public readonly string BrowserKind;
    public readonly string Url;
    public readonly bool PrivateMode;
    internal IntPtr NativeHandle { get { return browser; } }

    public BrowserTile(IntPtr browserHandle, string browserKind, string url, bool privateMode)
    {
        browser = browserHandle; BrowserKind = browserKind; Url = url; PrivateMode = privateMode; originalStyle = NativeMethods.GetStyle(browserHandle); originalExtendedStyle = NativeMethods.GetExtendedStyle(browserHandle); NativeMethods.GetWindowThreadProcessId(browserHandle, out processId); Dock = DockStyle.None; Margin = new Padding(0); Padding = new Padding(0); BorderStyle = BorderStyle.None; BackColor = Color.Black;
        NativeMethods.NativeRect bounds;
        if (NativeMethods.GetWindowRect(browserHandle, out bounds)) originalBounds = Rectangle.FromLTRB(bounds.Left, bounds.Top, bounds.Right, bounds.Bottom);
        var windowClass = new StringBuilder(128); NativeMethods.GetClassName(browser, windowClass, windowClass.Capacity); chromiumFrame = windowClass.ToString() == "Chrome_WidgetWin_1";
        ProcessMemoryPressure.RegisterPanel();
        Controls.Add(browserViewport); browserViewport.Resize += delegate { ResizeBrowser(); };
        Resize += delegate { ResizeBrowser(); };
        PaddingChanged += delegate { ResizeBrowser(); };
    }
    internal bool BrowserMounted
    {
        get
        {
            return browserViewport.IsHandleCreated && BrowserAlive &&
                NativeMethods.GetAncestor(browser, 1) == browserViewport.Handle &&
                (NativeMethods.GetStyle(browser).ToInt64() & NativeMethods.WS_CHILD) != 0;
        }
    }
    internal bool MountBrowser()
    {
        NativeMethods.CloakWindow(browser, true);
        NativeMethods.ShowWindow(browser, NativeMethods.SW_HIDE);
        var style = unchecked((uint)originalStyle.ToInt64()); style &= ~0x90CF0000u; style |= (uint)(NativeMethods.WS_CHILD | NativeMethods.WS_CLIPSIBLINGS | NativeMethods.WS_CLIPCHILDREN);
        NativeMethods.SetStyle(browser, new IntPtr((long)style)); NativeMethods.SetParent(browser, browserViewport.Handle);
        if (chromiumFrame) NativeMethods.SetExtendedStyle(browser, new IntPtr(originalExtendedStyle.ToInt64() | NativeMethods.WS_EX_NOACTIVATE));
        NativeMethods.SetWindowPos(browser, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_FRAMECHANGED);
        if (!BrowserMounted) return false;
        ResizeBrowser();
        return true;
    }
    public void ActivateInputQueue() { ActivateInputQueue(true); }
    private void ActivateInputQueue(bool restoreActivation)
    {
        if (!BrowserAlive) return;
        uint targetProcess;
        var targetThread = NativeMethods.GetWindowThreadProcessId(browser, out targetProcess);
        if (targetThread == 0) return;
        if (attachedThreadId != targetThread)
        {
            ReleaseInputQueue(); inputThreadId = NativeMethods.GetCurrentThreadId();
            if (inputThreadId != targetThread && NativeMethods.AttachThreadInput(inputThreadId, targetThread, true)) attachedThreadId = targetThread;
        }
        var hadFocus = OwnsFocus(NativeMethods.GetFocus());
        var host = FindForm();
        if (host != null)
        {
            var foreground = NativeMethods.GetForegroundWindow();
            if (NativeMethods.GetAncestor(foreground, 2) != host.Handle) { NativeMethods.SetForegroundWindow(host.Handle); NativeMethods.SetActiveWindow(host.Handle); }
        }
        if (!hadFocus)
        {
            NativeMethods.SetFocus(browser);
            inputActivationPending = true;
        }
        if (restoreActivation && inputActivationPending) { inputActivationPending = false; RestoreBrowserActivation(host); }
    }
    private void RestoreBrowserActivation(Form host)
    {
        if (!chromiumFrame || host == null) return;
        ReleaseInputQueue();
        var embeddedStyle = NativeMethods.GetStyle(browser);
        NativeMethods.SetStyle(browser, new IntPtr(embeddedStyle.ToInt64() & ~NativeMethods.WS_CHILD));
        try
        {
            IntPtr result;
            if (!browserActivationInitialized || NativeMethods.SendMessageTimeout(browser, 0x0006, IntPtr.Zero, host.Handle, 0, 350, out result) != IntPtr.Zero)
                NativeMethods.SendMessageTimeout(browser, 0x0006, new IntPtr(1), host.Handle, 0, 350, out result);
            browserActivationInitialized = true;
        }
        finally
        {
            if (BrowserAlive)
            {
                NativeMethods.SetStyle(browser, embeddedStyle);
                uint browserProcess; var browserThread = NativeMethods.GetWindowThreadProcessId(browser, out browserProcess);
                inputThreadId = NativeMethods.GetCurrentThreadId();
                if (inputThreadId != browserThread && NativeMethods.AttachThreadInput(inputThreadId, browserThread, true)) attachedThreadId = browserThread;
                if (!OwnsFocus(NativeMethods.GetFocus())) NativeMethods.SetFocus(browser);
            }
        }
    }
    public void PrepareInputQueue() { ActivateInputQueue(false); }
    public void CompleteInputActivation()
    {
        if (!BrowserAlive || !inputActivationPending || !OwnsFocus(NativeMethods.GetFocus())) return;
        inputActivationPending = false; RestoreBrowserActivation(FindForm());
    }
    public void ReleaseInputQueue()
    {
        if (attachedThreadId == 0) return;
        NativeMethods.AttachThreadInput(inputThreadId, attachedThreadId, false); attachedThreadId = 0; inputThreadId = 0;
    }
    public bool BrowserAlive { get { uint currentProcess; return NativeMethods.IsWindow(browser) && NativeMethods.GetWindowThreadProcessId(browser, out currentProcess) != 0 && currentProcess == processId; } }

    internal string GetCurrentPageUrl()
    {
        if (!BrowserAlive) return null;
        try
        {
            var root = AutomationElement.FromHandle(browser);
            var document = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document));
            object pattern;
            if (document == null || !document.TryGetCurrentPattern(ValuePattern.Pattern, out pattern)) return null;
            var url = ((ValuePattern)pattern).Current.Value;
            Uri address;
            return Uri.TryCreate(url, UriKind.Absolute, out address) && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps) ? url : null;
        }
        catch (Exception error) { Trace.WriteLine(error); return null; }
    }

    private void ResizeBrowser()
    {
        if (!BrowserMounted) return;
        var viewport = browserViewport.ClientRectangle;
        var left = 0; var right = 0; var top = 0; var bottom = 0;
        NativeMethods.NativeRect windowBounds, clientBounds; var origin = new NativeMethods.NativePoint();
        if (chromiumFrame && NativeMethods.GetWindowRect(browser, out windowBounds) && NativeMethods.GetClientRect(browser, out clientBounds) && NativeMethods.ClientToScreen(browser, ref origin))
        {
            left = Math.Max(0, origin.X - windowBounds.Left); right = Math.Max(0, windowBounds.Right - origin.X - clientBounds.Right);
            bottom = Math.Max(0, windowBounds.Bottom - origin.Y - clientBounds.Bottom);
            top = Math.Max(0, origin.Y - windowBounds.Top) + NativeMethods.CaptionHeight(browser) + bottom;
        }
        NativeMethods.SetWindowPos(browser, IntPtr.Zero, viewport.Left - left, viewport.Top - top, Math.Max(1, viewport.Width + left + right), Math.Max(1, viewport.Height + top + bottom), NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
    }
    public void UpdateViewport() { ResizeBrowser(); }
    public bool OwnsFocus(IntPtr focus) { return BrowserAlive && (focus == browser || NativeMethods.IsChild(browser, focus)); }
    public bool FocusChatInput()
    {
        if (!BrowserAlive) return false;
        try
        {
            ActivateInputQueue();
            var target = FindChatInput(AutomationElement.FromHandle(browser));
            if (target == null) return false;
            return FocusAutomationInput(target);
        }
        catch { return false; }
    }
    private static AutomationElement FindChatInput(AutomationElement root)
    {
        if (root == null) return null;
        var condition = new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Document));
        var inputs = root.FindAll(TreeScope.Descendants, condition); var candidates = new List<AutomationElement>();
        for (var index = 0; index < inputs.Count; index++)
        {
            var input = inputs[index]; var state = input.Current;
            if (!state.IsEnabled || !state.IsKeyboardFocusable || state.IsOffscreen || state.IsPassword || state.BoundingRectangle.Width < 1 || state.BoundingRectangle.Height < 1) continue;
            object pattern;
            if (input.TryGetCurrentPattern(ValuePattern.Pattern, out pattern) && ((ValuePattern)pattern).Current.IsReadOnly) continue;
            candidates.Add(input);
        }
        var edits = candidates.Where(item => item.Current.ControlType == ControlType.Edit).ToList();
        var named = edits.Where(item => IsComposerName(item.Current.Name + " " + item.Current.AutomationId + " " + item.Current.ClassName)).ToList();
        var choices = named.Count > 0 ? named : (edits.Count > 0 ? edits : candidates);
        return choices.OrderByDescending(item => item.Current.BoundingRectangle.Width * item.Current.BoundingRectangle.Height).ThenByDescending(item => item.Current.BoundingRectangle.Bottom).FirstOrDefault();
    }
    private static bool IsSendButtonName(string name)
    {
        if (String.IsNullOrWhiteSpace(name)) return false;
        var value = name.ToLowerInvariant();
        return value.Contains("send") || value.Contains("submit") || value.Contains("prompt") || value.Contains("发送") || value.Contains("提交");
    }
    private static bool FocusAutomationInput(AutomationElement input)
    {
        if (input == null) return false;
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                input.SetFocus();
                if (input.Current.HasKeyboardFocus) return true;
            }
            catch { }
            Application.DoEvents(); System.Threading.Thread.Sleep(40);
        }
        return false;
    }
    private static bool ClickAutomationElement(AutomationElement element)
    {
        if (element == null) return false;
        var bounds = element.Current.BoundingRectangle;
        if (bounds.Width < 1 || bounds.Height < 1 || bounds.Left < -30000 || bounds.Top < -30000) return false;
        var x = (int)(bounds.Left + bounds.Width / 2.0); var y = (int)(bounds.Top + bounds.Height / 2.0);
        NativeMethods.SetCursorPos(x, y); NativeMethods.mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero); NativeMethods.mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
        Application.DoEvents(); System.Threading.Thread.Sleep(80); return true;
    }
    private static bool TrySetAutomationValue(AutomationElement input, string text)
    {
        object pattern;
        if (input == null || !input.TryGetCurrentPattern(ValuePattern.Pattern, out pattern)) return false;
        try
        {
            var value = (ValuePattern)pattern;
            if (value.Current.IsReadOnly) return false;
            value.SetValue(text);
            Application.DoEvents(); System.Threading.Thread.Sleep(100);
            return value.Current.Value == text;
        }
        catch { return false; }
    }
    private static bool InvokeAutomationElement(AutomationElement element)
    {
        object pattern;
        if (element == null || !element.TryGetCurrentPattern(InvokePattern.Pattern, out pattern)) return false;
        try { ((InvokePattern)pattern).Invoke(); return true; }
        catch { return false; }
    }
    private static AutomationElement FindSendButton(AutomationElement root, AutomationElement input)
    {
        if (root == null || input == null) return null;
        var condition = new OrCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.SplitButton));
        var buttons = root.FindAll(TreeScope.Descendants, condition); var candidates = new List<Tuple<AutomationElement, int>>(); var inputBounds = input.Current.BoundingRectangle;
        for (var index = 0; index < buttons.Count; index++)
        {
            var button = buttons[index]; var state = button.Current;
            if (!state.IsEnabled || state.IsOffscreen) continue;
            object invokePattern; if (!button.TryGetCurrentPattern(InvokePattern.Pattern, out invokePattern)) continue;
            var bounds = state.BoundingRectangle;
            if (bounds.Bottom < inputBounds.Top - 100 || bounds.Top > inputBounds.Bottom + 120 || bounds.Right < inputBounds.Right - 160 || bounds.Left > inputBounds.Right + 100) continue;
            var value = (state.Name + " " + state.AutomationId).ToLowerInvariant();
            var className = state.ClassName.ToLowerInvariant();
            if (value.Contains("attach") || value.Contains("upload") || value.Contains("voice") || value.Contains("record") || value.Contains("stop") || value.Contains("附件") || value.Contains("上传") || value.Contains("语音") || className.Contains("ds-button--disabled")) continue;
            var deepSeekSend = className.Contains("ds-button--primary") && className.Contains("ds-button--filled") && className.Contains("ds-button--circle");
            if (!IsSendButtonName(value) && !deepSeekSend) continue;
            var priority = IsSendButtonName(value) ? 0 : 1;
            candidates.Add(Tuple.Create(button, priority));
        }
        return candidates.OrderBy(item => item.Item2).ThenBy(item => Distance(inputBounds, item.Item1.Current.BoundingRectangle)).Select(item => item.Item1).FirstOrDefault();
    }
    private static double Distance(System.Windows.Rect first, System.Windows.Rect second)
    {
        var firstX = first.Left + first.Width / 2.0; var firstY = first.Top + first.Height / 2.0;
        var secondX = second.Left + second.Width / 2.0; var secondY = second.Top + second.Height / 2.0;
        var x = firstX - secondX; var y = firstY - secondY; return x * x + y * y;
    }
    public bool SendChatMessage(string text)
    {
        if (!BrowserAlive) return false;
        try
        {
            ActivateInputQueue();
            ReleaseInputQueue();
            var root = AutomationElement.FromHandle(browser); var input = FindChatInput(root); if (input == null) return false;
            if (!TrySetAutomationValue(input, text))
            {
                ActivateInputQueue();
                if (!ClickAutomationElement(input)) return false;
                Clipboard.SetText(text); if (!NativeMethods.SendControlShortcut(0x41)) return false;
                Application.DoEvents(); System.Threading.Thread.Sleep(60);
                if (!NativeMethods.SendControlShortcut(0x56)) return false;
                Application.DoEvents(); System.Threading.Thread.Sleep(120);
                ReleaseInputQueue();
            }
            AutomationElement button = null;
            for (var attempt = 0; attempt < 10 && button == null; attempt++)
            {
                Application.DoEvents();
                var currentRoot = AutomationElement.FromHandle(browser); var currentInput = FindChatInput(currentRoot); if (currentInput != null) { root = currentRoot; input = currentInput; }
                button = FindSendButton(root, input);
                if (button == null) System.Threading.Thread.Sleep(50);
            }
            if (button == null) return false;
            return InvokeAutomationElement(button) || ClickAutomationElement(button);
        }
        catch { return false; }
        finally { ReleaseInputQueue(); }
    }
    public Task<bool> FocusChatInputAsync() { return Task.FromResult(FocusChatInput()); }
    private static bool IsComposerName(string name) { return new[] { "message", "prompt", "chat input", "ask", "deepseek", "chatgpt", "textarea", "消息", "提问", "输入", "询问" }.Any(value => name.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0); }
    public bool HasInputFocus()
    {
        var info = new NativeMethods.GuiThreadInfo { Size = Marshal.SizeOf(typeof(NativeMethods.GuiThreadInfo)) };
        return NativeMethods.GetGUIThreadInfo(0, ref info) && OwnsFocus(info.Focus);
    }
    public void HideBrowser() { if (!BrowserAlive) return; NativeMethods.CloakWindow(browser, true); NativeMethods.ShowWindow(browser, NativeMethods.SW_HIDE); }
    public void ShowBrowser()
    {
        if (!BrowserMounted) return;
        ResizeBrowser();
        NativeMethods.ShowWindow(browser, NativeMethods.SW_SHOWNA);
        NativeMethods.CloakWindow(browser, false);
    }
    public void CloseBrowser()
    {
        if (!BrowserAlive) return;
        HideBrowser(); ReleaseInputQueue(); NativeMethods.SetParent(browser, IntPtr.Zero);
        NativeMethods.SetExtendedStyle(browser, originalExtendedStyle);
        NativeMethods.SetStyle(browser, new IntPtr(originalStyle.ToInt64() & ~NativeMethods.WS_VISIBLE));
        var bounds = originalBounds;
        if (bounds.Width <= 0 || bounds.Height <= 0 || !Screen.AllScreens.Any(screen => screen.WorkingArea.IntersectsWith(bounds)))
        {
            var area = Screen.FromControl(this).WorkingArea;
            bounds = new Rectangle(area.Left, area.Top, Math.Min(800, area.Width), Math.Min(600, area.Height));
        }
        NativeMethods.SetWindowPos(browser, IntPtr.Zero, bounds.X, bounds.Y, bounds.Width, bounds.Height,
            NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_FRAMECHANGED);
        HideBrowser(); NativeMethods.PostMessage(browser, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ReleaseInputQueue();
            ProcessMemoryPressure.UnregisterPanel();
        }
        base.Dispose(disposing);
    }
}

internal sealed class RoundedInput : Panel
{
    private readonly Control input;
    private readonly Button trailingButton;
    public RoundedInput(Control control, Button trailingButton = null)
    {
        input = control; this.trailingButton = trailingButton;
        BackColor = Color.FromArgb(38, 38, 38); Margin = new Padding(0, 0, 0, 6); Dock = DockStyle.Fill;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        input.BackColor = BackColor; input.ForeColor = Color.White; Controls.Add(input);
        if (trailingButton != null) Controls.Add(trailingButton);
        input.GotFocus += delegate { Invalidate(); }; input.LostFocus += delegate { Invalidate(); };
        MouseDown += delegate { input.Focus(); };
    }
    protected override void OnLayout(LayoutEventArgs args)
    {
        base.OnLayout(args);
        var right = ClientSize.Width - 10;
        if (trailingButton != null)
        {
            trailingButton.Location = new Point(ClientSize.Width - trailingButton.Width - 4, (ClientSize.Height - trailingButton.Height) / 2);
            right = trailingButton.Left - 4;
        }
        if (input != null) input.SetBounds(10, Math.Max(2, (ClientSize.Height - input.PreferredSize.Height) / 2), Math.Max(1, right - 10), input.PreferredSize.Height);
    }
    protected override void OnPaint(PaintEventArgs args)
    {
        base.OnPaint(args);
        if (Width < 12 || Height < 12) return;
        args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var outline = new GraphicsPath())
        using (var fill = new SolidBrush(BackColor))
        using (var border = new Pen(input.ContainsFocus ? Color.FromArgb(140, 190, 220) : Color.FromArgb(82, 82, 82)))
        {
            outline.AddArc(0, 0, 12, 12, 180, 90); outline.AddArc(Width - 13, 0, 12, 12, 270, 90);
            outline.AddArc(Width - 13, Height - 13, 12, 12, 0, 90); outline.AddArc(0, Height - 13, 12, 12, 90, 90); outline.CloseFigure();
            args.Graphics.Clear(Parent == null ? Color.FromArgb(12, 12, 12) : Parent.BackColor);
            args.Graphics.FillPath(fill, outline); args.Graphics.DrawPath(border, outline);
        }
    }
}

internal sealed class RoundedEditor : Panel
{
    private readonly Control input;
    public int Radius = 16;
    public RoundedEditor(Control control)
    {
        input = control; BackColor = Color.FromArgb(28, 28, 28); Margin = Padding.Empty;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        input.BackColor = BackColor; input.ForeColor = Color.White; Controls.Add(input);
        input.GotFocus += delegate { Invalidate(); }; input.LostFocus += delegate { Invalidate(); };
        MouseDown += delegate { input.Focus(); };
    }
    protected override void OnLayout(LayoutEventArgs args)
    {
        base.OnLayout(args);
        if (input != null) input.SetBounds(12, 10, Math.Max(1, ClientSize.Width - 24), Math.Max(1, ClientSize.Height - 20));
    }
    protected override void OnPaint(PaintEventArgs args)
    {
        base.OnPaint(args); if (Width < 20 || Height < 20) return;
        args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var outline = new GraphicsPath())
        using (var fill = new SolidBrush(BackColor))
        using (var border = new Pen(input.ContainsFocus ? Color.FromArgb(76, 194, 255) : Color.FromArgb(78, 78, 78), input.ContainsFocus ? 2 : 1))
        {
            var radius = Math.Min(Radius, Math.Min(Width, Height) / 2); var diameter = radius * 2;
            outline.AddArc(0, 0, diameter, diameter, 180, 90); outline.AddArc(Width - diameter - 1, 0, diameter, diameter, 270, 90);
            outline.AddArc(Width - diameter - 1, Height - diameter - 1, diameter, diameter, 0, 90); outline.AddArc(0, Height - diameter - 1, diameter, diameter, 90, 90); outline.CloseFigure();
            args.Graphics.Clear(Parent == null ? Color.FromArgb(38, 38, 38) : Parent.BackColor);
            args.Graphics.FillPath(fill, outline); args.Graphics.DrawPath(border, outline);
        }
    }
}

internal sealed class RoundedCard : Panel
{
    public Color BorderColor = Color.FromArgb(218, 226, 238);
    public int Radius = 14;
    public RoundedCard()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Color.White; Padding = Padding.Empty;
    }
    protected override void OnPaint(PaintEventArgs args)
    {
        base.OnPaint(args); if (Width < Radius * 2 || Height < Radius * 2) return;
        if (Parent != null) args.Graphics.Clear(Parent.BackColor);
        args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var path = new GraphicsPath())
        using (var fill = new SolidBrush(BackColor))
        using (var border = new Pen(BorderColor))
        {
            var rect = new Rectangle(0, 0, Width - 1, Height - 1); var diameter = Radius * 2;
            path.AddArc(rect.Left, rect.Top, diameter, diameter, 180, 90); path.AddArc(rect.Right - diameter, rect.Top, diameter, diameter, 270, 90); path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90); path.AddArc(rect.Left, rect.Bottom - diameter, diameter, diameter, 90, 90); path.CloseFigure();
            args.Graphics.FillPath(fill, path); args.Graphics.DrawPath(border, path);
        }
    }
}

internal sealed class RoundedActionButton : Button
{
    public Color FillColor = Color.FromArgb(49, 124, 255);
    public Color HoverColor = Color.FromArgb(69, 140, 255);
    public Color DisabledColor = Color.FromArgb(218, 225, 235);
    public Color TextColor = Color.White;
    public int CornerRadius = 9;
    private bool hovered;
    public RoundedActionButton()
    {
        FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; UseVisualStyleBackColor = false; TabStop = false; Padding = Padding.Empty;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        MouseEnter += delegate { hovered = true; Invalidate(); }; MouseLeave += delegate { hovered = false; Invalidate(); };
    }
    protected override void OnPaint(PaintEventArgs args)
    {
        args.Graphics.SmoothingMode = SmoothingMode.AntiAlias; args.Graphics.Clear(Parent == null ? Color.White : Parent.BackColor);
        var rect = new Rectangle(0, 0, Width - 1, Height - 1); var radius = Math.Min(CornerRadius, Height / 2);
        using (var path = new GraphicsPath()) using (var fill = new SolidBrush(!Enabled ? DisabledColor : hovered ? HoverColor : FillColor))
        {
            var diameter = radius * 2; path.AddArc(rect.Left, rect.Top, diameter, diameter, 180, 90); path.AddArc(rect.Right - diameter, rect.Top, diameter, diameter, 270, 90); path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90); path.AddArc(rect.Left, rect.Bottom - diameter, diameter, diameter, 90, 90); path.CloseFigure(); args.Graphics.FillPath(fill, path);
        }
        var color = !Enabled ? Color.FromArgb(145, 155, 170) : TextColor; var textBounds = ClientRectangle;
        if (Image != null) { var imageSize = Image.Size; var total = imageSize.Width + 8 + TextRenderer.MeasureText(Text, Font).Width; var left = Math.Max(8, (Width - total) / 2); args.Graphics.DrawImage(Image, left, (Height - imageSize.Height) / 2, imageSize.Width, imageSize.Height); textBounds = new Rectangle(left + imageSize.Width + 8, 0, Math.Max(1, Width - left - imageSize.Width - 8), Height); }
        TextRenderer.DrawText(args.Graphics, Text, Font, textBounds, color, TextFormatFlags.VerticalCenter | (Image == null ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left) | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
}

internal sealed class FavoriteItem
{
    public string Name;
    public string Url;
    public override string ToString() { return Name; }
}

internal sealed class TabMenuColors : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground { get { return Color.FromArgb(38, 38, 38); } }
    public override Color ImageMarginGradientBegin { get { return ToolStripDropDownBackground; } }
    public override Color ImageMarginGradientMiddle { get { return ToolStripDropDownBackground; } }
    public override Color ImageMarginGradientEnd { get { return ToolStripDropDownBackground; } }
    public override Color MenuBorder { get { return Color.FromArgb(70, 70, 70); } }
    public override Color MenuItemSelected { get { return Color.FromArgb(60, 60, 60); } }
    public override Color MenuItemBorder { get { return MenuItemSelected; } }
    public override Color SeparatorDark { get { return MenuBorder; } }
    public override Color SeparatorLight { get { return MenuBorder; } }
}

internal sealed class TabMenuRenderer : ToolStripProfessionalRenderer
{
    public TabMenuRenderer() : base(new TabMenuColors()) { RoundedEdges = false; }
    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs args) { args.ArrowColor = args.Item.Enabled ? Color.Gainsboro : Color.Gray; base.OnRenderArrow(args); }
    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs args)
    {
        var entry = args.Item as ToolStripMenuItem;
        if (entry != null && entry.ShowShortcutKeys && entry.ShortcutKeys != Keys.None)
        {
            var shortcutText = ShortcutSettingsDialog.FormatShortcut(entry.ShortcutKeys);
            var shortcutWidth = TextRenderer.MeasureText(shortcutText, args.TextFont).Width;
            var shortcutBounds = new Rectangle(args.Item.Width - shortcutWidth - 16, 0, shortcutWidth, args.Item.Height);
            TextRenderer.DrawText(args.Graphics, shortcutText, args.TextFont, shortcutBounds, Color.Silver, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(args.Graphics, entry.Text, args.TextFont, new Rectangle(36, 0, Math.Max(1, shortcutBounds.Left - 48), args.Item.Height), Color.Gainsboro, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            return;
        }
        var bounds = new Rectangle(36, 0, Math.Max(1, args.Item.Width - 56), args.Item.Height);
        TextRenderer.DrawText(args.Graphics, args.Text, args.TextFont, bounds, args.Item.Enabled ? Color.Gainsboro : Color.Gray, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
    protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs args)
    {
        if (args.Image != null) args.Graphics.DrawImage(args.Image, new Rectangle(10, (args.Item.Height - 16) / 2, 16, 16));
    }
}

internal sealed class ShortcutSettingsDialog : Form
{
    private readonly TextBox shortcut;
    public Keys Shortcut { get; private set; }
    public ShortcutSettingsDialog(string command, Keys current, Func<Keys, string> saveShortcut)
    {
        Text = "编辑快捷键"; ClientSize = new Size(420, 163); StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog; MinimizeBox = false; MaximizeBox = false; ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Font; BackColor = Color.FromArgb(38, 38, 38); ForeColor = Color.Gainsboro; Font = new Font("Segoe UI", 9);
        var label = new Label { Text = command, AutoSize = true, Location = new Point(16, 16) };
        shortcut = new TextBox { ReadOnly = true, AccessibleName = "新快捷键", BackColor = Color.FromArgb(25, 25, 25), ForeColor = Color.White, Bounds = new Rectangle(16, 43, 388, 26), Text = FormatShortcut(current) };
        const string hint = "在输入框中按下组合键，再选择保存。";
        var feedback = new Label { Text = hint, AutoSize = true, Location = new Point(16, 79) };
        var save = new DialogButton("保存", new Rectangle(240, 117, 76, 30), 1);
        save.Enabled = current != Keys.None;
        var cancel = new DialogButton("取消", new Rectangle(328, 117, 76, 30), 2) { DialogResult = DialogResult.Cancel };
        Controls.Add(label); Controls.Add(shortcut); Controls.Add(save); Controls.Add(cancel); AcceptButton = save; CancelButton = cancel; Shortcut = current;
        Controls.Add(feedback);
        save.Click += delegate
        {
            var error = saveShortcut(Shortcut);
            if (error == null) { DialogResult = DialogResult.OK; return; }
            feedback.Text = error; feedback.ForeColor = Color.LightSalmon; shortcut.Focus();
        };
        shortcut.TextChanged += delegate { save.Enabled = Shortcut != Keys.None; feedback.Text = hint; feedback.ForeColor = ForeColor; };
        Shown += delegate { shortcut.Focus(); shortcut.SelectAll(); };
    }
    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        var modifiers = keyData & Keys.Modifiers;
        if (!shortcut.Focused || modifiers == Keys.None || key == Keys.Escape || key == Keys.Tab ||
            key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu)
            return base.ProcessCmdKey(ref message, keyData);
        Shortcut = modifiers | (key == Keys.Add ? Keys.Oemplus : key);
        shortcut.Text = FormatShortcut(Shortcut);
        shortcut.SelectAll();
        return true;
    }
    public static string FormatShortcut(Keys value)
    {
        if (value == Keys.None) return "未设置";
        var text = "";
        if ((value & Keys.Control) != Keys.None) text += "Ctrl+";
        if ((value & Keys.Shift) != Keys.None) text += "Shift+";
        if ((value & Keys.Alt) != Keys.None) text += "Alt+";
        var key = value & Keys.KeyCode;
        return text + (key == Keys.Oemplus ? "Plus" : key.ToString());
    }
}

internal sealed class BroadcastMessageDialog : Form
{
    private readonly TextBox message;
    private readonly int targetCount;
    public string MessageText { get { return message.Text.Trim(); } }
    public BroadcastMessageDialog() : this(0) { }
    public BroadcastMessageDialog(int targetCount)
    {
        this.targetCount = targetCount; Text = "批量提问"; ClientSize = new Size(680, 360); StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; BackColor = Color.FromArgb(32, 32, 32); ForeColor = Color.Gainsboro; Font = new Font("Segoe UI", 9);
        var card = new RoundedCard { Bounds = new Rectangle(0, 0, 680, 360), BackColor = Color.FromArgb(45, 45, 45), BorderColor = Color.FromArgb(78, 78, 78), Radius = 7 };
        var icon = new PictureBox { Image = CreateBatchIcon(27), SizeMode = PictureBoxSizeMode.CenterImage, Bounds = new Rectangle(22, 19, 28, 28), BackColor = Color.Transparent };
        var title = new Label { Text = "批量提问", AutoSize = true, ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 14), Location = new Point(60, 20) };
        var subtitle = new Label { Text = "发送到当前标签页的 " + targetCount + " 个窗格", AutoSize = true, ForeColor = Color.FromArgb(190, 190, 190), Font = new Font("Segoe UI", 9), Location = new Point(61, 47) };
        var close = new Button { Bounds = new Rectangle(638, 17, 28, 28), FlatStyle = FlatStyle.Flat, Image = CreateBatchCloseIcon(16), ImageAlign = ContentAlignment.MiddleCenter, BackColor = Color.FromArgb(45, 45, 45), TabStop = false, AccessibleName = "关闭" };
        close.FlatAppearance.BorderSize = 0; close.FlatAppearance.MouseOverBackColor = Color.FromArgb(65, 65, 65); close.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
        message = new TextBox { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, Font = new Font("Segoe UI", 11), Bounds = new Rectangle(0, 0, 1, 1), BackColor = Color.FromArgb(30, 30, 30), ForeColor = Color.FromArgb(242, 242, 242), AccessibleName = "批量消息" };
        var editor = new RoundedEditor(message) { Bounds = new Rectangle(22, 82, 636, 170), BackColor = Color.FromArgb(30, 30, 30), Radius = 6 };
        message.BackColor = Color.FromArgb(30, 30, 30);
        var divider = new Panel { Bounds = new Rectangle(0, 273, 680, 1), BackColor = Color.FromArgb(63, 63, 63) };
        var target = new Label { Text = "当前标签页  ·  " + targetCount + " 个窗格", AutoSize = true, ForeColor = Color.FromArgb(180, 180, 180), Font = new Font("Segoe UI", 9), Location = new Point(22, 299) };
        var clear = new Button { Text = "清空", Bounds = new Rectangle(352, 291, 64, 34), FlatStyle = FlatStyle.Flat, Image = CreateBatchTrashIcon(15), ImageAlign = ContentAlignment.MiddleLeft, TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 9), ForeColor = Color.FromArgb(205, 205, 205), BackColor = Color.FromArgb(45, 45, 45), TabStop = false, AccessibleName = "清空消息" };
        clear.FlatAppearance.BorderSize = 0; clear.FlatAppearance.MouseOverBackColor = Color.FromArgb(65, 65, 65); clear.Click += delegate { message.Clear(); message.Focus(); };
        var cancel = new Button { Text = "取消", Bounds = new Rectangle(486, 291, 76, 34), FlatStyle = FlatStyle.Flat, DialogResult = DialogResult.Cancel, Font = new Font("Segoe UI", 9), ForeColor = Color.FromArgb(235, 235, 235), BackColor = Color.FromArgb(59, 59, 59), TabStop = false, AccessibleName = "取消" };
        cancel.FlatAppearance.BorderSize = 0; cancel.FlatAppearance.MouseOverBackColor = Color.FromArgb(75, 75, 75);
        var send = new RoundedActionButton { Text = "发送", Bounds = new Rectangle(570, 291, 88, 34), Font = new Font("Segoe UI Semibold", 9), Image = CreateBatchSendIcon(15, Color.FromArgb(20, 20, 20)), ImageAlign = ContentAlignment.MiddleLeft, DialogResult = DialogResult.OK, AccessibleName = "发送批量消息", CornerRadius = 4, FillColor = Color.FromArgb(101, 177, 232), HoverColor = Color.FromArgb(124, 192, 238), DisabledColor = Color.FromArgb(68, 68, 68), TextColor = Color.FromArgb(20, 20, 20) };
        send.Enabled = false; message.TextChanged += delegate { send.Enabled = !String.IsNullOrWhiteSpace(message.Text); };
        card.Controls.Add(icon); card.Controls.Add(title); card.Controls.Add(subtitle); card.Controls.Add(close); card.Controls.Add(editor); card.Controls.Add(divider); card.Controls.Add(target); card.Controls.Add(clear); card.Controls.Add(cancel); card.Controls.Add(send); Controls.Add(card); AcceptButton = send; CancelButton = cancel;
        Shown += delegate { message.Focus(); NativeMethods.SendMessage(message.Handle, 0x1501, new IntPtr(1), "请输入你想问的问题..."); };
    }
    private static Bitmap CreateBatchIcon(int size) { return CreateBatchGlyph(size, Color.FromArgb(47, 124, 255), 0); }
    private static Bitmap CreateBatchTargetIcon(int size) { return CreateBatchGlyph(size, Color.FromArgb(91, 111, 143), 1); }
    private static Bitmap CreateBatchSendIcon(int size) { return CreateBatchSendIcon(size, Color.White); }
    private static Bitmap CreateBatchSendIcon(int size, Color color) { return CreateBatchGlyph(size, color, 2); }
    private static Bitmap CreateBatchTrashIcon(int size) { return CreateBatchGlyph(size, Color.FromArgb(205, 205, 205), 3); }
    private static Bitmap CreateBatchCloseIcon(int size) { return CreateBatchGlyph(size, Color.FromArgb(123, 143, 175), 4); }
    private static Bitmap CreateBatchGlyph(int size, Color color, int type)
    {
        var bitmap = new Bitmap(size, size); using (var graphics = Graphics.FromImage(bitmap)) using (var pen = new Pen(color, Math.Max(1.2f, size / 8f))) { graphics.SmoothingMode = SmoothingMode.AntiAlias; graphics.Clear(Color.Transparent); var m = size / 2f;
            if (type == 0 || type == 1) { graphics.DrawRectangle(pen, size * .20f, size * .20f, size * .50f, size * .56f); graphics.DrawRectangle(pen, size * .35f, size * .34f, size * .50f, size * .56f); if (type == 0) graphics.DrawLine(pen, size * .52f, size * .55f, size * .76f, size * .55f); }
            else if (type == 2) { graphics.DrawLine(pen, size * .18f, m, size * .78f, m); graphics.DrawLine(pen, size * .56f, size * .30f, size * .80f, m); graphics.DrawLine(pen, size * .56f, size * .70f, size * .80f, m); }
            else if (type == 3) { graphics.DrawLine(pen, size * .28f, size * .34f, size * .72f, size * .34f); graphics.DrawRectangle(pen, size * .34f, size * .40f, size * .32f, size * .42f); graphics.DrawLine(pen, size * .42f, size * .24f, size * .58f, size * .24f); }
            else { graphics.DrawLine(pen, size * .25f, size * .25f, size * .75f, size * .75f); graphics.DrawLine(pen, size * .75f, size * .25f, size * .25f, size * .75f); }
        } return bitmap;
    }
}

internal sealed class DialogButton : Button
{
    public DialogButton(string text, Rectangle bounds, int tabIndex)
    {
        Text = text;
        Bounds = bounds;
        TabIndex = tabIndex;
        FlatStyle = FlatStyle.Flat;
        UseVisualStyleBackColor = false;
        BackColor = Color.FromArgb(52, 52, 52);
        ForeColor = Color.Gainsboro;
        FlatAppearance.BorderColor = Color.FromArgb(90, 90, 90);
        FlatAppearance.MouseOverBackColor = Color.FromArgb(68, 68, 68);
        FlatAppearance.MouseDownBackColor = Color.FromArgb(78, 78, 78);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -3, -3), ForeColor, BackColor);
    }
}

internal sealed class WorkspaceCommand
{
    public readonly string Name, Description;
    public readonly Action Execute;
    public Keys Shortcut;

    public WorkspaceCommand(string name, string description, Action execute, Keys shortcut = Keys.None)
    { Name = name; Description = description; Execute = execute; Shortcut = shortcut; }

    public override string ToString() { return Name; }
}

internal sealed class CommandPaletteDialog : Form
{
    private readonly TextBox search;
    private readonly ListBox commands;
    private readonly WorkspaceCommand[] allCommands;
    private readonly Button editShortcut;
    private readonly Button runCommand;
    private readonly Func<WorkspaceCommand, Keys, string> applyShortcut;
    private bool editingShortcut;
    public Action SelectedCommand { get; private set; }
    public void CloseFromOutside()
    {
        if (IsDisposed || editingShortcut) return;
        DialogResult = DialogResult.Cancel;
        Close();
    }
    public CommandPaletteDialog(WorkspaceCommand[] items, Func<WorkspaceCommand, Keys, string> applyShortcut)
    {
        Text = "命令面板"; ClientSize = new Size(720, 520); StartPosition = FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; KeyPreview = true; BackColor = Color.FromArgb(38, 38, 38); ForeColor = Color.Gainsboro; Font = new Font("Segoe UI", 9);
        this.applyShortcut = applyShortcut;
        allCommands = items;
        search = new TextBox { Bounds = new Rectangle(12, 12, 610, 30), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI", 11), BackColor = Color.FromArgb(25, 25, 25), ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle, AccessibleName = "输入命令名称", TabIndex = 0 };
        var tooltips = new ToolTip();
        runCommand = CreateIconButton("\uE768", "运行", 630, 2, tooltips);
        editShortcut = CreateIconButton("\uE8AC", "编辑快捷键 (F2)", 672, 3, tooltips);
        Disposed += delegate { tooltips.Dispose(); };
        commands = new ListBox { Bounds = new Rectangle(12, 50, 696, 458), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right, BorderStyle = BorderStyle.None, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 42, BackColor = Color.FromArgb(38, 38, 38), ForeColor = Color.Gainsboro };
        commands.TabIndex = 1;
        commands.DrawItem += DrawCommand;
        commands.SelectedIndexChanged += delegate
        {
            runCommand.Enabled = commands.SelectedIndex >= 0;
            editShortcut.Enabled = runCommand.Enabled;
        };
        runCommand.Click += delegate { ExecuteSelected(); };
        editShortcut.Click += delegate { EditSelectedShortcut(); };
        search.TextChanged += delegate { RefreshCommands(); };
        search.KeyDown += HandleSearchKey; commands.MouseClick += HandleCommandClick;
        commands.MouseDoubleClick += HandleCommandClick; commands.KeyDown += HandleListKey;
        Controls.Add(search); Controls.Add(commands); Controls.Add(runCommand); Controls.Add(editShortcut);
        Shown += delegate
        {
            if (Owner != null)
            {
                var width = Math.Min(1120, Math.Max(620, Owner.ClientSize.Width - 80));
                var height = Math.Min(760, Math.Max(420, Owner.ClientSize.Height - 80));
                ClientSize = new Size(width, height);
                Location = Owner.PointToScreen(new Point((Owner.ClientSize.Width - Width) / 2, 40));
            }
            search.Text = ""; NativeMethods.SendMessage(search.Handle, 0x1501, new IntPtr(1), "输入命令名称..."); RefreshCommands(); search.Focus();
        };
        Deactivate += delegate
        {
            if (editingShortcut || !IsHandleCreated) return;
            BeginInvoke((Action)delegate
            {
                if (editingShortcut || IsDisposed || !IsHandleCreated || !Visible) return;
                var foreground = NativeMethods.GetForegroundWindow();
                if (foreground == Handle || NativeMethods.IsChild(Handle, foreground) || NativeMethods.GetAncestor(foreground, 2) == Handle) return;
                DialogResult = DialogResult.Cancel; Close();
            });
        };
        KeyDown += delegate(object sender, KeyEventArgs args) { if (args.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); args.SuppressKeyPress = true; } };
    }

    private static Button CreateIconButton(string glyph, string label, int left, int tabIndex, ToolTip tooltips)
    {
        var icon = MainForm.CreateIconBitmap(glyph, 18);
        var button = new DialogButton("", new Rectangle(left, 12, 36, 27), tabIndex)
        {
            AccessibleName = label, Image = icon, Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        tooltips.SetToolTip(button, label);
        button.Disposed += delegate { icon.Dispose(); };
        return button;
    }
    private void RefreshCommands()
    {
        var query = search == null ? "" : search.Text.Trim(); commands.BeginUpdate(); commands.Items.Clear();
        foreach (var item in allCommands.Where(item => String.IsNullOrWhiteSpace(query) || item.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 || item.Description.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)) commands.Items.Add(item);
        if (commands.Items.Count > 0) commands.SelectedIndex = 0; commands.EndUpdate();
        runCommand.Enabled = commands.SelectedIndex >= 0;
        editShortcut.Enabled = runCommand.Enabled;
    }
    private void DrawCommand(object sender, DrawItemEventArgs args)
    {
        if (args.Index < 0) return; var item = (WorkspaceCommand)commands.Items[args.Index]; var selected = (args.State & DrawItemState.Selected) != 0;
        using (var background = new SolidBrush(selected ? Color.FromArgb(60, 60, 60) : Color.FromArgb(38, 38, 38))) args.Graphics.FillRectangle(background, args.Bounds);
        var shortcutBounds = GetShortcutBounds(args.Bounds);
        TextRenderer.DrawText(args.Graphics, item.Name, Font, new Rectangle(args.Bounds.X + 12, args.Bounds.Y + 5, Math.Max(1, shortcutBounds.Left - args.Bounds.X - 20), 18), Color.White, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(args.Graphics, ShortcutSettingsDialog.FormatShortcut(item.Shortcut), Font, shortcutBounds, Color.Silver,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        using (var descriptionFont = new Font("Segoe UI", 8)) TextRenderer.DrawText(args.Graphics, item.Description, descriptionFont, new Rectangle(args.Bounds.X + 12, args.Bounds.Y + 23, args.Bounds.Width - 24, 16), Color.Silver, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
    private void HandleSearchKey(object sender, KeyEventArgs args) { if (args.KeyCode == Keys.Down) { commands.Focus(); args.SuppressKeyPress = true; } else if (args.KeyCode == Keys.Enter) { ExecuteSelected(); args.SuppressKeyPress = true; } else if (args.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } }
    private void HandleListKey(object sender, KeyEventArgs args)
    {
        if (args.KeyCode == Keys.Enter) { ExecuteSelected(); args.SuppressKeyPress = true; }
    }
    private void HandleCommandClick(object sender, MouseEventArgs args)
    {
        if (args.Button != MouseButtons.Left) return;
        var index = commands.IndexFromPoint(args.Location);
        if (index < 0 || !commands.GetItemRectangle(index).Contains(args.Location)) return;
        commands.SelectedIndex = index;
        if (GetShortcutBounds(commands.GetItemRectangle(index)).Contains(args.Location))
        {
            if (args.Clicks == 1) EditSelectedShortcut();
        }
        else if (args.Clicks == 2) ExecuteSelected();
    }
    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if (keyData != Keys.F2 || !editShortcut.Enabled) return base.ProcessCmdKey(ref message, keyData);
        EditSelectedShortcut();
        return true;
    }
    private void EditSelectedShortcut()
    {
        var item = commands.SelectedItem as WorkspaceCommand;
        if (item == null) return;
        editingShortcut = true;
        try
        {
            using (var dialog = new ShortcutSettingsDialog(item.Name, item.Shortcut, shortcut => applyShortcut(item, shortcut)))
                dialog.ShowDialog(this);
        }
        finally { editingShortcut = false; }
        commands.Invalidate();
    }
    private static Rectangle GetShortcutBounds(Rectangle row) { return new Rectangle(Math.Max(row.X, row.Right - 188), row.Y + 4, Math.Min(176, row.Width - 12), Math.Max(1, row.Height - 8)); }
    private void ExecuteSelected() { if (commands.SelectedItem == null) return; SelectedCommand = ((WorkspaceCommand)commands.SelectedItem).Execute; DialogResult = DialogResult.OK; Close(); }
}

internal sealed class WorkspaceTabButton : Button
{
    private bool hovered, pressed;
    public bool ShowAttention;
    public WorkspaceTabIcon IconKind;
    public WorkspaceTabButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        MouseEnter += delegate { hovered = true; Invalidate(); };
        MouseLeave += delegate { hovered = pressed = false; Invalidate(); };
        MouseDown += delegate { pressed = true; Invalidate(); };
        MouseUp += delegate { pressed = false; Invalidate(); };
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(pressed ? FlatAppearance.MouseDownBackColor : hovered ? FlatAppearance.MouseOverBackColor : BackColor);
        var bounds = new Rectangle(Padding.Left, Padding.Top, Math.Max(0, Width - Padding.Horizontal), Math.Max(0, Height - Padding.Vertical));
        var textBounds = bounds;
        var showBell = ShowAttention && bounds.Width >= 16 && bounds.Height >= 16;
        if (IconKind != WorkspaceTabIcon.None && bounds.Width >= (showBell ? 34 : 24) && bounds.Height >= 16)
        {
            var iconBounds = new Rectangle(bounds.Left, bounds.Top + Math.Max(0, (bounds.Height - 16) / 2), 16, 16);
            WorkspaceTabIconRenderer.Draw(e.Graphics, IconKind, iconBounds);
            var iconSpace = showBell ? 18 : 21;
            textBounds.X += iconSpace;
            textBounds.Width -= iconSpace;
        }
        if (showBell)
        {
            var bell = new Rectangle(textBounds.Left, textBounds.Top + (textBounds.Height - 16) / 2, 16, 16);
            WorkspaceTabIconRenderer.DrawBell(e.Graphics, bell);
            var textX = bell.Right + 4;
            textBounds.Width = Math.Max(0, textBounds.Right - textX);
            textBounds.X = textX;
        }
        // Terminal clips a single title line as tabs shrink; neither wrap nor ellipsize.
        TextRenderer.DrawText(e.Graphics, Text, Font, textBounds, ForeColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, ClientRectangle);
    }
}

internal sealed class MainForm : Form
{
    private readonly DeskMeldRuntime runtime;
    private readonly bool ownsRuntime;
    private readonly List<Workspace> workspaces = new List<Workspace>();
    private readonly Panel deck = new Panel();
    private Workspace selectedWorkspace;
    private Workspace initialTerminalWorkspace;
    private readonly Dictionary<Workspace, List<BrowserLauncherTile>> startupPending;
    private bool startupRestoreReady;
    private int lastUserActivityTick;
    private readonly FlowLayoutPanel tabButtons = new FlowLayoutPanel();
    private Panel headerTabsHost, tabActions, tabViewport;
    private Button tabBackward, tabForward;
    private int tabScrollOffset;
    private bool updatingTabButtons, closing;
    private readonly ContextMenuStrip favorites = new ContextMenuStrip();
    private readonly HashSet<ToolStripDropDown> openMenus = new HashSet<ToolStripDropDown>();
    private readonly List<FavoriteItem> favoriteItems;
    private readonly List<WorkspaceBookmark> workspaceFavorites;
    private readonly string favoritesFile = Path.Combine(AppConfiguration.DirectoryPath, "favorites.txt");
    private readonly string workspaceFavoritesFile = Path.Combine(AppConfiguration.DirectoryPath, "workspaces.xml");
    private readonly System.Threading.SemaphoreSlim launchLock;
    private readonly ToolTip tooltips = new ToolTip();
    private readonly System.Windows.Forms.Timer browserMonitor = new System.Windows.Forms.Timer { Interval = 250 };
    private Button maximizeButton;
    private ApprovalIndicatorButton approvalButton;
    private AgentApprovalDropdown approvalDropdown;
    private Control headerDragSource;
    private Point headerPressPoint;
    private int? lastHeaderClickTick;
    private Point lastHeaderClickPoint;
    private Icon appIcon;
    private bool broadcasting;
    private CommandPaletteDialog activeCommandPalette;
    private const uint WorkspaceCommandMessage = 0x8001;
    private const uint CommandPaletteMessage = 0x8002;
    internal const uint PanePointerMessage = 0x8004;
    private const uint NewWindowMessage = 0x8005;
    private const uint CloseWindowMessage = 0x8006;
    private const uint NewWorkspaceMessage = 0x8007;
    private readonly Dictionary<BrowserLaunchPage, string> pendingBrowserWindows;
    private readonly Action<string, string> startBrowser;
    private readonly int browserLaunchTimeout;
    private readonly Task<string[]> wslDistributions;
    private readonly WorkspaceCommand broadcastCommand, splitRightCommand, splitDownCommand, powerShellCommand;
    private readonly WorkspaceCommand[] workspaceCommands;
    private bool autoOpenWorkspaceFavorites = true;
    private int lastTerminalAttentionTick;
    private Workspace lastTerminalAttentionWorkspace;
    private int terminalFocusRequest;
    private Panel tabDropMarker;
    private bool workspaceDragActive;
    private bool tabDragCanceled;
    private int redrawLockDepth;
    private readonly Dictionary<TerminalTile, Action<TerminalNotification>> terminalAttentionHandlers = new Dictionary<TerminalTile, Action<TerminalNotification>>();
    internal DeskMeldRuntime Runtime { get { return runtime; } }

    internal static Bitmap CreateIconBitmap(string glyph, int size)
    {
        var bitmap = new Bitmap(size, size);
        using (var graphics = Graphics.FromImage(bitmap))
        using (var pen = new Pen(Color.Gainsboro, Math.Max(1.2f, size / 10f)))
        using (var fill = new SolidBrush(Color.Gainsboro))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);
            var inset = size * 0.22f; var middle = size / 2f; var end = size - inset;
            if (glyph == "\uE710")
            {
                graphics.DrawLine(pen, middle, inset, middle, end); graphics.DrawLine(pen, inset, middle, end, middle);
            }
            else if (glyph == "\uE70D")
            {
                graphics.DrawLines(pen, new[] { new PointF(inset, size * .38f), new PointF(middle, size * .64f), new PointF(end, size * .38f) });
            }
            else if (glyph == "\uE921") graphics.DrawLine(pen, inset, middle, end, middle);
            else if (glyph == "\uE922") graphics.DrawRectangle(pen, inset, inset, end - inset, end - inset);
            else if (glyph == "\uE923")
            {
                graphics.DrawRectangle(pen, size * .30f, inset, size * .48f, size * .48f);
                graphics.DrawLine(pen, size * .28f, size * .40f, size * .28f, size * .78f); graphics.DrawLine(pen, size * .28f, size * .78f, size * .68f, size * .78f);
            }
            else if (glyph == "\uE8BB")
            {
                graphics.DrawLine(pen, inset, inset, end, end); graphics.DrawLine(pen, end, inset, inset, end);
            }
            else if (glyph == "\uE734")
            {
                var points = new PointF[10]; for (var index = 0; index < points.Length; index++) { var angle = -Math.PI / 2 + index * Math.PI / 5; var radius = (float)(index % 2 == 0 ? size * .43 : size * .19); points[index] = new PointF(middle + (float)Math.Cos(angle) * radius, middle + (float)Math.Sin(angle) * radius); }
                graphics.FillPolygon(fill, points);
            }
            else if (glyph == "\uE8AC")
            {
                graphics.DrawLine(pen, size * .28f, size * .72f, size * .70f, size * .30f); graphics.DrawLine(pen, size * .24f, size * .78f, size * .38f, size * .74f); graphics.DrawLine(pen, size * .67f, size * .27f, size * .75f, size * .35f);
            }
            else if (glyph == "\uE768")
            {
                graphics.FillPolygon(fill, new[] { new PointF(size * .31f, size * .18f),
                    new PointF(size * .78f, middle), new PointF(size * .31f, size * .82f) });
            }
            else if (glyph == "\uE73E")
            {
                graphics.DrawLine(pen, size * .25f, size * .50f, size * .70f, size * .50f); graphics.DrawLine(pen, size * .52f, size * .32f, size * .73f, size * .50f); graphics.DrawLine(pen, size * .52f, size * .68f, size * .73f, size * .50f);
            }
            else graphics.DrawRectangle(pen, inset, inset, end - inset, end - inset);
        }
        return bitmap;
    }
    private static Icon LoadAppIcon()
    {
        try
        {
            var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DeskMeld.ico");
            if (File.Exists(path)) using (var source = new Icon(path)) return (Icon)source.Clone();
        }
        catch { }
        try
        {
            using (var source = Icon.ExtractAssociatedIcon(Application.ExecutablePath)) return source == null ? null : (Icon)source.Clone();
        }
        catch { }
        return null;
    }

    public MainForm() : this(null, WindowLaunchMode.Primary, false, StartBrowser, 40000) { }

    public MainForm(bool startingForTerminal) : this(null, WindowLaunchMode.Primary, startingForTerminal, StartBrowser, 40000) { }

    internal MainForm(bool startingForTerminal, Action<string, string> startBrowser, int browserLaunchTimeout = 40000)
        : this(null, WindowLaunchMode.Primary, startingForTerminal, startBrowser, browserLaunchTimeout) { }

    internal MainForm(DeskMeldRuntime runtime, WindowLaunchMode mode, bool startingForTerminal, Action<string, string> startBrowser, int browserLaunchTimeout = 40000, bool createInitialWorkspace = true, bool usePowerShellFallback = false)
    {
        this.runtime = runtime ?? new DeskMeldRuntime();
        ownsRuntime = runtime == null;
        this.startBrowser = startBrowser ?? StartBrowser;
        this.browserLaunchTimeout = browserLaunchTimeout;
        favoriteItems = this.runtime.FavoriteItems;
        workspaceFavorites = this.runtime.WorkspaceFavorites;
        startupPending = this.runtime.StartupPending;
        launchLock = this.runtime.BrowserLaunchLock;
        pendingBrowserWindows = this.runtime.PendingBrowserWindows;
        wslDistributions = this.runtime.WslDistributions;
        broadcastCommand = new WorkspaceCommand("向网页聊天输入框批量发送", "仅向当前工作区的网页聊天输入框发送消息，跳过终端", ShowBroadcastDialog, Keys.Control | Keys.Shift | Keys.Enter);
        splitRightCommand = new WorkspaceCommand("新增横向窗格", "左右拆分当前窗格", () => AddLauncher(null), Keys.Control | Keys.Shift | Keys.Oemplus);
        splitDownCommand = new WorkspaceCommand("上下拆分当前窗格", "在当前窗格下方添加工具", () => AddLauncher(null, PaneSplitDirection.TopBottom));
        powerShellCommand = new WorkspaceCommand("打开 PowerShell", "在当前窗格旁启动终端", AddPowerShell);
        workspaceCommands = new[] { broadcastCommand, splitRightCommand, splitDownCommand, powerShellCommand };
        Text = "DeskMeld";
        Width = 1280; Height = 820; MinimumSize = new Size(760, 520);
        StartPosition = mode == WindowLaunchMode.Primary ? FormStartPosition.CenterScreen : FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.None; BackColor = Color.FromArgb(32, 32, 32); ForeColor = Color.White; Font = new Font("Segoe UI", 9);
        DoubleBuffered = true;
        WindowState = mode == WindowLaunchMode.Primary ? FormWindowState.Maximized : FormWindowState.Normal;
        appIcon = LoadAppIcon(); if (appIcon != null) Icon = appIcon;
        LoadSettings(); LoadFavorites(); LoadWorkspaceFavorites();
        favorites.Renderer = new TabMenuRenderer(); favorites.Font = Font; favorites.Padding = new Padding(0, 6, 0, 6); TrackMenu(favorites); BuildUi();
        var startupWorkspaces = mode == WindowLaunchMode.Primary
            ? workspaceFavorites.Where(item => item.OpenOnStartup).ToArray()
            : new WorkspaceBookmark[0];
        if (createInitialWorkspace && !startingForTerminal && autoOpenWorkspaceFavorites && startupWorkspaces.Length > 0)
        {
            foreach (var bookmark in startupWorkspaces) RestoreWorkspaceFavorite(bookmark, new List<BrowserLauncherTile>());
            SelectWorkspace(workspaces[0]);
        }
        else if (createInitialWorkspace)
        {
            if (usePowerShellFallback && !startingForTerminal)
            {
                var title = Program.IsAdministrator() ? "管理员:PowerShell" : "PowerShell";
                var workspace = CreateWorkspace(title, false);
                var terminal = CreateTerminalTile(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
                terminal.AccessibleName = title;
                workspace.AddPane(terminal);
                workspace.Text = title;
                UpdateWorkspaceAutoTitle(workspace);
                SelectWorkspace(workspace);
            }
            else
            {
                AddWorkspace("工作区 1");
                if (startingForTerminal) initialTerminalWorkspace = selectedWorkspace;
            }
        }
        var windowRuntime = this.runtime;
        Shown += delegate
        {
            startupRestoreReady = true;
            ScheduleStartupPanes();
            windowRuntime.AgentApprovals.Start();
        };
        Activated += delegate { windowRuntime.ActivateWindow(this); };
        browserMonitor.Tick += delegate { RemoveClosedBrowsers(); }; browserMonitor.Start();
        FormClosed += delegate
        {
            windowRuntime.FavoritesChanged -= RuntimeFavoritesChanged;
            windowRuntime.SettingsChanged -= RuntimeSettingsChanged;
            windowRuntime.AgentApprovals.Changed -= RefreshApprovalButton;
            if (approvalDropdown != null && !approvalDropdown.IsDisposed) approvalDropdown.Close();
            windowRuntime.UnregisterWindow(this);
            browserMonitor.Dispose();
            if (Icon != null) Icon.Dispose();
            appIcon = null;
            if (ownsRuntime) windowRuntime.Dispose();
        };
        windowRuntime.FavoritesChanged += RuntimeFavoritesChanged;
        windowRuntime.SettingsChanged += RuntimeSettingsChanged;
        windowRuntime.AgentApprovals.Changed += RefreshApprovalButton;
        windowRuntime.RegisterWindow(this);
    }

    private void BuildUi()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty, Padding = Padding.Empty, BackColor = BackColor }; root.RowStyles.Add(new RowStyle(SizeType.Absolute, 32)); root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); Controls.Add(root);
        var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, BackColor = BackColor };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 242));
        tabButtons.Dock = DockStyle.None; tabButtons.Margin = Padding.Empty; tabButtons.Padding = new Padding(8, 0, 0, 0); tabButtons.WrapContents = false; tabButtons.AutoScroll = false; tabButtons.BackColor = BackColor;
        headerTabsHost = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        tabViewport = new Panel { Dock = DockStyle.None, Margin = Padding.Empty, BackColor = BackColor };
        tabViewport.Controls.Add(tabButtons); headerTabsHost.Controls.Add(tabViewport);
        tabBackward = MakeButton("‹"); tabBackward.Font = new Font("Segoe UI", 16); tabBackward.Width = 22; tabBackward.Height = 32; tabBackward.TabStop = false; tabBackward.Visible = false;
        tabForward = MakeButton("›"); tabForward.Font = new Font("Segoe UI", 16); tabForward.Width = 22; tabForward.Height = 32; tabForward.TabStop = false; tabForward.Visible = false;
        tabBackward.AccessibleName = "向左滚动工作区标签"; tabForward.AccessibleName = "向右滚动工作区标签";
        tabBackward.Click += delegate { ScrollTabs(-1); }; tabForward.Click += delegate { ScrollTabs(1); };
        tabViewport.Controls.Add(tabBackward); tabViewport.Controls.Add(tabForward);
        header.Controls.Add(headerTabsHost, 0, 0);
        tabActions = new Panel { Height = 32, Width = 60, BackColor = BackColor };
        var plus = MakeIconButton("\uE710", "新建工作区", 32); plus.Location = new Point(2, 0); plus.Click += delegate { AddWorkspace("工作区 " + (workspaces.Count + 1)); };
        var dropdown = MakeIconButton("\uE70D", "工作区菜单", 26); dropdown.Location = new Point(34, 0);
        dropdown.Click += delegate { RefreshFavorites(); favorites.Show(dropdown, new Point(0, dropdown.Height)); };
        tabActions.Controls.Add(plus); tabActions.Controls.Add(dropdown); headerTabsHost.Controls.Add(tabActions);
        tabDropMarker = new Panel { Width = 2, Height = 30, Visible = false, BackColor = Color.FromArgb(101, 177, 232) };
        headerTabsHost.Controls.Add(tabDropMarker);
        ConfigureTabDropTarget(header); ConfigureTabDropTarget(headerTabsHost); ConfigureTabDropTarget(tabViewport); ConfigureTabDropTarget(tabButtons); ConfigureTabDropTarget(tabActions); ConfigureTabDropTarget(tabDropMarker);
        headerTabsHost.SizeChanged += delegate { UpdateTabWidths(); };
        tabButtons.SizeChanged += delegate { UpdateTabWidths(); };
        // Leave a wider draggable strip between workspace actions and window controls.
        var captions = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(58, 0, 0, 0), WrapContents = false };
        foreach (var area in new Control[] { header, headerTabsHost, tabViewport, tabButtons, tabActions, captions })
        {
            area.MouseDown += HeaderMouseDown;
            area.MouseMove += HeaderMouseMove;
            area.MouseUp += delegate { headerDragSource = null; };
            area.MouseCaptureChanged += delegate { if (headerDragSource == area && !area.Capture) headerDragSource = null; };
        }
        approvalButton = new ApprovalIndicatorButton(); approvalButton.Click += delegate { ShowAgentApprovals(); }; tooltips.SetToolTip(approvalButton, "Agent 审批"); approvalButton.AccessibleName = "Agent 审批"; captions.Controls.Add(approvalButton);
        var minimize = MakeCaption("\uE921", "最小化"); minimize.Click += delegate { WindowState = FormWindowState.Minimized; }; captions.Controls.Add(minimize);
        maximizeButton = MakeCaption("\uE922", "最大化 / 还原"); maximizeButton.Click += delegate { ToggleMaximize(); }; captions.Controls.Add(maximizeButton);
        Resize += delegate { maximizeButton.Text = WindowState == FormWindowState.Maximized ? "\uE923" : "\uE922"; SetIcon(maximizeButton, 10); };
        var close = MakeCaption("\uE8BB", "关闭"); close.Click += delegate { Close(); }; close.FlatAppearance.MouseOverBackColor = Color.FromArgb(196, 43, 28); captions.Controls.Add(close); header.Controls.Add(captions, 1, 0);
        root.Controls.Add(header, 0, 0);
        var body = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        deck.Dock = DockStyle.Fill; deck.Margin = Padding.Empty; deck.BackColor = Color.FromArgb(12, 12, 12); body.Controls.Add(deck);
        root.Controls.Add(body, 0, 1);
        FormClosing += delegate
        {
            closing = true;
            if (runtime.WindowCount == 1) runtime.SaveWindowSession();
            browserMonitor.Stop();
            foreach (var tile in workspaces.SelectMany(item => item.Tiles).ToArray()) tile.HideBrowser();
            foreach (var workspace in workspaces.ToArray())
            {
                foreach (var terminal in workspace.Panes.OfType<TerminalTile>().ToArray()) terminal.Shutdown();
                foreach (var tile in workspace.Tiles.ToArray()) tile.CloseBrowser();
            }
        };
        RefreshFavorites();
    }

    private void RefreshApprovalButton()
    {
        if (IsDisposed || Disposing || closing) return;
        if (InvokeRequired)
        {
            try { BeginInvoke((Action)RefreshApprovalButton); } catch (InvalidOperationException) { }
            return;
        }
        if (approvalButton == null || approvalButton.IsDisposed) return;
        approvalButton.Count = runtime.AgentApprovals.Approvals.Count;
        approvalButton.Invalidate();
        tooltips.SetToolTip(approvalButton, runtime.AgentApprovals.Configured ? "Agent 审批" : "配置 Agent 审批网关");
        if (approvalDropdown != null && approvalDropdown.Visible) approvalDropdown.RefreshItems();
    }

    private void ShowAgentApprovals()
    {
        if (approvalDropdown != null && !approvalDropdown.IsDisposed)
        {
            var wasVisible = approvalDropdown.Visible;
            approvalDropdown.Close();
            if (wasVisible) return;
        }
        if (!runtime.AgentApprovals.Configured && !ShowGatewaySettings()) return;
        approvalDropdown = new AgentApprovalDropdown(runtime.AgentApprovals, ShowGatewaySettings, approvalButton);
        var point = approvalButton.PointToScreen(new Point(approvalButton.Width - approvalDropdown.Width, approvalButton.Height + 6));
        var area = Screen.FromControl(this).WorkingArea;
        point.X = Math.Max(area.Left, Math.Min(area.Right - approvalDropdown.Width, point.X));
        point.Y = Math.Max(area.Top, Math.Min(area.Bottom - approvalDropdown.Height, point.Y));
        approvalDropdown.Location = point;
        approvalDropdown.Show(this);
    }

    private bool ShowGatewaySettings()
    {
        while (true)
        {
            using (var dialog = new AgentGatewaySettingsDialog(runtime.AgentApprovals.Endpoint, runtime.AgentApprovals.Token))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return false;
                try
                {
                    if (String.IsNullOrWhiteSpace(dialog.Endpoint) && String.IsNullOrWhiteSpace(dialog.Token)) runtime.AgentApprovals.ClearConfiguration();
                    else runtime.AgentApprovals.Configure(dialog.Endpoint, dialog.Token);
                    WriteSettings();
                    RefreshApprovalButton();
                    return true;
                }
                catch (Exception error)
                {
                    MessageBox.Show(this, error.Message, "Agent 审批设置", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }
    }

    private static Button MakeButton(string text)
    {
        var button = new Button { Text = text, AutoSize = false, Height = 32, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(32, 32, 32), ForeColor = Color.Gainsboro, Margin = new Padding(0), TabStop = false }; button.Disposed += delegate { if (button.Image != null) { var old = button.Image; button.Image = null; old.Dispose(); } }; button.FlatAppearance.BorderSize = 0; button.FlatAppearance.MouseOverBackColor = Color.FromArgb(52, 52, 52); return button;
    }
    private static Button MakeTabButton(string text, bool selected)
    {
        var button = MakeButton(text); button.BackColor = selected ? Color.FromArgb(12, 12, 12) : Color.FromArgb(32, 32, 32); button.Padding = new Padding(8, 0, 8, 0); return button;
    }
    private static void SetIcon(Button button, float size)
    {
        var glyph = String.IsNullOrEmpty(button.Text) ? button.Tag as string : button.Text; if (glyph == null) return; button.Tag = glyph; button.Text = "";
        if (button.Image != null) button.Image.Dispose();
        button.Image = CreateIconBitmap(glyph, (int)Math.Max(16, size * 1.8f)); button.ImageAlign = ContentAlignment.MiddleCenter; button.Padding = Padding.Empty;
    }
    private Button MakeIconButton(string glyph, string tooltip, int width)
    {
        var button = MakeButton(glyph); button.Width = width; button.Height = 32; SetIcon(button, 10); tooltips.SetToolTip(button, tooltip); button.AccessibleName = tooltip; return button;
    }
    private void HeaderMouseDown(object sender, MouseEventArgs args)
    {
        if (args.Button != MouseButtons.Left) return;
        var area = (Control)sender;
        var point = area.PointToScreen(args.Location);
        var now = Environment.TickCount;
        var elapsed = lastHeaderClickTick.HasValue ? unchecked(now - lastHeaderClickTick.Value) : -1;
        var distance = SystemInformation.DoubleClickSize;
        if (elapsed >= 0 && elapsed <= SystemInformation.DoubleClickTime &&
            Math.Abs(point.X - lastHeaderClickPoint.X) <= distance.Width / 2 &&
            Math.Abs(point.Y - lastHeaderClickPoint.Y) <= distance.Height / 2)
        {
            lastHeaderClickTick = null;
            headerDragSource = null;
            ToggleMaximize();
            return;
        }
        lastHeaderClickTick = now;
        lastHeaderClickPoint = point;
        headerDragSource = area;
        headerPressPoint = point;
    }

    private void HeaderMouseMove(object sender, MouseEventArgs args)
    {
        if (headerDragSource != sender || (args.Button & MouseButtons.Left) == 0) return;
        var point = headerDragSource.PointToScreen(args.Location);
        var threshold = SystemInformation.DragSize;
        if (Math.Abs(point.X - headerPressPoint.X) <= threshold.Width / 2 &&
            Math.Abs(point.Y - headerPressPoint.Y) <= threshold.Height / 2) return;

        headerDragSource = null;
        lastHeaderClickTick = null;
        if (WindowState == FormWindowState.Maximized) PrepareWindowForDrag(point);
        NativeMethods.ReleaseCapture();
        var coordinates = unchecked((point.X & 0xffff) | (point.Y << 16));
        NativeMethods.SendMessage(Handle, 0x00A1, new IntPtr(2), new IntPtr(coordinates));
    }
    private Workspace CurrentWorkspace() { return selectedWorkspace; }
    private Workspace CreateWorkspace(string name, bool select = true)
    {
        var workspace = new Workspace(name) { Visible = select };
        workspaces.Add(workspace);
        deck.Controls.Add(workspace);
        if (select) SelectWorkspace(workspace);
        return workspace;
    }
    private void AddWorkspace(string name)
    {
        var workspace = CreateWorkspace(name, false);
        var launcher = AddWorkspaceLauncher(workspace, "msedge", null);
        SelectWorkspace(workspace);
        launcher.FocusBrowser();
    }
    internal WindowSessionBookmark CaptureWindowSession()
    {
        if (IsDisposed || Disposing) return null;
        var bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        if (bounds.Width < MinimumSize.Width || bounds.Height < MinimumSize.Height) bounds = Bounds;
        var session = new WindowSessionBookmark
        {
            Left = bounds.Left, Top = bounds.Top, Width = bounds.Width, Height = bounds.Height,
            Maximized = WindowState == FormWindowState.Maximized,
            SelectedIndex = selectedWorkspace == null ? 0 : Math.Max(0, workspaces.IndexOf(selectedWorkspace))
        };
        foreach (var workspace in workspaces)
        {
            var bookmark = new WorkspaceBookmark { Name = workspace.Text, IsFavorite = false, OpenOnStartup = false };
            if (CaptureWorkspaceLayout(workspace, bookmark, false)) session.Workspaces.Add(bookmark);
        }
        return session;
    }

    internal void RestoreWindowGeometry(WindowSessionBookmark session)
    {
        if (session == null) return;
        var width = Math.Max(MinimumSize.Width, session.Width);
        var height = Math.Max(MinimumSize.Height, session.Height);
        var desired = new Rectangle(session.Left, session.Top, width, height);
        if (!Screen.AllScreens.Any(screen => screen.WorkingArea.IntersectsWith(desired)))
            desired = new Rectangle(Screen.PrimaryScreen.WorkingArea.Left + 48, Screen.PrimaryScreen.WorkingArea.Top + 48, width, height);
        StartPosition = FormStartPosition.Manual;
        Bounds = desired;
        WindowState = session.Maximized ? FormWindowState.Maximized : FormWindowState.Normal;
    }

    internal void RestoreWindowSession(WindowSessionBookmark session)
    {
        RestoreWindowGeometry(session);
        if (session == null) return;
        foreach (var bookmark in session.Workspaces)
        {
            if (bookmark == null || bookmark.Panes == null) continue;
            RestoreWorkspaceFavorite(bookmark, new List<BrowserLauncherTile>());
        }
        if (workspaces.Count == 0) AddWorkspace("工作区 1");
        var index = Math.Max(0, Math.Min(workspaces.Count - 1, session.SelectedIndex));
        SelectWorkspace(workspaces[index]);
        if (session.Active) Shown += delegate { Activate(); };
    }

    private void OpenNewWindow()
    {
        var source = runtime.ActiveWindow;
        var form = new MainForm(runtime, WindowLaunchMode.Secondary, false, startBrowser, browserLaunchTimeout);
        var screen = source == null ? Screen.PrimaryScreen : Screen.FromControl(source);
        var area = screen.WorkingArea;
        var origin = source == null || source.WindowState != FormWindowState.Normal
            ? new Point(area.Left + 48, area.Top + 48)
            : new Point(source.Left + 36, source.Top + 36);
        origin.X = Math.Max(area.Left, Math.Min(area.Right - form.Width, origin.X));
        origin.Y = Math.Max(area.Top, Math.Min(area.Bottom - form.Height, origin.Y));
        form.Location = origin;
        form.Show();
        runtime.ActivateWindow(form);
        form.Activate();
    }
    private void ReleaseBrowserInputQueues(BrowserTile keep = null)
    {
        foreach (var tile in workspaces.SelectMany(item => item.Tiles).ToArray()) if (tile != keep && !tile.IsDisposed) tile.ReleaseInputQueue();
    }
    private void SelectWorkspace(Workspace workspace)
    {
        if (closing || workspace == null || workspace.IsDisposed || workspace.Disposing || !workspaces.Contains(workspace)) return;
        var changed = selectedWorkspace != workspace;
        WithWindowRedraw(delegate
        {
            ClearWorkspaceAttention(workspace);
            if (changed)
            {
                ReleaseBrowserInputQueues();
                var previous = selectedWorkspace;
                selectedWorkspace = workspace;
                if (previous != null && previous != workspace && !previous.IsDisposed && !previous.Disposing)
                {
                    previous.Visible = false;
                    foreach (var tile in previous.Tiles.ToArray()) if (!tile.IsDisposed) tile.HideBrowser();
                }
                foreach (var item in workspaces.ToArray()) item.Visible = item == workspace;
                foreach (var tile in workspace.Tiles.ToArray()) if (!tile.IsDisposed) tile.ShowBrowser();
                workspace.BringToFront();
            }
            workspace.LayoutPanes(); UpdateWorkspaceAutoTitle(workspace); RefreshTabButtons();
            StartWorkspaceStartupPanes(workspace);
        });
        ScheduleTerminalFocus(workspace);
    }

    private void ScheduleTerminalFocus(Workspace workspace)
    {
        var terminal = workspace == null ? null : workspace.ActivePane as TerminalTile;
        if (terminal == null || terminal.IsDisposed || !IsHandleCreated || closing) return;
        var request = ++terminalFocusRequest;
        try
        {
            BeginInvoke((Action)delegate
            {
                if (request != terminalFocusRequest || closing || IsDisposed || Disposing || workspaceDragActive ||
                    selectedWorkspace != workspace || !workspace.Visible || terminal.IsDisposed || !terminal.Visible) return;
                terminal.FocusTerminal();
            });
        }
        catch (InvalidOperationException) { }
    }

    private void WithWindowRedraw(Action action)
    {
        if (action == null) return;
        var acquire = redrawLockDepth == 0 && IsHandleCreated && !IsDisposed && !Disposing;
        var locked = acquire && NativeMethods.LockWindowUpdate(Handle);
        redrawLockDepth++;
        try { action(); }
        finally
        {
            redrawLockDepth--;
            if (locked)
            {
                NativeMethods.LockWindowUpdate(IntPtr.Zero);
                if (!IsDisposed && !Disposing)
                {
                    Invalidate(true);
                    Update();
                }
            }
        }
    }
    private bool updatingTabWidths;
    private const int DefaultTabWidth = 240;
    private int tabItemWidth = DefaultTabWidth;
    private void ScrollTabs(int direction)
    {
        int step = Math.Max(96, tabViewport.ClientSize.Width - 64);
        tabScrollOffset += direction * step; UpdateTabWidths();
    }
    private void UpdateTabWidths()
    {
        if (updatingTabWidths || tabActions == null || closing || tabButtons.IsDisposed) return;
        updatingTabWidths = true;
        try
        {
            int count = workspaces.Count;
            const int actionsWidth = 60;
            int hostWidth = Math.Max(0, headerTabsHost.ClientSize.Width);
            int naturalWidth = 8 + count * (DefaultTabWidth + 2);
            bool actionsFollowTabs = naturalWidth + actionsWidth <= hostWidth;
            int viewport = actionsFollowTabs ? naturalWidth : Math.Max(0, hostWidth - actionsWidth);
            int fitted = count == 0 ? DefaultTabWidth : (viewport - 8) / count - 2;
            tabItemWidth = Math.Max(68, Math.Min(DefaultTabWidth, fitted));
            int contentWidth = 8 + count * (tabItemWidth + 2);
            bool overflow = contentWidth > viewport;
            int buttonWidth = overflow ? 22 : 0;
            int usable = Math.Max(0, viewport - buttonWidth * 2);
            int total = 8 + count * (tabItemWidth + 2);
            int maxOffset = Math.Max(0, total - usable);
            tabScrollOffset = Math.Max(0, Math.Min(maxOffset, tabScrollOffset));
            if (selectedWorkspace != null)
            {
                int selected = workspaces.IndexOf(selectedWorkspace); int left = 8 + selected * (tabItemWidth + 2); int right = left + tabItemWidth;
                if (left < tabScrollOffset) tabScrollOffset = left;
                else if (right > tabScrollOffset + usable) tabScrollOffset = Math.Min(maxOffset, right - usable);
            }
            tabViewport.SetBounds(0, 0, viewport, 32);
            tabActions.SetBounds(viewport, 0, actionsWidth, 32);
            tabButtons.SetBounds(buttonWidth - tabScrollOffset, 0, Math.Max(usable, total), 32);
            tabBackward.Visible = tabForward.Visible = overflow;
            tabBackward.SetBounds(0, 0, buttonWidth, 32); tabForward.SetBounds(viewport - buttonWidth, 0, buttonWidth, 32);
            if (overflow) { tabBackward.BringToFront(); tabForward.BringToFront(); }
            tabButtons.SuspendLayout();
            foreach (Control holder in tabButtons.Controls)
            {
                holder.Width = tabItemWidth; holder.Margin = new Padding(0, 0, 2, 0);
                var title = holder.Controls.OfType<Button>().FirstOrDefault(button => button.AccessibleName != "关闭标签页");
                if (title != null) title.Padding = new Padding(tabItemWidth < 88 ? 4 : 8, 0, 4, 0);
                var close = holder.Controls.OfType<Button>().FirstOrDefault(button => button.AccessibleName == "关闭标签页");
                if (close != null) close.Visible = true;
            }
            tabButtons.ResumeLayout(true);
        }
        finally { updatingTabWidths = false; }
    }
    private void RefreshTabButtons()
    {
        if (closing || IsDisposed || Disposing || tabButtons == null || tabButtons.IsDisposed) return;
        if (updatingTabButtons) return;
        updatingTabButtons = true;
        var redraw = tabButtons.IsHandleCreated;
        if (redraw) NativeMethods.SendMessage(tabButtons.Handle, 0x000B, IntPtr.Zero, IntPtr.Zero);
        tabButtons.SuspendLayout();
        try
        {
            var live = new HashSet<Workspace>(workspaces);
            foreach (Control control in tabButtons.Controls.Cast<Control>().ToArray())
            {
                var workspace = control.Tag as Workspace;
                if (workspace != null && live.Contains(workspace)) continue;
                tabButtons.Controls.Remove(control);
                control.Dispose();
            }

            var holders = new Dictionary<Workspace, Control>();
            foreach (Control control in tabButtons.Controls)
            {
                var workspace = control.Tag as Workspace;
                if (workspace != null) holders[workspace] = control;
            }
            foreach (var workspace in workspaces)
            {
                Control holder;
                if (!holders.TryGetValue(workspace, out holder))
                {
                    holder = CreateTabHolder(workspace);
                    tabButtons.Controls.Add(holder);
                    holders[workspace] = holder;
                }
                UpdateTabHolder(holder, workspace);
            }
            for (int index = 0; index < workspaces.Count; index++)
                tabButtons.Controls.SetChildIndex(holders[workspaces[index]], index);
        }
        finally
        {
            tabButtons.ResumeLayout(true);
            if (redraw)
            {
                NativeMethods.SendMessage(tabButtons.Handle, 0x000B, new IntPtr(1), IntPtr.Zero);
                // A child button invalidated while redraw was disabled loses its paint region.
                tabButtons.Invalidate(true);
            }
            updatingTabButtons = false;
        }
        UpdateTabWidths();
    }

    private Control CreateTabHolder(Workspace item)
    {
        var holder = new Panel { Width = 180, Height = 32, Margin = new Padding(0, 0, 2, 0) };
        holder.Tag = item;
        var button = new WorkspaceTabButton { Text = item.Text, AccessibleName = item.Text, AutoEllipsis = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, FlatStyle = FlatStyle.Flat, BackColor = item == selectedWorkspace ? Color.FromArgb(12, 12, 12) : Color.FromArgb(32, 32, 32), ForeColor = Color.Gainsboro, Padding = new Padding(8, 0, 4, 0), Margin = Padding.Empty, TabStop = false, ShowAttention = item.NeedsAttention, IconKind = item.TabIcon };
        button.FlatAppearance.BorderSize = 0; button.FlatAppearance.MouseOverBackColor = Color.FromArgb(52, 52, 52); button.FlatAppearance.MouseDownBackColor = Color.FromArgb(64, 64, 64);
        button.Click += delegate { SelectWorkspace(item); }; tooltips.SetToolTip(button, WorkspaceTabTooltip(item));
        var dragOrigin = Point.Empty;
        button.MouseDown += delegate(object sender, MouseEventArgs args) { if (args.Button == MouseButtons.Left) dragOrigin = args.Location; };
        button.MouseMove += delegate(object sender, MouseEventArgs args)
        {
            if ((args.Button & MouseButtons.Left) == 0 || dragOrigin.IsEmpty) return;
            if (Math.Abs(args.X - dragOrigin.X) < SystemInformation.DragSize.Width && Math.Abs(args.Y - dragOrigin.Y) < SystemInformation.DragSize.Height) return;
            dragOrigin = Point.Empty;
            BeginTabDrag(item);
        };
        button.QueryContinueDrag += delegate(object sender, QueryContinueDragEventArgs args) { if (args.EscapePressed || args.Action == DragAction.Cancel) tabDragCanceled = true; };
        var close = MakeTabButton("\uE8BB", item == selectedWorkspace); SetIcon(close, 10); close.Dock = DockStyle.Right; close.Width = 24; close.Click += delegate { CloseWorkspace(item); }; tooltips.SetToolTip(close, "关闭标签页"); close.AccessibleName = "关闭标签页";
        close.Padding = new Padding(0, 0, 6, 0);
        var menu = new ContextMenuStrip { Renderer = new TabMenuRenderer(), Font = Font, Padding = new Padding(0, 6, 0, 6), ImageScalingSize = new Size(16, 16) };
        var paneInfo = new ToolStripMenuItem("当前窗格") { Enabled = false, AutoSize = true, Padding = new Padding(0, 10, 0, 10) }; menu.Items.Add(paneInfo);
        var copyLink = MakeTabMenuItem("复制链接", "\uE71B", delegate { CopyWebPaneLink(item); });
        menu.Items.Add(copyLink);
        menu.Items.Add(MakeTabMenuItem("重命名", "\uE8AC", delegate { RenameWorkspace(item); }));
        var saveFavorite = MakeTabMenuItem("收藏标签页", "\uE734", delegate { SetWorkspaceFavorite(item, true); });
        var removeFavorite = MakeTabMenuItem("取消收藏", null, delegate { SetWorkspaceFavorite(item, false); });
        var openOnStartup = MakeTabMenuItem("启动时打开", null, delegate
        {
            var bookmark = FindWorkspaceBookmark(item);
            if (bookmark != null && bookmark.IsFavorite)
                SaveWorkspaceOptions(item, true, !bookmark.OpenOnStartup);
        });
        menu.Items.Add(saveFavorite);
        menu.Items.Add(removeFavorite);
        menu.Items.Add(openOnStartup);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MakeTabMenuItem("左右拆分当前窗格", null, delegate { SelectWorkspace(item); AddLauncher(null); }));
        menu.Items.Add(MakeTabMenuItem("上下拆分当前窗格", null, delegate { SelectWorkspace(item); AddLauncher(null, PaneSplitDirection.TopBottom); }));
        menu.Items.Add(MakeTabMenuItem("打开 PowerShell", null, delegate { SelectWorkspace(item); AddPowerShell(); }));
        menu.Items.Add(new ToolStripSeparator());
        var closeMenu = MakeTabMenuItem("关闭", null, null);
        closeMenu.DropDown.Renderer = menu.Renderer;
        closeMenu.DropDown.Font = menu.Font; closeMenu.DropDown.Padding = menu.Padding;
        var closePane = MakeTabMenuItem("关闭窗格", null, delegate { ClosePane(item); }); closeMenu.DropDownItems.Add(closePane);
        closeMenu.DropDownItems.Add(MakeTabMenuItem("关闭标签页", null, delegate { CloseWorkspace(item); }));
        var closeOthers = MakeTabMenuItem("关闭其他标签", null, delegate { CloseOtherWorkspaces(item); }); closeMenu.DropDownItems.Add(closeOthers);
        menu.Items.Add(closeMenu);
        menu.Items.Add(MakeTabMenuItem("关闭标签页", "\uE8BB", delegate { CloseWorkspace(item); }));
        menu.Disposed += delegate { foreach (ToolStripItem entry in menu.Items) if (entry.Image != null) entry.Image.Dispose(); };
        TrackMenu(menu);
        menu.Opening += delegate
        {
            var bookmark = FindWorkspaceBookmark(item);
            var saved = bookmark != null && bookmark.IsFavorite;
            saveFavorite.Text = saved ? "更新收藏" : "收藏标签页";
            removeFavorite.Visible = saved;
            openOnStartup.Enabled = saved;
            openOnStartup.Checked = saved && bookmark.OpenOnStartup;
            var browser = item.ActivePane as BrowserTile;
            copyLink.Visible = browser != null && browser.BrowserAlive;
            paneInfo.Text = browser != null ? (browser.BrowserKind == "chrome" ? "Chrome" : "Edge") + (browser.PrivateMode ? " · 隐私模式" : " · 普通模式") : item.ActivePane is TerminalTile ? ((TerminalTile)item.ActivePane).DisplayName + " 终端" : "待创建窗格";
            var activeLauncher = item.ActivePane as BrowserLauncherTile;
            closePane.Enabled = item.Panes.Count > 0 && (activeLauncher == null || !activeLauncher.Busy);
            closeOthers.Enabled = workspaces.Count > 1;
        };
        holder.ContextMenuStrip = menu; button.ContextMenuStrip = menu; close.ContextMenuStrip = menu; holder.Disposed += delegate { menu.Dispose(); };
        holder.MouseEnter += delegate { if (holder.Width < 70) close.Visible = true; };
        button.MouseEnter += delegate { if (holder.Width < 70) close.Visible = true; };
        EventHandler leave = delegate { if (holder.Width < 70 && item != selectedWorkspace && !holder.ClientRectangle.Contains(holder.PointToClient(Cursor.Position))) close.Visible = false; };
        holder.MouseLeave += leave; button.MouseLeave += leave; close.MouseLeave += leave;
        holder.Controls.Add(button); holder.Controls.Add(close); holder.Controls.SetChildIndex(button, 0);
        ConfigureTabDropTarget(holder); ConfigureTabDropTarget(button); ConfigureTabDropTarget(close);
        return holder;
    }

    private async void CopyWebPaneLink(Workspace workspace)
    {
        var browser = workspace.ActivePane as BrowserTile;
        if (browser == null || !browser.BrowserAlive) return;
        browser.ReleaseInputQueue();
        var url = await Task.Run(() => browser.GetCurrentPageUrl()).ConfigureAwait(false);
        try
        {
            BeginInvoke((Action)delegate
            {
                if (closing || IsDisposed || browser.IsDisposed) return;
                if (url == null)
                {
                    MessageBox.Show(this, "无法读取当前网页链接。", "DeskMeld", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                try { Clipboard.SetDataObject(url, true, 5, 40); }
                catch (ExternalException) { MessageBox.Show(this, "无法写入剪贴板，请重试。", "DeskMeld", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            });
        }
        catch (InvalidOperationException) { }
    }

    private void UpdateTabHolder(Control holder, Workspace item)
    {
        var button = holder.Controls.OfType<WorkspaceTabButton>().FirstOrDefault();
        if (button == null) return;
        var selected = item == selectedWorkspace;
        var changed = button.Text != item.Text || button.IconKind != item.TabIcon || button.ShowAttention != item.NeedsAttention || button.BackColor != (selected ? Color.FromArgb(12, 12, 12) : Color.FromArgb(32, 32, 32));
        button.Text = item.Text;
        button.AccessibleName = item.Text;
        button.IconKind = item.TabIcon;
        button.ShowAttention = item.NeedsAttention;
        button.BackColor = selected ? Color.FromArgb(12, 12, 12) : Color.FromArgb(32, 32, 32);
        var close = holder.Controls.OfType<Button>().FirstOrDefault(control => control.AccessibleName == "关闭标签页");
        if (close != null) close.BackColor = selected ? Color.FromArgb(12, 12, 12) : Color.FromArgb(32, 32, 32);
        tooltips.SetToolTip(button, WorkspaceTabTooltip(item));
        if (changed) button.Invalidate();
    }

    private bool WorkspaceCanMove(Workspace workspace)
    {
        return !workspaceDragActive && !closing && workspace != null && workspaces.Contains(workspace) && !workspace.IsDisposed;
    }

    private void BeginTabDrag(Workspace workspace)
    {
        if (!WorkspaceCanMove(workspace)) return;
        workspaceDragActive = true;
        tabDragCanceled = false;
        if (workspace != selectedWorkspace) SelectWorkspace(workspace);
        var data = new DataObject();
        data.SetData(DeskMeldRuntime.WorkspaceDragFormat, new WorkspaceDragData(this, workspace));
        runtime.PendingDrop = null;
        WorkspaceDropRequest pending = null;
        try
        {
            DoDragDrop(data, DragDropEffects.Move);
            pending = runtime.PendingDrop;
        }
        finally
        {
            runtime.ClearTabDropIndicators();
            workspaceDragActive = false;
        }
        if (pending != null)
        {
            runtime.CompleteWorkspaceDrop(pending);
        }
        else if (!tabDragCanceled && !PointInsideDeskMeldWindow(Cursor.Position))
        {
            runtime.MoveWorkspaceToNewWindow(this, workspace, Cursor.Position);
        }
    }

    private bool PointInsideDeskMeldWindow(Point screenPoint)
    {
        foreach (var window in runtime.Windows.ToArray())
        {
            if (window.IsDisposed || window.Disposing || !window.Visible) continue;
            var point = window.PointToClient(screenPoint);
            if (window.ClientRectangle.Contains(point)) return true;
        }
        return false;
    }

    internal MainForm CreateNewWindowForDrop(Point screenPoint)
    {
        var form = new MainForm(runtime, WindowLaunchMode.Secondary, false, startBrowser, browserLaunchTimeout, false);
        var desired = WindowState == FormWindowState.Normal ? Size : new Size(1180, 760);
        form.Size = desired;
        var screen = Screen.FromPoint(screenPoint);
        var area = screen.WorkingArea;
        var origin = new Point(screenPoint.X - 60, screenPoint.Y - 16);
        origin.X = Math.Max(area.Left, Math.Min(area.Right - form.Width, origin.X));
        origin.Y = Math.Max(area.Top, Math.Min(area.Bottom - form.Height, origin.Y));
        form.Location = origin;
        return form;
    }

    private void ConfigureTabDropTarget(Control control)
    {
        if (control == null || control.IsDisposed) return;
        control.AllowDrop = true;
        control.DragEnter += TabDragEnter;
        control.DragOver += TabDragOver;
        control.DragDrop += TabDragDrop;
    }

    private static WorkspaceDragData GetWorkspaceDragData(IDataObject data)
    {
        if (data == null || !data.GetDataPresent(DeskMeldRuntime.WorkspaceDragFormat)) return null;
        return data.GetData(DeskMeldRuntime.WorkspaceDragFormat) as WorkspaceDragData;
    }

    private bool CanAcceptWorkspaceDrop(DragEventArgs args)
    {
        var payload = GetWorkspaceDragData(args.Data);
        return payload != null && payload.Source != null && payload.Source.Runtime == runtime &&
            !payload.Source.IsDisposed && !payload.Source.Disposing && payload.Workspace != null &&
            payload.Source.WorkspaceIndex(payload.Workspace) >= 0 && WorkspaceCanMoveForDrop(payload.Workspace);
    }

    private bool WorkspaceCanMoveForDrop(Workspace workspace)
    {
        return workspace != null && !workspace.IsDisposed && !workspace.Disposing;
    }

    private void TabDragEnter(object sender, DragEventArgs args)
    {
        if (!CanAcceptWorkspaceDrop(args)) { args.Effect = DragDropEffects.None; return; }
        args.Effect = DragDropEffects.Move;
        ShowTabDropIndicator(DropIndexAt(Cursor.Position));
    }

    private void TabDragOver(object sender, DragEventArgs args)
    {
        if (!CanAcceptWorkspaceDrop(args)) { args.Effect = DragDropEffects.None; HideTabDropIndicator(); return; }
        args.Effect = DragDropEffects.Move;
        ShowTabDropIndicator(DropIndexAt(Cursor.Position));
    }

    private void TabDragDrop(object sender, DragEventArgs args)
    {
        if (!CanAcceptWorkspaceDrop(args)) { args.Effect = DragDropEffects.None; HideTabDropIndicator(); return; }
        var payload = GetWorkspaceDragData(args.Data);
        var index = DropIndexAt(Cursor.Position);
        runtime.PendingDrop = new WorkspaceDropRequest(payload.Source, this, payload.Workspace, index);
        args.Effect = DragDropEffects.Move;
        HideTabDropIndicator();
    }

    private int DropIndexAt(Point screenPoint)
    {
        var point = tabButtons.PointToClient(screenPoint);
        var index = 0;
        foreach (Control holder in tabButtons.Controls)
        {
            if (!(holder.Tag is Workspace)) continue;
            if (point.X < holder.Left + holder.Width / 2) return index;
            index++;
        }
        return index;
    }

    private void ShowTabDropIndicator(int index)
    {
        if (tabDropMarker == null || tabDropMarker.IsDisposed) return;
        index = Math.Max(0, Math.Min(workspaces.Count, index));
        var holders = tabButtons.Controls.Cast<Control>().Where(control => control.Tag is Workspace).ToArray();
        int screenX;
        if (holders.Length == 0) screenX = tabButtons.PointToScreen(new Point(8, 0)).X;
        else if (index < holders.Length) screenX = holders[index].PointToScreen(Point.Empty).X;
        else { var holder = holders[holders.Length - 1]; screenX = holder.PointToScreen(new Point(holder.Width, 0)).X; }
        var top = tabButtons.PointToScreen(Point.Empty);
        var local = headerTabsHost.PointToClient(new Point(screenX, top.Y + 1));
        tabDropMarker.SetBounds(local.X - 1, 1, 2, 30);
        tabDropMarker.Visible = true;
        tabDropMarker.BringToFront();
    }

    internal void HideTabDropIndicator()
    {
        if (tabDropMarker != null && !tabDropMarker.IsDisposed) tabDropMarker.Visible = false;
    }

    internal int WorkspaceIndex(Workspace workspace) { return workspaces.IndexOf(workspace); }
    internal bool ContainsLauncher(BrowserLauncherTile launcher) { return workspaces.Any(workspace => workspace.Launchers.Contains(launcher)); }
    internal bool ContainsPane(Control pane) { return workspaces.Any(workspace => workspace.Panes.Contains(pane)); }

    internal bool DetachWorkspaceForTransfer(Workspace workspace)
    {
        if (!WorkspaceCanMoveForDrop(workspace) || !workspaces.Contains(workspace)) return false;
        UnbindWorkspaceEvents(workspace);
        foreach (var tile in workspace.Tiles.ToArray()) tile.HideBrowser();
        var wasSelected = selectedWorkspace == workspace;
        workspaces.Remove(workspace);
        if (wasSelected) selectedWorkspace = null;
        deck.Controls.Remove(workspace);
        if (wasSelected && workspaces.Count > 0) SelectWorkspace(workspaces.Last());
        else RefreshTabButtons();
        return true;
    }

    internal void AttachWorkspaceFromTransfer(Workspace workspace, int index)
    {
        if (workspace == null || workspace.IsDisposed || workspace.Disposing || workspaces.Contains(workspace))
            throw new InvalidOperationException("Workspace cannot be attached.");
        index = Math.Max(0, Math.Min(workspaces.Count, index));
        workspaces.Insert(index, workspace);
        if (workspace.Parent != deck) deck.Controls.Add(workspace);
        BindWorkspaceEvents(workspace);
        SelectWorkspace(workspace);
    }

    internal void MoveWorkspaceInTabStrip(Workspace workspace, int index)
    {
        var previous = workspaces.IndexOf(workspace);
        if (previous < 0 || !WorkspaceCanMoveForDrop(workspace)) return;
        index = Math.Max(0, Math.Min(workspaces.Count, index));
        if (index > previous) index--;
        if (index == previous) { RefreshTabButtons(); return; }
        workspaces.RemoveAt(previous);
        workspaces.Insert(index, workspace);
        if (selectedWorkspace == workspace) RefreshTabButtons(); else SelectWorkspace(workspace);
    }

    internal void CloseIfEmpty()
    {
        if (!closing && !IsDisposed && !Disposing && workspaces.Count == 0) Close();
    }

    private void BindWorkspaceEvents(Workspace workspace)
    {
        foreach (var launcher in workspace.Launchers)
        {
            launcher.Submit -= LauncherSubmitted;
            launcher.Cancel -= CancelLauncher;
            launcher.SshSelected -= SshSessionSelected;
            launcher.ModeChanged -= LauncherModeChanged;
            launcher.Submit += LauncherSubmitted;
            launcher.Cancel += CancelLauncher;
            launcher.SshSelected += SshSessionSelected;
            launcher.ModeChanged += LauncherModeChanged;
        }
        foreach (var terminal in workspace.Panes.OfType<TerminalTile>()) AttachTerminalAttention(terminal);
    }

    private void UnbindWorkspaceEvents(Workspace workspace)
    {
        foreach (var launcher in workspace.Launchers)
        {
            launcher.Submit -= LauncherSubmitted;
            launcher.Cancel -= CancelLauncher;
            launcher.SshSelected -= SshSessionSelected;
        }
        foreach (var terminal in workspace.Panes.OfType<TerminalTile>()) DetachTerminalAttention(terminal);
    }

    private static ToolStripMenuItem MakeTabMenuItem(string text, string glyph, EventHandler action)
    {
        var entry = new ToolStripMenuItem(text) { AutoSize = true, Padding = new Padding(0, 10, 0, 10) };
        if (action != null) entry.Click += action;
        if (glyph != null)
        {
            var icon = new Bitmap(16, 16);
            using (var source = CreateIconBitmap(glyph, 16)) using (var graphics = Graphics.FromImage(icon)) graphics.DrawImageUnscaled(source, 0, 0);
            entry.Image = icon;
        }
        return entry;
    }
    private static ToolStripMenuItem SubMenuItem(string text, EventHandler action)
    {
        var entry = new ToolStripMenuItem(text) { AutoSize = true, Padding = new Padding(0, 8, 0, 8) };
        if (action != null) entry.Click += action;
        return entry;
    }

    private static string WorkspaceTabTooltip(Workspace workspace)
    {
        var text = workspace.Text + "\n" + String.Join("\n", workspace.Panes.Select(pane => pane is BrowserTile
            ? (((BrowserTile)pane).PrivateMode ? "隐私网页：" : "网页：") + ((BrowserTile)pane).Url
            : pane is TerminalTile ? ((TerminalTile)pane).DisplayName + "：" + ((TerminalTile)pane).WorkingDirectory
            : "待创建窗格"));
        if (workspace.NeedsAttention && !String.IsNullOrWhiteSpace(workspace.AttentionMessage)) text += "\n终端消息：" + workspace.AttentionMessage;
        return text;
    }

    private WorkspaceTabButton FindWorkspaceTabButton(Workspace workspace)
    {
        foreach (Control holder in tabButtons.Controls)
        {
            if (holder.Tag != workspace) continue;
            return holder.Controls.OfType<WorkspaceTabButton>().FirstOrDefault();
        }
        return null;
    }

    private void UpdateWorkspaceAutoTitle(Workspace workspace)
    {
        if (workspace == null || workspace.IsDisposed || workspace.TitleLocked) return;
        var pane = workspace.ActivePane;
        var browser = pane as BrowserTile;
        if (browser != null && browser.BrowserAlive)
        {
            SetWorkspaceIcon(workspace, BrowserIcon(browser.BrowserKind, browser.PrivateMode));
            var title = CleanBrowserTitle(WindowTitle(browser.NativeHandle));
            if (!String.IsNullOrWhiteSpace(title) && !title.StartsWith("DeskMeld-", StringComparison.Ordinal))
                SetWorkspaceDisplayTitle(workspace, title);
            return;
        }
        var terminal = pane as TerminalTile;
        if (terminal != null && !String.IsNullOrWhiteSpace(terminal.TabTitle))
        {
            SetWorkspaceIcon(workspace, terminal.TabIconKind);
            SetWorkspaceDisplayTitle(workspace, terminal.TabTitle);
            return;
        }
        var launcher = pane as BrowserLauncherTile;
        if (launcher != null)
            SetWorkspaceIcon(workspace, launcher.BrowserKind == WslShell.Kind ? WorkspaceTabIcon.Wsl : launcher.IsPowerShell ? (Program.IsAdministrator() ? WorkspaceTabIcon.PowerShellAdmin : WorkspaceTabIcon.PowerShell) : BrowserIcon(launcher.BrowserKind, launcher.PrivateMode));
    }

    // The tab icon follows the privacy toggle before the page is opened.
    private void LauncherModeChanged(BrowserLauncherTile launcher)
    {
        if (closing || launcher == null || launcher.IsDisposed) return;
        var workspace = workspaces.FirstOrDefault(item => item.Panes.Contains(launcher));
        if (workspace != null) UpdateWorkspaceAutoTitle(workspace);
    }

    // Private browser windows keep the browser logo and add a padlock badge.
    private static WorkspaceTabIcon BrowserIcon(string browserKind, bool privateMode)
    {
        if (browserKind == "chrome") return privateMode ? WorkspaceTabIcon.ChromePrivate : WorkspaceTabIcon.Chrome;
        return privateMode ? WorkspaceTabIcon.EdgePrivate : WorkspaceTabIcon.Edge;
    }

    private static string CleanBrowserTitle(string title)
    {
        if (String.IsNullOrWhiteSpace(title)) return "";
        foreach (var suffix in new[] { " - Microsoft Edge", " - Google Chrome", " - Chromium" })
            if (title.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return title.Substring(0, title.Length - suffix.Length).Trim();
        return title.Trim();
    }

    private void SetWorkspaceIcon(Workspace workspace, WorkspaceTabIcon icon)
    {
        if (workspace == null || workspace.IsDisposed || workspace.TabIcon == icon) return;
        workspace.TabIcon = icon;
        var button = FindWorkspaceTabButton(workspace);
        if (button == null) return;
        button.IconKind = icon;
        button.Invalidate();
    }

    private void SetWorkspaceDisplayTitle(Workspace workspace, string title)
    {
        if (workspace == null || workspace.IsDisposed || String.IsNullOrWhiteSpace(title) || workspace.Text == title) return;
        workspace.Text = title;
        var button = FindWorkspaceTabButton(workspace);
        if (button == null) return;
        button.Text = title;
        button.AccessibleName = title;
        tooltips.SetToolTip(button, WorkspaceTabTooltip(workspace));
    }

    private void UpdateBrowserWorkspaceTitle(IntPtr window)
    {
        foreach (var workspace in workspaces.ToArray())
        {
            if (workspace.IsDisposed) continue;
            var browser = workspace.ActivePane as BrowserTile;
            if (browser == null || browser.NativeHandle != window) continue;
            UpdateWorkspaceAutoTitle(workspace);
            return;
        }
    }

    private void UpdateWorkspaceAttention(Workspace workspace)
    {
        var button = FindWorkspaceTabButton(workspace);
        if (button == null) return;
        button.ShowAttention = workspace.NeedsAttention;
        button.Invalidate();
        tooltips.SetToolTip(button, WorkspaceTabTooltip(workspace));
    }

    private void ClearWorkspaceAttention(Workspace workspace)
    {
        if (!workspace.NeedsAttention) return;
        workspace.NeedsAttention = false; workspace.AttentionMessage = null;
        UpdateWorkspaceAttention(workspace);
    }
    private void CloseWorkspace(Workspace workspace)
    {
        if (closing || !workspaces.Contains(workspace)) return;
        if (workspaces.Count > 1) WithWindowRedraw(delegate { CloseWorkspaceCore(workspace); });
        else CloseWorkspaceCore(workspace);
    }
    private void CloseWorkspaceCore(Workspace workspace)
    {
        startupPending.Remove(workspace);
        var wasSelected = selectedWorkspace == workspace;
        workspaces.Remove(workspace);
        if (wasSelected) selectedWorkspace = null;
        // Stop forwarding output before removing ElementHost from its visual tree.
        foreach (var terminal in workspace.Panes.OfType<TerminalTile>().ToArray()) terminal.Shutdown();
        foreach (var tile in workspace.Tiles.ToArray()) tile.HideBrowser();
        foreach (var tile in workspace.Tiles.ToArray()) tile.CloseBrowser();
        deck.Controls.Remove(workspace); workspace.Dispose();
        if (workspaces.Count == 0) { Close(); return; }
        if (wasSelected) SelectWorkspace(workspaces.Last()); else RefreshTabButtons();
    }
    private void CloseOtherWorkspaces(Workspace workspace)
    {
        if (!workspaces.Contains(workspace)) return;
        SelectWorkspace(workspace);
        foreach (var other in workspaces.Where(item => item != workspace).ToArray()) CloseWorkspace(other);
    }
    private void TrackMenu(ToolStripDropDown menu)
    {
        menu.Opening += delegate { openMenus.Add(menu); };
        menu.Closed += delegate { openMenus.Remove(menu); };
        menu.Disposed += delegate { openMenus.Remove(menu); };
    }
    private static bool MenuContainsPoint(ToolStripDropDown menu, Point screenPoint)
    {
        if (menu.IsDisposed) return false;
        if (menu.Visible && menu.Bounds.Contains(screenPoint)) return true;
        foreach (ToolStripItem item in menu.Items)
        {
            var entry = item as ToolStripMenuItem;
            if (entry != null && entry.DropDown.Visible && MenuContainsPoint(entry.DropDown, screenPoint)) return true;
        }
        return false;
    }
    private void CloseOutsideOverlays(Point screenPoint)
    {
        foreach (var menu in openMenus.ToArray()) if (!menu.IsDisposed && !MenuContainsPoint(menu, screenPoint)) menu.Close(ToolStripDropDownCloseReason.AppClicked);
        if (activeCommandPalette != null && !activeCommandPalette.IsDisposed && activeCommandPalette.IsHandleCreated)
        {
            NativeMethods.NativeRect bounds;
            if (NativeMethods.GetWindowRect(activeCommandPalette.Handle, out bounds) && (screenPoint.X < bounds.Left || screenPoint.X >= bounds.Right || screenPoint.Y < bounds.Top || screenPoint.Y >= bounds.Bottom))
            {
                try { activeCommandPalette.BeginInvoke((Action)activeCommandPalette.CloseFromOutside); } catch { }
            }
        }
    }
    private void AddLauncher(string presetUrl) { AddLauncher(presetUrl, PaneSplitDirection.LeftRight); }
    private void AddLauncher(string presetUrl, PaneSplitDirection direction)
    {
        NoteUserActivity();
        var workspace = CurrentWorkspace(); if (workspace == null) return;
        AddWorkspaceLauncher(workspace, "msedge", presetUrl, direction, false);
    }
    private BrowserLauncherTile AddWorkspaceLauncher(Workspace workspace, string browserKind, string presetUrl, PaneSplitDirection direction = PaneSplitDirection.LeftRight, bool privateMode = false, bool startupLoading = false, string savedWslDistribution = null)
    {
        var launcher = new BrowserLauncherTile(wslDistributions) { SavedWslDistribution = savedWslDistribution }; launcher.Submit += LauncherSubmitted; launcher.Cancel += CancelLauncher; launcher.SshSelected += SshSessionSelected; launcher.ModeChanged += LauncherModeChanged;
        launcher.SetBrowser(browserKind); launcher.SetPrivateMode(privateMode);
        if (!String.IsNullOrWhiteSpace(presetUrl)) launcher.SetUrl(presetUrl);
        // Establish the loading-only state before attaching the control to a visible pane.
        if (startupLoading) launcher.SetStartupLoading("正在恢复 " + (browserKind == WslShell.Kind ? "WSL" : launcher.IsTerminal ? "PowerShell" : "网页") + "…");
        // Add the pane hidden so the work area never paints its default size
        // before the split layout assigns the real bounds.
        launcher.Visible = false;
        workspace.Launchers.Add(launcher); workspace.AddPane(launcher, direction);
        launcher.Visible = true;
        UpdateWorkspaceAutoTitle(workspace);
        if (!startupLoading && String.IsNullOrWhiteSpace(presetUrl)) launcher.FocusBrowser();
        return launcher;
    }
    private async void LauncherSubmitted(BrowserLauncherTile launcher, string processName, string url)
    {
        var owner = runtime.WindowForLauncher(launcher);
        if (owner != null) await owner.LaunchAsync(launcher, processName, url);
    }
    private async Task LaunchAsync(BrowserLauncherTile launcher, string processName, string url)
    {
        var workspace = runtime.WindowForLauncher(launcher) == this
            ? workspaces.FirstOrDefault(item => item.Launchers.Contains(launcher))
            : null;
        if (workspace == null || (launcher.Busy && !launcher.IsStartupLoading)) return;
        if (!launcher.IsStartupLoading) NoteUserActivity();
        if (processName == WslShell.Kind)
        {
            OpenWslPane(workspace, launcher, url);
            return;
        }
        if (processName == "powershell")
        {
            var directory = String.IsNullOrWhiteSpace(url) ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : Environment.ExpandEnvironmentVariables(url);
            if (!Directory.Exists(directory)) { launcher.SetError("工作目录不存在。"); return; }
            launcher.SetBusy("正在启动 PowerShell…");
            try { ReplaceWithTerminal(workspace, launcher, CreateTerminalTile(directory)); }
            catch (Exception error) { if (!launcher.IsDisposed) launcher.SetError("终端启动失败：" + error.Message); }
            return;
        }
        Uri parsed; if (!Uri.TryCreate(url, UriKind.Absolute, out parsed) || (parsed.Scheme != "http" && parsed.Scheme != "https")) { launcher.SetError("请输入有效的 http 或 https 地址。"); return; }
        launcher.SetBusy("正在启动 " + parsed.Host + "...");
        await launchLock.WaitAsync();
        Func<bool> canceled = () => launcher.IsDisposed || workspace.IsDisposed || !workspace.Launchers.Contains(launcher) || runtime.WindowForWorkspace(workspace) == null;
        try
        {
            if (!canceled()) await MountBrowserInPane(workspace, launcher, processName, parsed, canceled);
        }
        catch (Exception error)
        {
            Trace.WriteLine(error);
            if (!canceled()) launcher.SetError("无法将浏览器挂载到窗格，请重试。");
        }
        finally { launchLock.Release(); }
    }

    private async void SshSessionSelected(BrowserLauncherTile launcher, FloeSshSession session)
    {
        var owner = runtime.WindowForLauncher(launcher);
        var workspace = owner == null ? null : owner.workspaces.FirstOrDefault(item => item.Launchers.Contains(launcher));
        if (owner == null || workspace == null || session == null || (launcher.Busy && !launcher.IsStartupLoading)) return;
        launcher.SetBusy("正在准备 Floe 会话…");
        FloeSshLaunch launch = null;
        TerminalTile terminal = null;
        try
        {
            var directory = launcher.FloeDataDirectory;
            launch = await Task.Run(() => FloeSshLauncher.Prepare(directory, session));
            owner = runtime.WindowForWorkspace(workspace);
            if (owner == null || workspace.IsDisposed || launcher.IsDisposed || !workspace.Launchers.Contains(launcher))
            {
                launch.Dispose();
                return;
            }
            terminal = owner.CreateTerminalTile(launch.WorkingDirectory, launch.Command, "powershell", null, launch);
            terminal.AccessibleName = String.IsNullOrWhiteSpace(session.Name) ? session.Endpoint : session.Name;
            terminal.TabTitle = terminal.AccessibleName;
            terminal.TabIconKind = WorkspaceTabIcon.Floe;
            if (workspace.Panes.Count == 1) workspace.Text = terminal.AccessibleName;
            owner.ReplaceWithTerminal(workspace, launcher, terminal);
        }
        catch (Exception error)
        {
            if (terminal != null) terminal.Dispose();
            else if (launch != null) launch.Dispose();
            if (!launcher.IsDisposed) launcher.SetError("Floe 会话启动失败：" + error.Message);
        }
    }

    private void OpenWslPane(Workspace workspace, BrowserLauncherTile launcher, string path)
    {
        var directory = String.IsNullOrWhiteSpace(path) ? WslShell.Home : path;
        var distribution = launcher.IsStartupLoading ? launcher.SavedWslDistribution : launcher.WslDistribution;
        string command;
        try { command = WslShell.BuildCommand(distribution, directory); }
        catch (ArgumentException error) { launcher.SetError(error.Message); return; }

        launcher.SetBusy("正在启动 WSL…");
        var synchronization = System.Threading.SynchronizationContext.Current;
        Action<Task<string[]>> complete = task =>
        {
            var owner = runtime.WindowForWorkspace(workspace);
            if (owner == null || workspace.IsDisposed || !workspace.Launchers.Contains(launcher)) return;
            try
            {
                var installed = task.GetAwaiter().GetResult();
                if (!String.IsNullOrEmpty(distribution) && !installed.Contains(distribution, StringComparer.OrdinalIgnoreCase))
                    throw new InvalidOperationException("未找到发行版 " + distribution + "。请选择已安装的发行版。");
                owner.ReplaceWithTerminal(workspace, launcher, owner.CreateTerminalTile(directory, command, WslShell.Kind, distribution));
            }
            catch (Exception error) { if (!launcher.IsDisposed) launcher.SetError("终端启动失败：" + error.Message); }
        };
        wslDistributions.ContinueWith(task =>
        {
            if (synchronization != null) synchronization.Post(state => complete(task), null);
            else
            {
                var owner = runtime.ActiveWindow;
                if (owner != null && !owner.IsDisposed && !owner.Disposing) owner.BeginInvoke((Action)(() => complete(task)));
            }
        }, TaskScheduler.Default);
    }

    private void ReplaceWithTerminal(Workspace workspace, BrowserLauncherTile launcher, TerminalTile terminal)
    {
        workspace.ReplacePane(launcher, terminal);
        workspace.Launchers.Remove(launcher);
        launcher.Dispose();
        var owner = runtime.WindowForWorkspace(workspace);
        if (owner != null)
        {
            owner.UpdateWorkspaceAutoTitle(workspace);
            if (workspace == owner.selectedWorkspace) terminal.FocusTerminal();
        }
        if (owner != null) owner.RefreshTabButtons();
    }

    private TerminalTile CreateTerminalTile(string workingDirectory, string command = null, string kind = "powershell", string wslDistribution = null, IDisposable lifetime = null)
    {
        var terminal = new TerminalTile(workingDirectory, command, kind, wslDistribution, lifetime);
        AttachTerminalAttention(terminal);
        return terminal;
    }

    private void AttachTerminalAttention(TerminalTile terminal)
    {
        if (terminal == null || terminal.IsDisposed || terminalAttentionHandlers.ContainsKey(terminal)) return;
        Action<TerminalNotification> handler = notification => TerminalAttention(terminal, notification);
        terminalAttentionHandlers[terminal] = handler;
        terminal.Attention += handler;
        terminal.Disposed += delegate { terminalAttentionHandlers.Remove(terminal); };
    }

    private void DetachTerminalAttention(TerminalTile terminal)
    {
        Action<TerminalNotification> handler;
        if (terminal == null || !terminalAttentionHandlers.TryGetValue(terminal, out handler)) return;
        terminal.Attention -= handler;
        terminalAttentionHandlers.Remove(terminal);
    }

    private void TerminalAttention(TerminalTile terminal, TerminalNotification notification)
    {
        if (closing || IsDisposed || terminal.IsDisposed) return;
        var workspace = workspaces.FirstOrDefault(item => item.Panes.Contains(terminal));
        if (workspace == null) return;
        workspace.NeedsAttention = true;
        workspace.AttentionMessage = String.IsNullOrWhiteSpace(notification.Message) ? "终端收到新消息" : notification.Message;
        UpdateWorkspaceAttention(workspace);
        var now = Environment.TickCount;
        if (lastTerminalAttentionWorkspace != workspace || unchecked(now - lastTerminalAttentionTick) > 350)
        {
            lastTerminalAttentionWorkspace = workspace;
            lastTerminalAttentionTick = now;
            try { System.Media.SystemSounds.Asterisk.Play(); } catch { }
        }
    }

    private async Task MountBrowserInPane(Workspace workspace, BrowserLauncherTile launcher, string processName, Uri url, Func<bool> canceled)
    {
        var page = new BrowserLaunchPage(url.AbsoluteUri);
        var ownsPage = true;
        try
        {
            pendingBrowserWindows.Add(page, processName);
            startBrowser(processName, BrowserLaunch.BuildArguments(processName, page.Address, launcher.PrivateMode));
            var handle = IntPtr.Zero;
            var started = Stopwatch.StartNew();
            while (handle == IntPtr.Zero && !canceled() && started.ElapsedMilliseconds < browserLaunchTimeout)
            {
                handle = FindLaunchWindow(processName, page);
                if (handle == IntPtr.Zero) await Task.Delay(40);
            }
            if (handle == IntPtr.Zero || canceled())
            {
                ownsPage = false;
                CloseAbandonedBrowser(processName, page, handle);
                if (!canceled()) launcher.SetError("浏览器启动超时，请重试。");
                return;
            }

            HideUnattachedBrowser(handle);
            pendingBrowserWindows.Remove(page);
            var tile = new BrowserTile(handle, processName, url.AbsoluteUri, launcher.PrivateMode)
            {
                AccessibleName = (launcher.PrivateMode ? "隐私网页：" : "网页：") + url.Host,
                Bounds = launcher.Bounds,
                Visible = false
            };
            try
            {
                workspace.Canvas.Controls.Add(tile);
                if (!tile.MountBrowser()) throw new InvalidOperationException("Chromium window could not be reparented.");
                page.AllowNavigation();
                if (canceled()) return;

                workspace.ReplacePane(launcher, tile);
                workspace.Tiles.Add(tile);
                workspace.Launchers.Remove(launcher);
                // A hidden Chromium window may take longer to load the local
                // signal. Keep it available until this pane is disposed.
                tile.Disposed += delegate { page.Dispose(); };
                ownsPage = false;
                launcher.Dispose();
                tile.Visible = true;
                var owner = runtime.WindowForWorkspace(workspace);
                if (owner != null && workspace == owner.selectedWorkspace) tile.ShowBrowser();
                workspace.ActivePane = tile;
                if (owner != null) owner.UpdateWorkspaceAutoTitle(workspace);
                if (!tile.PrivateMode) AddFavorite(url.Host, url.AbsoluteUri);
            }
            finally
            {
                if (ownsPage) { tile.CloseBrowser(); tile.Dispose(); }
            }
        }
        finally
        {
            if (ownsPage)
            {
                pendingBrowserWindows.Remove(page);
                page.Dispose();
            }
        }
    }

    private async void CloseAbandonedBrowser(string processName, BrowserLaunchPage page, IntPtr handle)
    {
        using (page)
        {
            try
            {
                var elapsed = Stopwatch.StartNew();
                while (handle == IntPtr.Zero && runtime.WindowCount > 0 && elapsed.ElapsedMilliseconds < 120000)
                {
                    handle = FindLaunchWindow(processName, page);
                    if (handle == IntPtr.Zero) await Task.Delay(150);
                }
                if (handle == IntPtr.Zero) return;
                HideUnattachedBrowser(handle);
                NativeMethods.PostMessage(handle, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            }
            catch (Exception error) { Trace.WriteLine(error); }
            finally { pendingBrowserWindows.Remove(page); }
        }
    }

    private static void HideUnattachedBrowser(IntPtr handle)
    {
        NativeMethods.CloakWindow(handle, true);
        NativeMethods.ShowWindow(handle, NativeMethods.SW_HIDE);
    }

    internal static void StartBrowser(string processName, string arguments)
    {
        using (Process.Start(new ProcessStartInfo
        {
            FileName = BrowserPath(processName), Arguments = arguments,
            UseShellExecute = true
        })) { }
    }

    private static string WindowTitle(IntPtr window)
    {
        var text = new StringBuilder(192);
        NativeMethods.GetWindowText(window, text, text.Capacity);
        return text.ToString();
    }

    private static bool IsBrowserLaunchWindow(IntPtr window, string processName)
    {
        if (NativeMethods.GetAncestor(window, 2) != window) return false;
        var windowClass = new StringBuilder(128);
        NativeMethods.GetClassName(window, windowClass, windowClass.Capacity);
        if (!windowClass.ToString().StartsWith("Chrome_WidgetWin_", StringComparison.Ordinal)) return false;
        uint pid;
        if (NativeMethods.GetWindowThreadProcessId(window, out pid) == 0) return false;
        try
        {
            using (var process = Process.GetProcessById((int)pid))
                return process.ProcessName.Equals(processName, StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    private static IntPtr FindLaunchWindow(string processName, BrowserLaunchPage page)
    {
        var found = IntPtr.Zero;
        NativeMethods.EnumWindows(delegate(IntPtr window, IntPtr state)
        {
            if (!page.MatchesWindowTitle(WindowTitle(window)) || !IsBrowserLaunchWindow(window, processName)) return true;
            found = window;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    internal void HandleBrowserWindowEvent(IntPtr hook, uint eventId, IntPtr window, int objectId, int childId, uint thread, uint time)
    {
        if (closing || IsDisposed || Disposing) return;
        if ((eventId == 0x8002 || eventId == 0x800C) && objectId == 0 && childId == 0)
        {
            if (pendingBrowserWindows.Count != 0)
            {
                var title = WindowTitle(window);
                foreach (var pending in pendingBrowserWindows)
                {
                    if (!pending.Key.MatchesWindowTitle(title) || !IsBrowserLaunchWindow(window, pending.Value)) continue;
                    NativeMethods.CloakWindow(window, true);
                    return;
                }
            }
            if (eventId == 0x8002) RestoreDesktopBrowserBounds(window);
            UpdateBrowserWorkspaceTitle(window);
            return;
        }
        if (eventId == 0x8005)
        {
            if (broadcasting) return;
            foreach (var workspace in workspaces.ToArray())
            {
                if (workspace.IsDisposed || workspace.Disposing) continue;
                var pane = workspace.Tiles.ToArray().FirstOrDefault(item => item.OwnsFocus(window));
                if (pane != null && pane.HasInputFocus()) { workspace.ActivePane = pane; return; }
            }
            return;
        }
    }

    private void RestoreDesktopBrowserBounds(IntPtr window)
    {
        if (!NativeMethods.IsWindowVisible(window) || NativeMethods.GetAncestor(window, 2) != window ||
            NativeMethods.GetWindow(window, 4) != IntPtr.Zero) return; // GW_OWNER
        uint process;
        if (NativeMethods.GetWindowThreadProcessId(window, out process) == 0) return;
        var tile = workspaces.SelectMany(workspace => workspace.Tiles)
            .FirstOrDefault(item => item.ProcessId == process && item.BrowserMounted);
        if (tile == null || pendingBrowserWindows.ContainsValue(tile.BrowserKind)) return;

        var windowClass = new StringBuilder(32);
        NativeMethods.GetClassName(window, windowClass, windowClass.Capacity);
        if (windowClass.ToString() != "Chrome_WidgetWin_1") return;
        var style = NativeMethods.GetStyle(window).ToInt64();
        const long resizable = NativeMethods.WS_THICKFRAME | NativeMethods.WS_MAXIMIZEBOX;
        if ((style & resizable) != resizable || (style & (NativeMethods.WS_CHILD | NativeMethods.WS_MINIMIZE | NativeMethods.WS_MAXIMIZE)) != 0 ||
            (NativeMethods.GetExtendedStyle(window).ToInt64() & (NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE)) != 0) return;

        NativeMethods.NativeRect rect;
        if (!NativeMethods.GetWindowRect(window, out rect)) return;
        var bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        var area = Screen.FromRectangle(bounds).WorkingArea;
        var visible = Rectangle.Intersect(area, bounds);
        var tiny = bounds.Width < Math.Min(280, area.Width / 2) && bounds.Height < Math.Min(200, area.Height / 2);
        // Chromium can restore a saved desktop window with only a narrow strip on screen.
        if (!tiny && visible.Width >= Math.Min(bounds.Width, area.Width) / 3 &&
            visible.Height >= Math.Min(bounds.Height, area.Height) / 3) return;

        var width = Math.Min(area.Width, tiny ? 1000 : bounds.Width);
        var height = Math.Min(area.Height, tiny ? 700 : bounds.Height);
        var left = tiny ? area.Left + (area.Width - width) / 2 : Math.Max(area.Left, Math.Min(bounds.Left, area.Right - width));
        var top = tiny ? area.Top + (area.Height - height) / 2 : Math.Max(area.Top, Math.Min(bounds.Top, area.Bottom - height));
        NativeMethods.SetWindowPos(window, IntPtr.Zero, left, top, width, height, NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOZORDER);
    }
    private void RemoveTile(BrowserTile tile)
    {
        var workspace = workspaces.FirstOrDefault(item => item.Tiles.Contains(tile)); if (workspace == null) return; tile.CloseBrowser(); workspace.Tiles.Remove(tile); workspace.RemovePane(tile); tile.Dispose(); if (workspace.Panes.Count == 0 && workspace == selectedWorkspace) AddLauncher(null);
    }
    private void RemoveClosedBrowsers()
    {
        foreach (var workspace in workspaces.ToArray())
        {
            foreach (var tile in workspace.Tiles.Where(item => !item.BrowserAlive).ToArray())
            {
                workspace.Tiles.Remove(tile); workspace.RemovePane(tile); tile.Dispose();
            }
            if (!workspace.IsDisposed) UpdateWorkspaceAutoTitle(workspace);
            if (!closing && !workspace.IsDisposed && workspace.Panes.Count == 0) AddWorkspaceLauncher(workspace, "msedge", null);
        }
    }
    private static string BrowserPath(string processName)
    {
        if (processName == "chrome") { var chromePaths = new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google", "Chrome", "Application", "chrome.exe"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Google", "Chrome", "Application", "chrome.exe") }; return chromePaths.FirstOrDefault(File.Exists) ?? "chrome.exe"; }
        var edgePaths = new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "Edge", "Application", "msedge.exe"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft", "Edge", "Application", "msedge.exe") }; return edgePaths.FirstOrDefault(File.Exists) ?? "msedge.exe";
    }
    private void LoadFavorites()
    {
        if (runtime.FavoritesLoaded) return;
        runtime.FavoritesLoaded = true;
        favoriteItems.Clear();
        favoriteItems.Add(new FavoriteItem { Name = "搜索", Url = "https://www.bing.com/" }); favoriteItems.Add(new FavoriteItem { Name = "GitHub", Url = "https://github.com/" }); favoriteItems.Add(new FavoriteItem { Name = "Microsoft Learn", Url = "https://learn.microsoft.com/" });
        try { if (!File.Exists(favoritesFile)) return; foreach (var line in File.ReadAllLines(favoritesFile)) { var split = line.IndexOf('|'); if (split > 0) AddFavoriteMemory(line.Substring(0, split), line.Substring(split + 1)); } } catch { }
    }
    private void RenameWorkspace(Workspace workspace)
    {
        if (!workspaces.Contains(workspace)) return;
        using (var dialog = new Form { Text = "重命名标签页", ClientSize = new Size(360, 104), StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false })
        {
            var input = new TextBox { Text = workspace.Text, MaxLength = 80, Bounds = new Rectangle(16, 16, 328, 24) };
            var accept = new Button { Text = "确定", Bounds = new Rectangle(184, 60, 76, 28), DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "取消", Bounds = new Rectangle(268, 60, 76, 28), DialogResult = DialogResult.Cancel };
            dialog.Controls.Add(input); dialog.Controls.Add(accept); dialog.Controls.Add(cancel); dialog.AcceptButton = accept; dialog.CancelButton = cancel;
            dialog.Shown += delegate { input.Focus(); input.SelectAll(); };
            if (dialog.ShowDialog(this) == DialogResult.OK) SetWorkspaceName(workspace, input.Text);
        }
    }
    private void SetWorkspaceName(Workspace workspace, string name)
    {
        if (!workspaces.Contains(workspace) || String.IsNullOrWhiteSpace(name)) return;
        workspace.Text = name.Trim(); workspace.TitleLocked = true; RefreshTabButtons();
    }
    private void LoadWorkspaceFavorites()
    {
        if (runtime.WorkspaceFavoritesLoaded) return;
        runtime.WorkspaceFavoritesLoaded = true;
        workspaceFavorites.Clear();
        if (!File.Exists(workspaceFavoritesFile)) return;
        try
        {
            var serializer = new XmlSerializer(typeof(List<WorkspaceBookmark>));
            using (var stream = File.OpenRead(workspaceFavoritesFile))
            {
                var bookmarks = (List<WorkspaceBookmark>)serializer.Deserialize(stream);
                if (bookmarks == null) return;
                foreach (var bookmark in bookmarks.Where(item => item != null && !String.IsNullOrWhiteSpace(item.Name) && item.Panes != null))
                {
                    if (String.IsNullOrWhiteSpace(bookmark.Id)) bookmark.Id = Guid.NewGuid().ToString("N");
                    if (!bookmark.IsFavorite) continue;
                    workspaceFavorites.Add(bookmark);
                }
            }
        }
        catch (Exception error) { MessageBox.Show("无法读取标签页收藏：" + error.Message, "DeskMeld", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
    private WorkspaceBookmark FindWorkspaceBookmark(Workspace workspace)
    {
        return workspace.FavoriteId == null ? null : workspaceFavorites.Find(item => item.Id == workspace.FavoriteId);
    }

    private void SetWorkspaceFavorite(Workspace workspace, bool isFavorite)
    {
        var bookmark = FindWorkspaceBookmark(workspace);
        SaveWorkspaceOptions(workspace, isFavorite, isFavorite && bookmark != null && bookmark.OpenOnStartup);
    }

    private void SaveWorkspaceOptions(Workspace workspace, bool isFavorite, bool openOnStartup)
    {
        if (!workspaces.Contains(workspace)) return;
        var previous = FindWorkspaceBookmark(workspace);
        var updated = new List<WorkspaceBookmark>(workspaceFavorites);
        if (!isFavorite && !openOnStartup)
        {
            if (previous == null || !updated.Remove(previous) || !PersistWorkspaceFavorites(updated)) return;
            foreach (var openWorkspace in workspaces.Where(item => item.FavoriteId == previous.Id))
                openWorkspace.FavoriteId = null;
            return;
        }
        var bookmark = new WorkspaceBookmark
        {
            Id = previous == null ? Guid.NewGuid().ToString("N") : previous.Id,
            Name = workspace.Text,
            IsFavorite = isFavorite,
            OpenOnStartup = openOnStartup
        };
        if (previous != null && ((previous.IsFavorite && !isFavorite) || (previous.OpenOnStartup && !openOnStartup)))
        {
            bookmark.Name = previous.Name;
            bookmark.Panes = previous.Panes;
            bookmark.Layout = previous.Layout;
        }
        else if (!CaptureWorkspaceLayout(workspace, bookmark)) return;

        if (previous != null) updated[updated.IndexOf(previous)] = bookmark;
        else updated.Add(bookmark);
        if (PersistWorkspaceFavorites(updated)) workspace.FavoriteId = bookmark.Id;
    }

    private bool CaptureWorkspaceLayout(Workspace workspace, WorkspaceBookmark bookmark) { return CaptureWorkspaceLayout(workspace, bookmark, true); }

    private bool CaptureWorkspaceLayout(Workspace workspace, WorkspaceBookmark bookmark, bool showError)
    {
        foreach (var pane in workspace.Panes)
        {
            var browserPane = pane as BrowserTile;
            var launcher = pane as BrowserLauncherTile;
            if (browserPane != null && browserPane.BrowserAlive) bookmark.Panes.Add(new PaneBookmark { Browser = browserPane.BrowserKind, Url = browserPane.Url, PrivateMode = browserPane.PrivateMode });
            else if (launcher != null) bookmark.Panes.Add(new PaneBookmark { Browser = launcher.BrowserKind, Url = launcher.Url, Launcher = true, PrivateMode = launcher.PrivateMode,
                Kind = launcher.IsTerminal ? "terminal" : "browser", WslDistribution = launcher.BrowserKind == WslShell.Kind ? (launcher.WslDistribution ?? launcher.SavedWslDistribution) : null });
            else if (pane is TerminalTile)
            {
                var terminal = (TerminalTile)pane;
                bookmark.Panes.Add(new PaneBookmark { Kind = "terminal", Browser = terminal.Kind, WorkingDirectory = terminal.WorkingDirectory,
                    WslDistribution = terminal.WslDistribution });
            }
            else { if (showError) MessageBox.Show(this, "有网页窗口已退出，请稍后重试保存。", "DeskMeld"); return false; }
        }
        if (bookmark.Panes.Count == 0) bookmark.Panes.Add(new PaneBookmark { Browser = "msedge", Url = "https://chatgpt.com/", Launcher = true });
        bookmark.Layout = workspace.SaveLayout();
        return true;
    }

    private bool PersistWorkspaceFavorites(List<WorkspaceBookmark> updated)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(workspaceFavoritesFile));
            var temporary = workspaceFavoritesFile + ".tmp";
            using (var stream = File.Create(temporary)) new XmlSerializer(typeof(List<WorkspaceBookmark>)).Serialize(stream, updated);
            if (File.Exists(workspaceFavoritesFile)) File.Replace(temporary, workspaceFavoritesFile, null);
            else File.Move(temporary, workspaceFavoritesFile);
        }
        catch (Exception error)
        {
            MessageBox.Show(this, "无法保存标签页收藏：" + error.Message, "DeskMeld", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
        workspaceFavorites.Clear();
        workspaceFavorites.AddRange(updated);
        runtime.NotifyFavoritesChanged();
        return true;
    }
    private void OpenWorkspaceFavorite(WorkspaceBookmark bookmark)
    {
        var pending = new List<BrowserLauncherTile>();
        SelectWorkspace(RestoreWorkspaceFavorite(bookmark, pending));
    }
    private Workspace RestoreWorkspaceFavorite(WorkspaceBookmark bookmark, List<BrowserLauncherTile> pending)
    {
        var workspace = CreateWorkspace(bookmark.Name, false); workspace.FavoriteId = bookmark.Id;
        foreach (var pane in bookmark.Panes)
        {
            if (pane == null) continue;
            var wsl = pane.Browser == WslShell.Kind;
            var terminal = wsl || pane.Kind == "terminal" || pane.Browser == "powershell";
            var browserKind = wsl ? WslShell.Kind : terminal ? "powershell" : pane.Browser == "chrome" ? "chrome" : "msedge";
            var launcher = AddWorkspaceLauncher(workspace, browserKind, terminal ? (pane.WorkingDirectory ?? pane.Url) : pane.Url, PaneSplitDirection.LeftRight, pane.PrivateMode, !pane.Launcher, wsl ? pane.WslDistribution : null);
            if (!pane.Launcher) pending.Add(launcher);
        }
        if (workspace.Panes.Count == 0) AddWorkspaceLauncher(workspace, "msedge", null);
        workspace.RestoreLayout(bookmark.Layout);
        if (pending.Count > 0) startupPending[workspace] = pending;
        return workspace;
    }
    private void NoteUserActivity()
    {
        lastUserActivityTick = Environment.TickCount;
    }
    private bool IsUserActive()
    {
        return !closing && unchecked(Environment.TickCount - lastUserActivityTick) < 1500;
    }
    private void StartWorkspaceStartupPanes(Workspace workspace)
    {
        if (!startupRestoreReady || workspace == null || workspace.IsDisposed) return;
        List<BrowserLauncherTile> pending;
        if (!startupPending.TryGetValue(workspace, out pending)) return;
        startupPending.Remove(workspace);
        StartRestoredPanes(pending);
    }
    private async void StartRestoredPanes(List<BrowserLauncherTile> pending)
    {
        foreach (var launcher in pending)
        {
            var owner = runtime.WindowForLauncher(launcher);
            if (owner == null) continue;
            while (owner.IsUserActive()) await Task.Delay(200);
            owner = runtime.WindowForLauncher(launcher);
            if (owner == null || launcher.IsDisposed || !launcher.IsStartupLoading) continue;
            // Restore one pane at a time so a manually-created pane can take
            // the launch slot as soon as it is requested.
            await owner.LaunchAsync(launcher, launcher.BrowserKind, launcher.Url);
            await Task.Delay(20);
        }
    }
    private async void ScheduleStartupPanes()
    {
        await Task.Delay(600);
        while (!closing)
        {
            while (IsUserActive()) await Task.Delay(200);
            var workspace = selectedWorkspace != null && startupPending.ContainsKey(selectedWorkspace)
                ? selectedWorkspace
                : workspaces.FirstOrDefault(item => startupPending.ContainsKey(item));
            if (workspace == null) break;
            StartWorkspaceStartupPanes(workspace);
            await Task.Delay(600);
        }
    }
    private void AddFavorite(string name, string url) { if (favoriteItems.Any(item => item.Url.Equals(url, StringComparison.OrdinalIgnoreCase))) return; AddFavoriteMemory(name, url); SaveFavorites(); }
    private void AddFavoriteMemory(string name, string url) { if (!favoriteItems.Any(item => item.Url.Equals(url, StringComparison.OrdinalIgnoreCase))) favoriteItems.Add(new FavoriteItem { Name = name, Url = url }); }
    private void SaveFavorites()
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(favoritesFile)); File.WriteAllLines(favoritesFile, favoriteItems.Select(item => item.Name.Replace("|", "") + "|" + item.Url.Replace("|", "")).ToArray()); }
        catch { }
        runtime.NotifyFavoritesChanged();
    }
    private void RefreshFavorites()
    {
        if (favorites.IsDisposed || closing) return;
        foreach (ToolStripItem item in favorites.Items.Cast<ToolStripItem>().ToArray()) item.Dispose();
        var switchWorkspace = new ToolStripMenuItem("切换工作区") { AutoSize = true, Padding = new Padding(0, 10, 0, 10) };
        foreach (var workspace in workspaces)
        {
            var item = workspace; var entry = new ToolStripMenuItem(item.Text) { Checked = item == selectedWorkspace, AutoSize = true, Padding = new Padding(0, 8, 0, 8) };
            entry.Click += delegate { SelectWorkspace(item); }; switchWorkspace.DropDownItems.Add(entry);
        }
        favorites.Items.Add(switchWorkspace);
        favorites.Items.Add(MakeTabMenuItem("新建窗口", "", delegate { OpenNewWindow(); }));
        var closePane = MakeTabMenuItem("关闭当前窗格", null, delegate { CloseCurrentPaneOrWindow(); }); closePane.ShortcutKeys = CloseWindowShortcut; closePane.ShowShortcutKeys = true; favorites.Items.Add(closePane);
        favorites.Items.Add(new ToolStripSeparator());
        favorites.Items.Add(MakeTabMenuItem("左右拆分当前窗格", null, delegate { AddLauncher(null); }));
        favorites.Items.Add(MakeTabMenuItem("上下拆分当前窗格", null, delegate { AddLauncher(null, PaneSplitDirection.TopBottom); }));
        favorites.Items.Add(MakeTabMenuItem("在当前窗格旁打开 PowerShell", null, delegate { AddPowerShell(); }));
        favorites.Items.Add(new ToolStripSeparator());
        var savedTabs = new ToolStripMenuItem("已收藏标签页") { AutoSize = true, Padding = new Padding(0, 10, 0, 10) };
        foreach (var bookmark in workspaceFavorites.Where(item => item.IsFavorite)) { var item = bookmark; savedTabs.DropDownItems.Add(SubMenuItem(item.Name, delegate { OpenWorkspaceFavorite(item); })); }
        savedTabs.Enabled = savedTabs.DropDownItems.Count > 0; favorites.Items.Add(savedTabs);
        var history = new ToolStripMenuItem("历史访问记录") { AutoSize = true, Padding = new Padding(0, 10, 0, 10) };
        foreach (var favorite in favoriteItems) { var item = favorite; history.DropDownItems.Add(SubMenuItem(item.Name, delegate { OpenFavorite(item); })); }
        history.Enabled = history.DropDownItems.Count > 0; favorites.Items.Add(history);
        favorites.Items.Add(new ToolStripSeparator());
        var autoOpen = new ToolStripMenuItem("恢复标记为启动时打开的标签页") { CheckOnClick = true, Checked = autoOpenWorkspaceFavorites, AutoSize = true, Padding = new Padding(0, 10, 0, 10) };
        autoOpen.Click += delegate { autoOpenWorkspaceFavorites = autoOpen.Checked; SaveShortcutSettings(); };
        favorites.Items.Add(autoOpen);
        favorites.Items.Add(new ToolStripSeparator());
        var commandPalette = MakeTabMenuItem("命令面板", "\uE945", delegate { ShowCommandPalette(); }); commandPalette.ShortcutKeys = PaletteShortcut; commandPalette.ShowShortcutKeys = true; favorites.Items.Add(commandPalette);
        favorites.Items.Add(MakeTabMenuItem("关于 DeskMeld", null, delegate { ShowAbout(); }));
    }

    private void ShowAbout()
    {
        const string repository = "https://github.com/JerryRun/deskmeld";
        using (var imageStream = typeof(MainForm).Assembly.GetManifestResourceStream("DeskMeld.Logo"))
        using (var picture = Image.FromStream(imageStream))
        using (var dialog = new Form
        {
            Text = "关于 DeskMeld", Icon = appIcon, StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(420, 190), FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false,
            MinimizeBox = false, ShowInTaskbar = false, AutoScaleMode = AutoScaleMode.Font, Font = Font,
            BackColor = Color.FromArgb(38, 38, 38), ForeColor = Color.Gainsboro
        })
        using (var titleFont = new Font(Font.FontFamily, 16, FontStyle.Bold))
        {
            var logo = new PictureBox { Image = picture, Bounds = new Rectangle(20, 20, 52, 52), SizeMode = PictureBoxSizeMode.Zoom };
            var name = new Label { Text = "DeskMeld", Font = titleFont, Location = new Point(84, 19), AutoSize = true, ForeColor = Color.White };
            var version = new Label { Text = "v" + Application.ProductVersion, Location = new Point(86, 51), AutoSize = true };
            var description = new Label { Text = "在同一个工作窗口中排列网页和 PowerShell。", Location = new Point(20, 90), AutoSize = true };
            var source = new LinkLabel { Text = repository, Location = new Point(20, 118), AutoSize = true,
                LinkColor = Color.LightSkyBlue, ActiveLinkColor = Color.White, VisitedLinkColor = Color.LightSkyBlue, TabIndex = 0 };
            source.LinkClicked += delegate
            {
                try { using (Process.Start(new ProcessStartInfo(repository) { UseShellExecute = true })) { } }
                catch (Exception error) { MessageBox.Show(dialog, "无法打开 GitHub：" + error.Message, "DeskMeld", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            };
            var close = new DialogButton("关闭", new Rectangle(324, 144, 76, 30), 1) { DialogResult = DialogResult.Cancel };
            dialog.Controls.AddRange(new Control[] { logo, name, version, description, source, close });
            dialog.AcceptButton = close;
            dialog.CancelButton = close;
            dialog.ActiveControl = close;
            dialog.ShowDialog(this);
        }
    }

    private void LoadSettings()
    {
        runtime.EnsureSettingsLoaded();
        ApplyRuntimeSettings();
    }

    private void ApplyRuntimeSettings()
    {
        splitRightCommand.Shortcut = runtime.SplitRightShortcut;
        broadcastCommand.Shortcut = runtime.BroadcastShortcut;
        splitDownCommand.Shortcut = runtime.SplitDownShortcut;
        powerShellCommand.Shortcut = runtime.PowerShellShortcut;
        autoOpenWorkspaceFavorites = runtime.AutoOpenWorkspaceFavorites;
    }

    private void RuntimeSettingsChanged()
    {
        if (closing || IsDisposed || Disposing) return;
        ApplyRuntimeSettings();
        RefreshFavorites();
    }

    private void RuntimeFavoritesChanged()
    {
        if (closing || IsDisposed || Disposing) return;
        RefreshFavorites();
    }

    private void SaveShortcutSettings()
    {
        try { WriteSettings(); }
        catch (Exception error) { MessageBox.Show(this, "无法保存设置：" + error.Message, "DeskMeld", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    private void WriteSettings()
    {
        runtime.SaveSettings(broadcastCommand.Shortcut, splitRightCommand.Shortcut, autoOpenWorkspaceFavorites, splitDownCommand.Shortcut, powerShellCommand.Shortcut);
    }

    private void ShowCommandPalette()
    {
        Action selectedCommand;
        using (var dialog = new CommandPaletteDialog(workspaceCommands, ApplyCommandShortcut))
        {
            activeCommandPalette = dialog;
            try { dialog.ShowDialog(this); selectedCommand = dialog.SelectedCommand; } finally { activeCommandPalette = null; }
        }
        if (selectedCommand != null) selectedCommand();
    }

    private const Keys PaletteShortcut = Keys.Control | Keys.Shift | Keys.P;
    private const Keys NewWorkspaceShortcut = Keys.Control | Keys.Shift | Keys.T;
    private const Keys NewWindowShortcut = Keys.Control | Keys.Shift | Keys.N;
    private const Keys CloseWindowShortcut = Keys.Control | Keys.Shift | Keys.W;
    private const Keys QuickSplitShortcut = Keys.Control | Keys.Shift | Keys.D;

    private string ApplyCommandShortcut(WorkspaceCommand command, Keys shortcut)
    {
        shortcut = NormalizeShortcut(shortcut);
        if (shortcut == PaletteShortcut || shortcut == NewWorkspaceShortcut || shortcut == NewWindowShortcut || shortcut == CloseWindowShortcut || shortcut == QuickSplitShortcut ||
            workspaceCommands.Any(other => other != command && other.Shortcut == shortcut))
            return "这个快捷键已被占用，请选择其他组合键。";
        var previous = command.Shortcut;
        command.Shortcut = shortcut;
        try { WriteSettings(); }
        catch (Exception error)
        {
            command.Shortcut = previous;
            Trace.WriteLine(error);
            return "无法保存快捷键，请检查配置目录权限。";
        }
        return null;
    }

    private void ShowBroadcastDialog()
    {
        var workspace = CurrentWorkspace(); var targetCount = workspace == null ? 0 : workspace.Tiles.Count(item => item.BrowserAlive);
        using (var dialog = new BroadcastMessageDialog(targetCount))
        {
            if (dialog.ShowDialog(this) == DialogResult.OK && !String.IsNullOrWhiteSpace(dialog.MessageText)) BroadcastToCurrentWorkspace(dialog.MessageText);
        }
    }
    private void BroadcastToCurrentWorkspace(string text)
    {
        var workspace = CurrentWorkspace(); if (workspace == null) return;
        var tiles = workspace.Tiles.Where(item => item.BrowserAlive).ToArray(); if (tiles.Length == 0) return;
        var failed = new List<string>();
        var previousPane = workspace.ActivePane;
        broadcasting = true;
        try
        {
            foreach (var tile in tiles)
            {
                workspace.ActivePane = tile;
                NativeMethods.SetForegroundWindow(Handle); Application.DoEvents();
                if (!tile.SendChatMessage(text)) failed.Add(tile.Url);
            }
        }
        finally
        {
            broadcasting = false;
            ReleaseBrowserInputQueues();
            workspace.ActivePane = previousPane;
            NativeMethods.SetForegroundWindow(Handle);
            NativeMethods.SetActiveWindow(Handle);
        }
        if (failed.Count > 0) MessageBox.Show(this, "以下网页未找到可确认的输入框，未发送：\n" + String.Join("\n", failed), "DeskMeld", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
    private void AddPowerShell()
    {
        NoteUserActivity();
        var workspace = CurrentWorkspace(); if (workspace == null) return;
        var launcher = AddWorkspaceLauncher(workspace, "powershell", null);
        LauncherSubmitted(launcher, "powershell", launcher.Url);
    }
    internal Task<int> QueueTerminalLaunch(TerminalLaunch request)
    {
        var result = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            BeginInvoke((Action)delegate
            {
                if (closing) { result.SetResult(TerminalLaunch.HostUnavailable); return; }
                try
                {
                    OpenTerminalLaunch(request);
                    result.SetResult(0);
                }
                catch (Exception error)
                {
                    Trace.WriteLine(error);
                    result.SetResult(TerminalLaunch.OpenFailed);
                }
            });
        }
        catch (InvalidOperationException) { result.SetResult(TerminalLaunch.HostUnavailable); }
        return result.Task;
    }
    private void OpenTerminalLaunch(TerminalLaunch request)
    {
        var terminal = CreateTerminalTile(request.WorkingDirectory, request.Command);
        terminal.AccessibleName = request.Title;
        terminal.TabTitle = request.Title;
        terminal.TabIconKind = WorkspaceTabIcon.Floe;
        var workspace = selectedWorkspace;
        var initialLauncher = workspace != null && workspace == initialTerminalWorkspace && workspace.Panes.Count == 1
            ? workspace.Panes[0] as BrowserLauncherTile : null;
        initialTerminalWorkspace = null;
        if (initialLauncher != null && !initialLauncher.Busy && String.IsNullOrWhiteSpace(initialLauncher.Url))
        {
            workspace.Text = request.Title;
            workspace.ReplacePane(initialLauncher, terminal);
            workspace.Launchers.Remove(initialLauncher);
            initialLauncher.Dispose();
        }
        else
        {
            if (request.Placement == "new-tab" || workspace == null) workspace = CreateWorkspace(request.Title);
            workspace.AddPane(terminal, request.Placement == "split-down" ? PaneSplitDirection.TopBottom : PaneSplitDirection.LeftRight);
        }
        if (WindowState == FormWindowState.Minimized) NativeMethods.ShowWindow(Handle, 9); // SW_RESTORE
        Activate();
        terminal.FocusTerminal();
        RefreshTabButtons();
    }
    private void OpenFavorite(FavoriteItem item) { var workspace = CurrentWorkspace(); if (workspace != null && workspace.Panes.Count == 1 && workspace.Launchers.Count == 1 && !workspace.Launchers[0].Busy) workspace.Launchers[0].SetUrl(item.Url); else AddLauncher(item.Url); }
    private void CancelLauncher(BrowserLauncherTile launcher)
    {
        var owner = runtime.WindowForLauncher(launcher);
        var workspace = owner == null ? null : owner.workspaces.FirstOrDefault(item => item.Launchers.Contains(launcher));
        if (owner == null || workspace == null || (launcher.Busy && !launcher.IsStartupLoading)) return;
        workspace.Launchers.Remove(launcher); workspace.RemovePane(launcher); launcher.Dispose();
        if (workspace.Panes.Count == 0 && workspace == owner.selectedWorkspace) owner.AddLauncher(null);
    }
    private void ClosePane(Workspace workspace)
    {
        if (workspace == null || !workspaces.Contains(workspace) || workspace.Panes.Count == 0) return;
        var pane = workspace.Panes.Contains(workspace.ActivePane) ? workspace.ActivePane : workspace.Panes.Last();
        var launcher = pane as BrowserLauncherTile;
        if (launcher != null && launcher.Busy) return;
        if (workspace.Panes.Count == 1) { CloseWorkspace(workspace); return; }
        var tile = pane as BrowserTile;
        if (tile != null) RemoveTile(tile);
        else if (launcher != null) CancelLauncher(launcher);
        else { var terminal = pane as TerminalTile; if (terminal != null) terminal.Shutdown(); workspace.RemovePane(pane); pane.Dispose(); }
    }
    private void CloseLastPane() { ClosePane(CurrentWorkspace()); }
    private Button MakeCaption(string symbol, string tooltip) { var button = MakeButton(symbol); SetIcon(button, 10); button.Width = 46; button.Height = 32; tooltips.SetToolTip(button, tooltip); button.AccessibleName = tooltip; return button; }
    private void CloseCurrentPaneOrWindow()
    {
        if (closing || IsDisposed || Disposing) return;
        ClosePane(CurrentWorkspace());
    }

    private void ToggleMaximize() { WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; }
    private void PrepareWindowForDrag(Point screenPoint)
    {
        var maximizedBounds = Bounds;
        var restored = RestoreBounds;
        if (restored.IsEmpty || restored.Width < MinimumSize.Width || restored.Height < MinimumSize.Height)
        {
            var area = Screen.FromPoint(screenPoint).WorkingArea;
            restored = new Rectangle(area.Left + area.Width / 8, area.Top + area.Height / 8,
                Math.Max(MinimumSize.Width, area.Width * 3 / 4), Math.Max(MinimumSize.Height, area.Height * 3 / 4));
        }
        var ratio = maximizedBounds.Width <= 0 ? 0.5 : (screenPoint.X - maximizedBounds.Left) / (double)maximizedBounds.Width;
        ratio = Math.Max(0.05, Math.Min(0.95, ratio));
        WindowState = FormWindowState.Normal;
        Size = restored.Size;
        var movingScreen = Screen.FromPoint(screenPoint).WorkingArea;
        var left = Math.Max(movingScreen.Left, Math.Min(movingScreen.Right - Width, screenPoint.X - (int)(Width * ratio)));
        var top = Math.Max(movingScreen.Top, Math.Min(movingScreen.Bottom - MinimumSize.Height, screenPoint.Y - 16));
        Location = new Point(left, top);
    }
    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.Style |= 0x00020000 | 0x00010000 | 0x00080000;
            return parameters;
        }
    }
    private void HandlePaneClick(long message, NativeMethods.NativePoint position)
    {
        if (message == 0x0201 || message == 0x0204)
        {
            CloseOutsideOverlays(new Point(position.X, position.Y));
        }
        if (!closing && IsHandleCreated && selectedWorkspace != null && !selectedWorkspace.IsDisposed && !selectedWorkspace.Disposing)
        {
            var point = selectedWorkspace.Canvas.PointToClient(new Point(position.X, position.Y));
            if (NativeMethods.GetAncestor(NativeMethods.WindowFromPoint(position), 2) == Handle && selectedWorkspace.Canvas.ClientRectangle.Contains(point))
            {
                var pane = selectedWorkspace.Panes.FirstOrDefault(item => item.Bounds.Contains(point));
                if (pane != null)
                {
                    var browserPane = pane as BrowserTile;
                    var isButtonDown = message == 0x0201 || message == 0x0204;
                    if (browserPane != null && isButtonDown)
                    {
                        ReleaseBrowserInputQueues(browserPane);
                        browserPane.PrepareInputQueue();
                        var clickedWorkspace = selectedWorkspace;
                        BeginInvoke((Action)delegate
                        {
                            if (browserPane.IsDisposed || clickedWorkspace.IsDisposed || selectedWorkspace != clickedWorkspace) return;
                            clickedWorkspace.ActivePane = pane;
                            UpdateWorkspaceAutoTitle(clickedWorkspace);
                        });
                    }
                    else if (browserPane != null) browserPane.CompleteInputActivation();
                    selectedWorkspace.ActivePane = pane;
                    UpdateWorkspaceAutoTitle(selectedWorkspace);
                }
            }
        }
    }
    internal bool HandleGlobalKeyboardHook(int code, IntPtr message, IntPtr data, bool controlDown, bool shiftDown, bool altDown)
    {
        if (code < 0) return false;
        var key = Marshal.ReadInt32(data);
        var eventType = message.ToInt64();
        var keyDown = eventType == 0x0100 || eventType == 0x0104;
        if (!keyDown || broadcasting || activeCommandPalette != null) return false;
        var modifiers = (controlDown ? Keys.Control : Keys.None) |
            (shiftDown ? Keys.Shift : Keys.None) | (altDown ? Keys.Alt : Keys.None);
        if (modifiers == Keys.None) return false;
        var shortcut = NormalizeShortcut((Keys)key | modifiers);
        var command = FindShortcutCommand(shortcut);
        if ((shortcut == PaletteShortcut || shortcut == NewWorkspaceShortcut || shortcut == NewWindowShortcut || shortcut == CloseWindowShortcut || command >= 0) &&
            IsDeskMeldForeground() &&
            !(TerminalTile.IsClipboardShortcut(shortcut) && selectedWorkspace != null &&
              selectedWorkspace.Panes.OfType<TerminalTile>().Any(tile => tile.HasTerminalKeyboardFocus)))
        {
            if (shortcut == PaletteShortcut)
                NativeMethods.PostMessage(Handle, CommandPaletteMessage, IntPtr.Zero, IntPtr.Zero);
            else if (shortcut == NewWindowShortcut)
                NativeMethods.PostMessage(Handle, NewWindowMessage, IntPtr.Zero, IntPtr.Zero);
            else if (shortcut == CloseWindowShortcut)
                NativeMethods.PostMessage(Handle, CloseWindowMessage, IntPtr.Zero, IntPtr.Zero);
            else if (shortcut == NewWorkspaceShortcut)
                NativeMethods.PostMessage(Handle, NewWorkspaceMessage, IntPtr.Zero, IntPtr.Zero);
            else
                NativeMethods.PostMessage(Handle, WorkspaceCommandMessage, new IntPtr(command), IntPtr.Zero);
            return true;
        }
        return false;
    }
    protected override void WndProc(ref Message message)
    {
        // F10 and Alt can trigger the system menu through DefWindowProc even
        // after the terminal has processed the key. Keep focus in the shell.
        if (message.Msg == 0x0112 && (message.WParam.ToInt64() & 0xfff0) == 0xf100 &&
            selectedWorkspace != null && selectedWorkspace.Panes.OfType<TerminalTile>().Any(tile => tile.ContainsFocus))
            return;
        if (message.Msg == PanePointerMessage)
        {
            var coordinates = message.LParam.ToInt64();
            HandlePaneClick(message.WParam.ToInt64(), new NativeMethods.NativePoint { X = (short)(coordinates & 0xffff), Y = (short)((coordinates >> 16) & 0xffff) });
            return;
        }
        if (message.Msg == WorkspaceCommandMessage)
        {
            var index = message.WParam.ToInt64();
            if (!closing && activeCommandPalette == null && index >= 0 && index < workspaceCommands.Length)
                workspaceCommands[index].Execute();
            return;
        }
        if (message.Msg == CommandPaletteMessage) { if (!closing && activeCommandPalette == null) ShowCommandPalette(); return; }
        if (message.Msg == NewWindowMessage) { if (!closing) OpenNewWindow(); return; }
        if (message.Msg == NewWorkspaceMessage) { if (!closing) AddWorkspace("工作区 " + (workspaces.Count + 1)); return; }
        if (message.Msg == CloseWindowMessage) { if (!closing) CloseCurrentPaneOrWindow(); return; }
        if (message.Msg == 0x0024 && message.LParam != IntPtr.Zero)
        {
            base.WndProc(ref message);
            var screen = Screen.FromHandle(Handle);
            var limits = (NativeMethods.MinMaxInfo)Marshal.PtrToStructure(message.LParam, typeof(NativeMethods.MinMaxInfo));
            limits.MaxPosition.X = screen.WorkingArea.Left - screen.Bounds.Left;
            limits.MaxPosition.Y = screen.WorkingArea.Top - screen.Bounds.Top;
            limits.MaxSize.X = screen.WorkingArea.Width;
            limits.MaxSize.Y = screen.WorkingArea.Height;
            Marshal.StructureToPtr(limits, message.LParam, false);
            message.Result = IntPtr.Zero;
            return;
        }
        if (message.Msg == 0x0084 && WindowState == FormWindowState.Normal)
        {
            var position = message.LParam.ToInt64(); var point = PointToClient(new Point((short)(position & 0xffff), (short)((position >> 16) & 0xffff)));
            var left = point.X < 6; var right = point.X >= ClientSize.Width - 6; var top = point.Y < 4; var bottom = point.Y >= ClientSize.Height - 6;
            var hit = top && left ? 13 : top && right ? 14 : bottom && left ? 16 : bottom && right ? 17 : left ? 10 : right ? 11 : top ? 12 : bottom ? 15 : 0;
            if (hit != 0) { message.Result = new IntPtr(hit); return; }
        }
        base.WndProc(ref message);
    }
    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if (keyData == PaletteShortcut) { ShowCommandPalette(); return true; }
        if (keyData == NewWorkspaceShortcut) { AddWorkspace("工作区 " + (workspaces.Count + 1)); return true; }
        if (keyData == NewWindowShortcut) { OpenNewWindow(); return true; }
        if (keyData == CloseWindowShortcut) { CloseCurrentPaneOrWindow(); return true; }
        if (keyData == QuickSplitShortcut) { AddLauncher(null); return true; }
        var command = FindShortcutCommand(NormalizeShortcut(keyData));
        if (command < 0) return base.ProcessCmdKey(ref message, keyData);
        workspaceCommands[command].Execute();
        return true;
    }

    private int FindShortcutCommand(Keys shortcut)
    {
        if (shortcut == Keys.None) return -1;
        for (var index = 0; index < workspaceCommands.Length; index++)
            if (workspaceCommands[index].Shortcut == shortcut) return index;
        return -1;
    }

    private static Keys NormalizeShortcut(Keys shortcut)
    {
        return (shortcut & Keys.KeyCode) == Keys.Add ? (shortcut & Keys.Modifiers) | Keys.Oemplus : shortcut;
    }

    private static bool IsControlKey(int key) { return key == 0x11 || key == 0xA2 || key == 0xA3; }
    private static bool IsShiftKey(int key) { return key == 0x10 || key == 0xA0 || key == 0xA1; }
    private static bool IsAltKey(int key) { return key == 0x12 || key == 0xA4 || key == 0xA5; }
    private bool IsDeskMeldForeground()
    {
        var foreground = NativeMethods.GetForegroundWindow();
        return foreground == Handle || NativeMethods.IsChild(Handle, foreground) || NativeMethods.GetAncestor(foreground, 2) == Handle || NativeMethods.GetAncestor(foreground, 3) == Handle;
    }
}

internal static class Program
{
    [STAThread] private static int Main(string[] args)
    {
        if (SshAskPassChannel.IsInvocation) return SshAskPassChannel.Run(args);
        if (args.Length != 0 && args[0] == TerminalLaunch.Option) return TerminalLaunchChannel.Forward(args);
        bool startingForTerminal = args.Length == 1 && args[0] == TerminalLaunch.HostOption;
        if (args.Length != 0 && !startingForTerminal) return TerminalLaunch.InvalidArguments;
        bool firstInstance;
        using (var mutex = new System.Threading.Mutex(false, TerminalLaunchChannel.MutexName, out firstInstance))
        {
            if (!firstInstance) return 0;
            try { AppConfiguration.MigrateLegacyConfiguration(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)); }
            catch (Exception error)
            {
                MessageBox.Show("无法完成旧版配置迁移，请检查配置目录的访问权限后重新启动。已迁移的配置保存在 DeskMeld 目录，下次启动将继续处理。\n\n" + error.Message, "DeskMeld", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
            var usePowerShellFallback = NeedsAdministratorFallback(startingForTerminal);
            if (usePowerShellFallback && !IsAdministrator())
            {
                try
                {
                    mutex.Dispose();
                    using (Process.Start(new ProcessStartInfo
                    {
                        FileName = Application.ExecutablePath,
                        UseShellExecute = true,
                        Verb = "runas",
                        WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory
                    })) { }
                    return 0;
                }
                catch (System.ComponentModel.Win32Exception error)
                {
                    MessageBox.Show("无法以管理员身份启动 DeskMeld。将使用普通 PowerShell。\n\n" + error.Message,
                        "DeskMeld", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            return Run(startingForTerminal, usePowerShellFallback);
        }
    }

    internal static bool IsAdministrator()
    {
        try
        {
            using (var identity = System.Security.Principal.WindowsIdentity.GetCurrent())
                return new System.Security.Principal.WindowsPrincipal(identity).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }

    private static bool NeedsAdministratorFallback(bool startingForTerminal)
    {
        if (startingForTerminal) return false;
        try
        {
            var settings = Path.Combine(AppConfiguration.DirectoryPath, "settings.txt");
            if (File.Exists(settings))
            {
                var values = File.ReadAllLines(settings);
                bool autoOpen;
                if (values.Length > 2 && Boolean.TryParse(values[2].Trim(), out autoOpen) && !autoOpen) return true;
            }
            var favorites = Path.Combine(AppConfiguration.DirectoryPath, "workspaces.xml");
            if (!File.Exists(favorites)) return true;
            using (var stream = File.OpenRead(favorites))
            {
                var bookmarks = (List<WorkspaceBookmark>)new XmlSerializer(typeof(List<WorkspaceBookmark>)).Deserialize(stream);
                return bookmarks == null || !bookmarks.Any(item => item != null && item.IsFavorite && item.OpenOnStartup);
            }
        }
        catch (Exception error)
        {
            Trace.WriteLine(error);
            return true;
        }
    }

    private static int Run(bool startingForTerminal, bool usePowerShellFallback)
    {
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
        try { AppConfiguration.MigrateLegacyConfiguration(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)); }
        catch (Exception error)
        {
            MessageBox.Show("无法完成旧版配置迁移，请检查配置目录的访问权限后重新启动。已迁移的配置保存在 DeskMeld 目录，下次启动将继续处理。\n\n" + error.Message, "DeskMeld", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
        if (!NativeMethods.SetDllDirectory(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "runtime")))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        using (var stop = new System.Threading.CancellationTokenSource())
        using (var runtime = new DeskMeldRuntime())
        using (var context = new DeskMeldApplicationContext(runtime))
        {
            runtime.LoadWindowSession();
            var geometry = runtime.RestoredWindowSessions.FirstOrDefault(item => item.Active) ?? runtime.RestoredWindowSessions.FirstOrDefault();
            var window = new MainForm(runtime, WindowLaunchMode.Primary, startingForTerminal, MainForm.StartBrowser, 40000, true, usePowerShellFallback);
            window.RestoreWindowGeometry(geometry);
            window.Show();
            Task.Run(() => TerminalLaunchChannel.Listen(runtime.QueueTerminalLaunch, stop.Token))
                .ContinueWith(task => Trace.WriteLine(task.Exception), TaskContinuationOptions.OnlyOnFaulted);
            Application.Run(context);
            stop.Cancel();
        }
        return 0;
    }
}
