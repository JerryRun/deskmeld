using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

internal sealed class TerminalLaunch
{
    public const string Option = "--open-terminal";
    public const string HostOption = "--terminal-host";
    public const int InvalidArguments = 2, HostUnavailable = 3, OpenFailed = 4;
    public readonly string Placement, Title, WorkingDirectory, Command;

    private TerminalLaunch(string placement, string title, string directory, string command)
    {
        Placement = placement;
        Title = String.IsNullOrWhiteSpace(title) ? "PowerShell" : title;
        WorkingDirectory = directory;
        Command = command;
    }

    public static string DefaultShell
    {
        get { return Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"); }
    }

    public static TerminalLaunch Parse(string[] args)
    {
        if (args.Length != 6 || args[0] != Option ||
            (args[1] != "new-tab" && args[1] != "split-right" && args[1] != "split-down"))
            throw new ArgumentException("Invalid terminal request.");
        var directory = args[3].Length == 0 ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : args[3];
        if (!IsAbsolutePath(directory) || !Directory.Exists(directory)) throw new ArgumentException("Working directory does not exist.");

        var shell = args[4];
        if (String.Equals(shell, "powershell.exe", StringComparison.OrdinalIgnoreCase)) shell = DefaultShell;
        var shellName = Path.GetFileName(shell);
        if (!IsAbsolutePath(shell) || !File.Exists(shell) ||
            (!String.Equals(shellName, "pwsh.exe", StringComparison.OrdinalIgnoreCase) && !String.Equals(shellName, "powershell.exe", StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("PowerShell executable does not exist.");
        var command = "\"" + shell + "\" -NoLogo";
        var script = args[5];
        if (script.Length > 0)
        {
            if (!IsAbsolutePath(script) || !String.Equals(Path.GetExtension(script), ".ps1", StringComparison.OrdinalIgnoreCase) || !File.Exists(script))
                throw new ArgumentException("PowerShell script does not exist.");
            command += " -NoExit -ExecutionPolicy Bypass -File \"" + script + "\"";
        }
        return new TerminalLaunch(args[1], args[2], directory, command);
    }

    private static bool IsAbsolutePath(string path)
    {
        var root = Path.GetPathRoot(path);
        return !String.IsNullOrEmpty(root) && root.Length > 2;
    }
}

internal static class TerminalLaunchChannel
{
    private const byte Protocol = 1;
    private static readonly SecurityIdentifier User = WindowsIdentity.GetCurrent().User;
    private static readonly string Name = "DeskMeld-Terminal-" + Process.GetCurrentProcess().SessionId + "-" + User.Value;
    public static string MutexName { get { return "Local\\" + Name; } }

    public static int Forward(string[] args)
    {
        try { TerminalLaunch.Parse(args); }
        catch (ArgumentException) { return TerminalLaunch.InvalidArguments; }
        catch (NotSupportedException) { return TerminalLaunch.InvalidArguments; }

        try
        {
            using (var pipe = new NamedPipeClientStream(".", Name, PipeDirection.InOut, PipeOptions.Asynchronous))
            {
                try { pipe.Connect(200); }
                catch (TimeoutException)
                {
                    using (Process.Start(new ProcessStartInfo
                    {
                        FileName = System.Windows.Forms.Application.ExecutablePath,
                        Arguments = TerminalLaunch.HostOption,
                        UseShellExecute = false,
                    })) { }
                    pipe.Connect(8000);
                }
                using (var writer = new BinaryWriter(pipe, Encoding.UTF8, true))
                {
                    writer.Write(Protocol);
                    for (int i = 1; i < args.Length; i++) writer.Write(args[i]);
                    writer.Flush();
                }
                var status = new byte[1];
                var read = pipe.ReadAsync(status, 0, 1);
                if (!read.Wait(4000) || read.Result != 1) return TerminalLaunch.HostUnavailable;
                return status[0];
            }
        }
        catch (Exception error)
        {
            Trace.WriteLine(error);
            return TerminalLaunch.HostUnavailable;
        }
    }

    public static async Task Listen(Func<TerminalLaunch, Task<int>> open, CancellationToken token)
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        security.AddAccessRule(new PipeAccessRule(User, PipeAccessRights.FullControl, AccessControlType.Allow));
        while (!token.IsCancellationRequested)
        {
            using (var pipe = new NamedPipeServerStream(Name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security))
            using (token.Register(pipe.Dispose))
            {
                try
                {
                    await pipe.WaitForConnectionAsync(token).ConfigureAwait(false);
                    var args = new string[6];
                    args[0] = TerminalLaunch.Option;
                    using (var reader = new BinaryReader(pipe, Encoding.UTF8, true))
                    {
                        if (reader.ReadByte() != Protocol) continue;
                        for (int i = 1; i < args.Length; i++) args[i] = reader.ReadString();
                    }
                    TerminalLaunch request;
                    try { request = TerminalLaunch.Parse(args); }
                    catch (ArgumentException) { pipe.WriteByte(TerminalLaunch.InvalidArguments); continue; }
                    catch (NotSupportedException) { pipe.WriteByte(TerminalLaunch.InvalidArguments); continue; }
                    var status = await open(request).ConfigureAwait(false);
                    pipe.WriteByte((byte)status);
                    pipe.Flush();
                }
                catch (IOException) { }
                catch (ObjectDisposedException) { if (!token.IsCancellationRequested) throw; }
                catch (OperationCanceledException) { if (!token.IsCancellationRequested) throw; }
            }
        }
    }
}
