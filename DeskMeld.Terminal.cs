using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using EasyWindowsTerminalControl;
using Microsoft.Terminal.Wpf;

internal sealed class TerminalTile : Panel
{
    private readonly ElementHost host;
    private readonly TerminalControl terminal;
    private readonly TerminalSession session;
    private readonly TerminalViewConnection connection;
    private readonly TerminalScrollStyle scrollStyle;
    private readonly TerminalNativeLifetime nativeLifetime;
    private readonly Label status;
    private bool started;
    private volatile bool closing;
    public string WorkingDirectory { get; private set; }
    internal string TerminalFontFace { get; private set; }
    internal int TerminalFontSize { get; private set; }
    public Task SessionTask { get; private set; }
    public TerminalSession Session { get { return session; } }
    internal bool ScrollbarVisible { get { return scrollStyle.IsVisible; } }
    internal double ScrollbarMaximum { get { return scrollStyle.Maximum; } }

    public TerminalTile(string workingDirectory, string command = null)
    {
        WorkingDirectory = workingDirectory; BackColor = Color.FromArgb(12, 12, 12);
        AccessibleName = "PowerShell 终端";
        session = new TerminalSession();
        terminal = new TerminalControl { AutoResize = true, Focusable = true };
        connection = new TerminalViewConnection(session, terminal.Dispatcher, terminal);
        scrollStyle = new TerminalScrollStyle(terminal);
        nativeLifetime = new TerminalNativeLifetime(terminal);
        System.Windows.Input.KeyboardNavigation.SetTabNavigation(terminal, System.Windows.Input.KeyboardNavigationMode.Contained);
        System.Windows.Input.KeyboardNavigation.SetDirectionalNavigation(terminal, System.Windows.Input.KeyboardNavigationMode.Contained);
        host = new ElementHost { Dock = DockStyle.Fill, BackColor = BackColor, Child = terminal, TabStop = true };
        status = new Label { Dock = DockStyle.Bottom, Height = 26, ForeColor = Color.Silver, BackColor = BackColor, Visible = false, AutoEllipsis = true };
        Controls.Add(host); Controls.Add(status);
        session.TermReady += SessionReady;
        terminal.Loaded += delegate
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
                    session.Start(command ?? "\"" + TerminalLaunch.DefaultShell + "\" -NoLogo", columns, rows, false, WorkingDirectory);
                    ShowStatus("PowerShell 会话已结束；关闭此窗格可重新创建终端。");
                }
                catch (Exception error) { ShowStatus("终端启动失败：" + error.Message); }
            });
        };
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
    public void Shutdown()
    {
        if (closing) return;
        closing = true;
        connection.Disconnect();
        nativeLifetime.Detach();
        session.TermReady -= SessionReady;
        session.StopExternalTermOnly();
        // Do not set terminal.Connection to null here: its setter resets the native renderer,
        // which may already have been destroyed by ElementHost.Unloaded during tab removal.
        Task.Run(() => { try { session.StopExternalTermOnly(); } catch { } try { session.CloseStdinToApp(); } catch { } });
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { Shutdown(); scrollStyle.Dispose(); }
        base.Dispose(disposing);
    }
}
