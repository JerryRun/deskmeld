using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using System.Windows.Interop;
using EasyWindowsTerminalControl;
using Microsoft.Terminal.Wpf;

internal sealed class TerminalTile : Panel, IMessageFilter
{
    private readonly ElementHost host;
    private readonly TerminalControl terminal;
    private readonly HwndHost keyboardTarget;
    private readonly TerminalSession session;
    private readonly TerminalViewConnection connection;
    private readonly TerminalScrollStyle scrollStyle;
    private readonly TerminalNativeLifetime nativeLifetime;
    private readonly IDisposable lifetime;
    private readonly string startCommand;
    private readonly Label status;
    private readonly HashSet<Keys> heldClipboardKeys = new HashSet<Keys>();
    private bool started;
    private volatile bool closing;
    public string WorkingDirectory { get; private set; }
    public string Kind { get; private set; }
    public string WslDistribution { get; private set; }
    public string TabTitle { get; set; }
    public WorkspaceTabIcon TabIconKind { get; set; }
    public string DisplayName { get { return Kind == WslShell.Kind ? (String.IsNullOrEmpty(WslDistribution) ? "WSL" : "WSL · " + WslDistribution) : "PowerShell"; } }
    internal string TerminalFontFace { get; private set; }
    internal int TerminalFontSize { get; private set; }
    public Task SessionTask { get; private set; }
    public TerminalSession Session { get { return session; } }
    public event Action<TerminalNotification> Attention;
    internal bool HasTerminalKeyboardFocus { get { return !closing && keyboardTarget.Handle != IntPtr.Zero && NativeMethods.GetFocus() == keyboardTarget.Handle; } }
    internal bool ScrollbarVisible { get { return scrollStyle.IsVisible; } }
    internal double ScrollbarMaximum { get { return scrollStyle.Maximum; } }

    public TerminalTile(string workingDirectory, string command = null, string kind = "powershell", string wslDistribution = null, IDisposable lifetime = null)
    {
        WorkingDirectory = workingDirectory; Kind = kind; WslDistribution = wslDistribution;
        TabTitle = kind == WslShell.Kind ? (String.IsNullOrEmpty(wslDistribution) ? "WSL" : wslDistribution) : (Program.IsAdministrator() ? "管理员:PowerShell" : "PowerShell");
        TabIconKind = kind == WslShell.Kind ? WorkspaceTabIcon.Wsl : (Program.IsAdministrator() ? WorkspaceTabIcon.PowerShellAdmin : WorkspaceTabIcon.PowerShell);
        this.lifetime = lifetime;
        startCommand = command ?? "\"" + TerminalLaunch.DefaultShell + "\" -NoLogo";
        BackColor = Color.FromArgb(12, 12, 12);
        AccessibleName = DisplayName + " 终端";
        session = new TerminalSession();
        terminal = new TerminalControl { AutoResize = true, Focusable = true };
        keyboardTarget = (HwndHost)terminal.FindName("termContainer");
        connection = new TerminalViewConnection(session, terminal.Dispatcher, terminal);
        scrollStyle = new TerminalScrollStyle(terminal);
        nativeLifetime = new TerminalNativeLifetime(terminal);
        System.Windows.Input.KeyboardNavigation.SetTabNavigation(terminal, System.Windows.Input.KeyboardNavigationMode.Contained);
        System.Windows.Input.KeyboardNavigation.SetDirectionalNavigation(terminal, System.Windows.Input.KeyboardNavigationMode.Contained);
        host = new ElementHost { Dock = DockStyle.Fill, BackColor = BackColor, Child = terminal, TabStop = true };
        status = new Label { Dock = DockStyle.Bottom, Height = 26, ForeColor = Color.Silver, BackColor = BackColor, Visible = false, AutoEllipsis = true };
        Controls.Add(host); Controls.Add(status);
        ProcessMemoryPressure.RegisterPanel();
        session.TermReady += SessionReady;
        connection.AttentionRequested += delegate(TerminalNotification notification)
        {
            var handler = Attention;
            if (handler != null && !closing) handler(notification);
        };
        terminal.Loaded += TerminalLoaded;
    }

    private void TerminalLoaded(object sender, System.Windows.RoutedEventArgs args)
    {
        if (started || closing) return;
        started = true;
        terminal.Connection = connection;
        ApplyTerminalTheme();
        var columns = Math.Max(2, terminal.Columns); var rows = Math.Max(2, terminal.Rows);
        SessionTask = Task.Run(() =>
        {
            try
            {
                var windowsDirectory = Kind == WslShell.Kind ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : WorkingDirectory;
                session.Start(startCommand, columns, rows, false, windowsDirectory);
                ShowStatus(DisplayName + " 会话已结束；关闭此窗格可重新创建终端。");
            }
            catch (Exception error) { ShowStatus("终端启动失败：" + error.Message); }
        });
    }
    private void ApplyTerminalTheme()
    {
        var preference = TerminalPreferences.GetFont();
        TerminalFontFace = preference.Item1; TerminalFontSize = preference.Item2;
        var themeType = typeof(TerminalTheme); object theme = Activator.CreateInstance(themeType);
        SetThemeField(themeType, theme, "DefaultBackground", ColorRef(Color.FromArgb(12, 12, 12)));
        SetThemeField(themeType, theme, "DefaultForeground", ColorRef(Color.FromArgb(204, 204, 204)));
        SetThemeField(themeType, theme, "DefaultSelectionBackground", ColorRef(Color.FromArgb(38, 79, 120)));
        SetThemeField(themeType, theme, "CursorStyle", Enum.Parse(themeType.Assembly.GetType("Microsoft.Terminal.Wpf.CursorStyle"), "BlinkingBar"));
        SetThemeField(themeType, theme, "ColorTable", new uint[] {
            ColorRef(Color.FromArgb(12,12,12)), ColorRef(Color.FromArgb(197,15,31)), ColorRef(Color.FromArgb(19,161,14)), ColorRef(Color.FromArgb(193,156,0)),
            ColorRef(Color.FromArgb(0,55,218)), ColorRef(Color.FromArgb(136,23,152)), ColorRef(Color.FromArgb(58,150,221)), ColorRef(Color.FromArgb(204,204,204)),
            ColorRef(Color.FromArgb(118,118,118)), ColorRef(Color.FromArgb(231,72,86)), ColorRef(Color.FromArgb(22,198,12)), ColorRef(Color.FromArgb(249,241,165)),
            ColorRef(Color.FromArgb(59,120,255)), ColorRef(Color.FromArgb(180,0,158)), ColorRef(Color.FromArgb(97,214,214)), ColorRef(Color.FromArgb(242,242,242))
        });
        // SetTheme is public and must run after the control is loaded so its
        // PresentationSource and native renderer already exist.
        terminal.SetTheme((TerminalTheme)theme, preference.Item1, (short)preference.Item2, System.Windows.Media.Color.FromRgb(12, 12, 12));
    }
    private static uint ColorRef(Color color) { return (uint)(color.R | (color.G << 8) | (color.B << 16)); }
    private static void SetThemeField(Type type, object boxedTheme, string name, object value)
    {
        var field = type.GetField(name); if (field != null) field.SetValue(boxedTheme, value);
    }
    private void SessionReady(object sender, EventArgs args)
    {
        if (closing) { session.StopExternalTermOnly(); return; }
        terminal.Dispatcher.BeginInvoke((Action)delegate
        {
            if (closing) { session.StopExternalTermOnly(); return; }
            session.Win32DirectInputMode(true);
            session.Resize(Math.Max(2, terminal.Columns), Math.Max(2, terminal.Rows));
            FocusTerminal();
        });
    }
    private void ShowStatus(string message)
    {
        if (closing || IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke((Action)delegate { if (!closing && !IsDisposed) { status.Text = message; status.Visible = true; } }); }
        catch (InvalidOperationException) { }
    }
    public void FocusTerminal()
    {
        if (closing || !Visible || !host.IsHandleCreated) return;
        host.Focus(); terminal.Focus();
    }

    protected override void OnHandleCreated(EventArgs args)
    {
        base.OnHandleCreated(args);
        Application.AddMessageFilter(this);
    }

    protected override void OnHandleDestroyed(EventArgs args)
    {
        Application.RemoveMessageFilter(this);
        base.OnHandleDestroyed(args);
    }

    bool IMessageFilter.PreFilterMessage(ref Message message)
    {
        // Let the native terminal process keyboard messages addressed to it
        // before WinForms/WPF interpret them as dialog navigation or accelerators.
        if (closing || message.Msg < 0x0100 || message.Msg > 0x0105 ||
            message.HWnd == IntPtr.Zero || message.HWnd != keyboardTarget.Handle)
            return false;
        if (HandleClipboardKey(message)) return true;
        var native = new MSG { hwnd = message.HWnd, message = message.Msg, wParam = message.WParam, lParam = message.LParam };
        TranslateMessage(ref native);
        DispatchMessage(ref native);
        return true;
    }

    internal static bool IsClipboardShortcut(Keys shortcut)
    {
        return shortcut == (Keys.Control | Keys.C) || shortcut == (Keys.Control | Keys.V);
    }

    private bool HandleClipboardKey(Message message)
    {
        var key = (Keys)message.WParam.ToInt32();
        if (key != Keys.C && key != Keys.V) return false;
        if (message.Msg == 0x0101 || message.Msg == 0x0105) return heldClipboardKeys.Remove(key);
        if (message.Msg != 0x0100) return false;
        // Consumed key presses must also consume repeats, especially after copying clears the selection.
        if ((message.LParam.ToInt64() & (1L << 30)) != 0) return heldClipboardKeys.Contains(key);
        heldClipboardKeys.Remove(key);
        if (!IsClipboardShortcut(key | ModifierKeys)) return false;

        var selection = key == Keys.C ? terminal.GetSelectedText() : null;
        if (key == Keys.C && String.IsNullOrEmpty(selection)) return false;
        heldClipboardKeys.Add(key);
        try
        {
            if (key == Keys.C) Clipboard.SetText(selection, TextDataFormat.UnicodeText);
            else connection.Paste(Clipboard.GetText(TextDataFormat.UnicodeText));
        }
        catch (ExternalException) { System.Media.SystemSounds.Beep.Play(); }
        return true;
    }

    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG message);
    [DllImport("user32.dll", EntryPoint = "DispatchMessageW")] private static extern IntPtr DispatchMessage(ref MSG message);

    public void Shutdown()
    {
        if (closing) return;
        closing = true;
        connection.Disconnect();
        nativeLifetime.Detach();
        terminal.Loaded -= TerminalLoaded;
        session.TermReady -= SessionReady;
        session.StopExternalTermOnly();
        // Do not set terminal.Connection to null here: its setter resets the native renderer,
        // which may already have been destroyed by ElementHost.Unloaded during tab removal.
        Task.Run(() => { try { session.StopExternalTermOnly(); } catch { } try { session.CloseStdinToApp(); } catch { } });
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Shutdown();
            scrollStyle.Dispose();
            try { if (host != null && !host.IsDisposed) host.Child = null; }
            catch (Exception error) { Trace.WriteLine(error); }
            if (lifetime != null) lifetime.Dispose();
            ProcessMemoryPressure.UnregisterPanel();
        }
        base.Dispose(disposing);
    }
}
