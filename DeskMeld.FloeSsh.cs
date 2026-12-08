using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

internal sealed class SshAskPassServer : IDisposable
{
    public const string PipeEnvironment = "DESKMELD_ASKPASS_PIPE";
    private readonly string pipeName;
    private readonly byte[] password;
    private readonly CancellationTokenSource cancel = new CancellationTokenSource();
    private readonly Task listenTask;
    private int disposed;

    public SshAskPassServer(string password)
    {
        pipeName = "DeskMeld-AskPass-" + Guid.NewGuid().ToString("N");
        this.password = Encoding.UTF8.GetBytes(password ?? "");
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
        listenTask = Task.Run(() => Listen(security));
    }

    public string PipeName { get { return pipeName; } }

    private void Listen(PipeSecurity security)
    {
        while (!cancel.IsCancellationRequested)
        {
            using (var pipe = new NamedPipeServerStream(pipeName, PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security))
            using (cancel.Token.Register(pipe.Dispose))
            {
                try
                {
                    pipe.WaitForConnectionAsync(cancel.Token).GetAwaiter().GetResult();
                    pipe.Write(password, 0, password.Length);
                    pipe.Flush();
                }
                catch (OperationCanceledException) { if (!cancel.IsCancellationRequested) throw; }
                catch (ObjectDisposedException) { if (!cancel.IsCancellationRequested) throw; }
                catch (IOException) { }
            }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        cancel.Cancel();
        try { listenTask.Wait(3000); } catch (AggregateException) { }
        Array.Clear(password, 0, password.Length);
        cancel.Dispose();
    }
}

internal static class SshAskPassChannel
{
    public static bool IsInvocation
    {
        get { return !String.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(SshAskPassServer.PipeEnvironment)); }
    }

    public static int Run(string[] args)
    {
        var pipeName = Environment.GetEnvironmentVariable(SshAskPassServer.PipeEnvironment);
        if (String.IsNullOrWhiteSpace(pipeName)) return 1;
        var prompt = String.Join(" ", args ?? new string[0]).ToLowerInvariant();
        if (prompt.Contains("yes/no") || prompt.Contains("authenticity")) return 1;
        try
        {
            using (var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.In, PipeOptions.None))
            using (var response = new MemoryStream())
            {
                pipe.Connect(5000);
                pipe.CopyTo(response);
                var password = Encoding.UTF8.GetString(response.ToArray());
                using (var output = Console.OpenStandardOutput())
                {
                    var bytes = Encoding.UTF8.GetBytes(password + "\n");
                    output.Write(bytes, 0, bytes.Length);
                    output.Flush();
                }
            }
            return 0;
        }
        catch (Exception error)
        {
            try { Console.Error.WriteLine("DeskMeld AskPass: " + error.Message); } catch { }
            return 1;
        }
    }
}

internal sealed class FloeSshLaunch : IDisposable
{
    public string Command;
    public string WorkingDirectory;
    public SshAskPassServer AskPass;

    public void Dispose()
    {
        var askPass = AskPass;
        AskPass = null;
        if (askPass != null) askPass.Dispose();
    }
}

internal static class FloeSshLauncher
{
    public static FloeSshLaunch Prepare(string floeDirectory, FloeSshSession session)
    {
        if (session == null) throw new ArgumentException("Floe 会话不能为空。");
        var password = FloeSshSessions.DecryptPassword(floeDirectory, session);
        var askPass = String.IsNullOrEmpty(password) ? null : new SshAskPassServer(password);
        try
        {
            var shell = PreferredPowerShell();
            var args = BuildArguments(session);
            var script = WriteScript(session, askPass, args);
            return new FloeSshLaunch
            {
                AskPass = askPass,
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Command = "\"" + shell + "\" -NoLogo -NoExit -ExecutionPolicy Bypass -File \"" + script + "\"",
            };
        }
        catch
        {
            if (askPass != null) askPass.Dispose();
            throw;
        }
    }

    internal static List<string> BuildArguments(FloeSshSession session)
    {
        var args = new List<string> { "-o", "StrictHostKeyChecking=accept-new" };
        if (session.SSHKeepAlive)
        {
            var interval = session.ServerAliveInterval == 0 ? 60 : session.ServerAliveInterval;
            var count = session.ServerAliveCountMax == 0 ? 3 : session.ServerAliveCountMax;
            args.Add("-o"); args.Add("ServerAliveInterval=" + interval);
            args.Add("-o"); args.Add("ServerAliveCountMax=" + count);
        }
        if (session.Port != 22) { args.Add("-p"); args.Add(session.Port.ToString()); }
        if (!String.IsNullOrWhiteSpace(session.PrivateKey) && (session.AuthMethod == "key" || String.IsNullOrEmpty(session.AuthMethod)))
        {
            args.Add("-i");
            args.Add(session.PrivateKey);
        }
        args.Add(session.User + "@" + session.Host);
        return args;
    }

    internal static string WriteScript(FloeSshSession session, SshAskPassServer askPass, IEnumerable<string> sshArgs)
    {
        var directory = Path.Combine(AppConfiguration.DirectoryPath, "ssh");
        Directory.CreateDirectory(directory);
        RemoveStaleScripts(directory);
        var path = Path.Combine(directory, "ssh-" + Guid.NewGuid().ToString("N") + ".ps1");
        var script = new StringBuilder();
        script.Append("$ErrorActionPreference = 'Stop'\r\n");
        if (!String.IsNullOrWhiteSpace(session.Name))
        {
            script.Append("try { $Host.UI.RawUI.WindowTitle = '").Append(PowerShellSingleQuoted(session.Name)).Append("' } catch { }\r\n");
        }
        if (askPass != null)
        {
            script.Append("$env:SSH_ASKPASS = '").Append(PowerShellSingleQuoted(ApplicationExecutable())).Append("'\r\n");
            script.Append("$env:SSH_ASKPASS_REQUIRE = 'force'\r\n");
            script.Append("$env:DISPLAY = 'deskmeld'\r\n");
            script.Append("$env:").Append(SshAskPassServer.PipeEnvironment).Append(" = '").Append(PowerShellSingleQuoted(askPass.PipeName)).Append("'\r\n");
        }
        script.Append("$sshArgs = @(");
        var first = true;
        foreach (var arg in sshArgs)
        {
            if (!first) script.Append(", ");
            first = false;
            script.Append("'").Append(PowerShellSingleQuoted(arg)).Append("'");
        }
        script.Append(")\r\n");
        script.Append("try {\r\n");
        script.Append("  while ($true) {\r\n");
        script.Append("    & ssh.exe @sshArgs\r\n");
        script.Append("    $exitCode = $LASTEXITCODE\r\n");
        script.Append("    Write-Host ''\r\n");
        script.Append("    if ($exitCode -eq 0) { Write-Host 'SSH 会话已结束。' } else { Write-Host \"SSH 连接已断开或退出，退出码 $exitCode。\" }\r\n");
        script.Append("    Write-Host '按 R 立即重连；按 Enter、Esc 或其他键结束。' -NoNewline\r\n");
        script.Append("    $key = [Console]::ReadKey($true)\r\n");
        script.Append("    Write-Host ''\r\n");
        script.Append("    if ($key.Key -ne [ConsoleKey]::R) { break }\r\n");
        script.Append("  }\r\n");
        script.Append("} finally {\r\n");
        script.Append("  Remove-Item Env:\\SSH_ASKPASS -ErrorAction SilentlyContinue\r\n");
        script.Append("  Remove-Item Env:\\SSH_ASKPASS_REQUIRE -ErrorAction SilentlyContinue\r\n");
        script.Append("  Remove-Item Env:\\DISPLAY -ErrorAction SilentlyContinue\r\n");
        script.Append("  Remove-Item Env:\\").Append(SshAskPassServer.PipeEnvironment).Append(" -ErrorAction SilentlyContinue\r\n");
        script.Append("  Remove-Item -LiteralPath $PSCommandPath -Force -ErrorAction SilentlyContinue\r\n");
        script.Append("}\r\n");
        File.WriteAllText(path, script.ToString(), new UTF8Encoding(true));
        return path;
    }

    internal static string PreferredPowerShell()
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var directory in path.Split(new[] { Path.PathSeparator }, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = Path.Combine(directory.Trim().Trim('"'), "pwsh.exe");
                if (File.Exists(candidate)) return candidate;
            }
            catch { }
        }
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in new[] { "ProgramW6432", "ProgramFiles" })
        {
            var root = (Environment.GetEnvironmentVariable(name) ?? "").Trim();
            if (root == "" || !seen.Add(root)) continue;
            var candidate = Path.Combine(root, "PowerShell", "7", "pwsh.exe");
            if (File.Exists(candidate)) return candidate;
        }
        return TerminalLaunch.DefaultShell;
    }

    private static string ApplicationExecutable()
    {
        return Process.GetCurrentProcess().MainModule.FileName;
    }

    private static void RemoveStaleScripts(string directory)
    {
        try
        {
            foreach (var file in Directory.GetFiles(directory, "ssh-*.ps1"))
            {
                if (DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > TimeSpan.FromHours(24)) File.Delete(file);
            }
        }
        catch { }
    }

    private static string PowerShellSingleQuoted(string value)
    {
        return (value ?? "").Replace("'", "''");
    }
}
