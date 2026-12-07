using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using EasyWindowsTerminalControl.Internals;
using Microsoft.Terminal.Wpf;

// Own the complete ConPTY lifecycle. Close the parent's unused pipe ends after creating
// the client so EOF can propagate, and drain output while closing the pseudoconsole.
internal sealed class TerminalSession : ITerminalConnection
{
    private readonly object inputGate = new object(), consoleGate = new object(), logGate = new object();
    private PseudoConsole console;
    private StreamWriter input;
    private StringBuilder log;
    private int stopRequested;
    public event EventHandler TermReady;
    public event EventHandler<TerminalOutputEventArgs> TerminalOutput;
    public IProcess Process { get; private set; }
    public bool TermProcIsStarted { get; private set; }
    public void Start(string command, int columns, int rows, bool logOutput, string workingDirectory)
    {
        if (System.Threading.Volatile.Read(ref stopRequested) != 0) return;
        if (TermProcIsStarted) throw new InvalidOperationException("Session already started");
        if (logOutput) log = new StringBuilder();
        using (var inputPipe = new PseudoConsolePipe())
        using (var outputPipe = new PseudoConsolePipe())
        using (var createdConsole = PseudoConsole.Create(inputPipe.ReadSide, outputPipe.WriteSide, columns, rows))
        using (var child = new TerminalProcessFactory().Start(command, new UIntPtr(0x20016), createdConsole, workingDirectory))
        using (var outputStream = new FileStream(outputPipe.ReadSide, FileAccess.Read))
        using (var writer = new StreamWriter(new FileStream(inputPipe.WriteSide, FileAccess.Write), new UTF8Encoding(false)))
        {
            Process = child;
            lock (consoleGate) console = createdConsole;
            lock (inputGate) input = writer;
            // ConPTY owns duplicate handles; retaining these parent ends prevents EOF.
            inputPipe.ReadSide.Dispose(); outputPipe.WriteSide.Dispose();
            TermProcIsStarted = true;
            if (System.Threading.Volatile.Read(ref stopRequested) != 0) child.Kill(true);
            var reader = Task.Run(() =>
            {
                using (var streamReader = new StreamReader(outputStream, Encoding.UTF8))
                {
                    var buffer = new char[4096]; int count;
                    while ((count = streamReader.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        var text = new string(buffer, 0, count);
                        lock (logGate) if (log != null) log.Append(text);
                        Emit(text);
                    }
                }
            });
            try
            {
                var ready = TermReady; if (ready != null) ready(this, EventArgs.Empty);
                child.WaitForExit();
            }
            finally
            {
                if (!child.HasExited) child.Kill(true);
                lock (consoleGate) console = null;
                createdConsole.Dispose();
                reader.GetAwaiter().GetResult();
                lock (inputGate) input = null;
            }
        }
    }
    private void Emit(string text) { var output = TerminalOutput; if (output != null) output(this, new TerminalOutputEventArgs(text)); }
    public string GetConsoleText()
    {
        lock (logGate) return log == null ? "" : Regex.Replace(log.ToString(), "\\x1B\\[[0-?]*[ -/]*[@-~]", "");
    }
    public void Resize(int columns, int rows)
    {
        lock (consoleGate) if (console != null) console.Resize(Math.Max(2, columns), Math.Max(2, rows));
    }
    public void Win32DirectInputMode(bool enabled) { Emit(enabled ? "\x1b[?9001h" : "\x1b[?9001l"); }
    public void StopExternalTermOnly() { System.Threading.Interlocked.Exchange(ref stopRequested, 1); var child = Process; if (child != null && !child.HasExited) child.Kill(true); }
    public void CloseStdinToApp() { lock (inputGate) { if (input != null) input.Close(); input = null; } }
    void ITerminalConnection.Start() { }
    void ITerminalConnection.WriteInput(string data)
    {
        lock (inputGate)
        {
            if (input == null) return;
            try { input.Write(data); input.Flush(); } catch (IOException) { }
        }
    }
    void ITerminalConnection.Resize(uint rows, uint columns) { Resize((int)columns, (int)rows); }
    void ITerminalConnection.Close() { StopExternalTermOnly(); }
}
