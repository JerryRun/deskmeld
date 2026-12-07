using System;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using Microsoft.Terminal.Wpf;

// Deliver native rendering calls only on the owning UI thread. Disconnect before the
// HwndHost is removed; queued or in-flight ConPTY output then cannot reach freed HWNDs.
internal sealed class TerminalViewConnection : ITerminalConnection
{
    private readonly TerminalSession session;
    private readonly Dispatcher dispatcher;
    private readonly TerminalControl terminal;
    private readonly object gate = new object();
    private readonly StringBuilder pending = new StringBuilder();
    private readonly Regex promptScrollUp = new Regex("\\x1b\\[(\\d*)S(?=\\x1b\\[(\\d+);1HPS [A-Za-z]:\\\\[^\\r\\n>]*>)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private bool scheduled;
    private volatile bool disconnected;
    public event EventHandler<TerminalOutputEventArgs> TerminalOutput;
    public TerminalViewConnection(TerminalSession source, Dispatcher ui, TerminalControl view)
    {
        session = source; dispatcher = ui; terminal = view; session.TerminalOutput += OnOutput;
    }
    private void OnOutput(object sender, TerminalOutputEventArgs args)
    {
        lock (gate)
        {
            if (disconnected) return;
            pending.Append(args.Data);
            if (scheduled) return;
            scheduled = true;
        }
        if (dispatcher.HasShutdownStarted) { Disconnect(); return; }
        dispatcher.BeginInvoke(DispatcherPriority.Background, (Action)Drain);
    }
    private void Drain()
    {
        string text;
        lock (gate)
        {
            scheduled = false;
            if (disconnected) { pending.Clear(); return; }
            text = pending.ToString(); pending.Clear();
        }
        var output = TerminalOutput;
        if (!disconnected && output != null && text.Length != 0) output(this, new TerminalOutputEventArgs(RecordPromptScrollback(text)));
    }
    private string RecordPromptScrollback(string text)
    {
        return promptScrollUp.Replace(text, delegate(Match match)
        {
            int row;
            if (!Int32.TryParse(match.Groups[2].Value, out row) || row < terminal.Rows) return match.Value;
            int count;
            if (!Int32.TryParse(match.Groups[1].Value, out count) || count <= 0) count = 1;
            count = Math.Min(count, Math.Max(1, terminal.Rows));
            var replacement = new StringBuilder(count * 2);
            // ConPTY scrolls the visible screen with CSI S, which the pinned renderer
            // does not add to its history buffer. CRLF at the bottom row performs the
            // same visible scroll while also advancing the native scrollback buffer.
            for (int i = 0; i < count; i++) replacement.Append("\r\n");
            return replacement.ToString();
        });
    }
    public void Disconnect()
    {
        lock (gate) { disconnected = true; pending.Clear(); }
        session.TerminalOutput -= OnOutput;
        TerminalOutput = null;
    }
    public void Start() { }
    public void WriteInput(string data) { if (!disconnected) ((ITerminalConnection)session).WriteInput(data); }
    public void Resize(uint rows, uint columns) { if (!disconnected) session.Resize((int)columns, (int)rows); }
    public void Close() { Disconnect(); session.StopExternalTermOnly(); }
}
