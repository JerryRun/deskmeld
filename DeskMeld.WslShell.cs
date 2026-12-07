using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

internal static class WslShell
{
    public const string Kind = "wsl";
    public const string Home = "~";
    private static readonly string Executable = Path.Combine(Environment.SystemDirectory, "wsl.exe");

    public static Task<string[]> ListDistributionsAsync()
    {
        return Task.Run(() =>
        {
            if (!File.Exists(Executable)) throw new InvalidOperationException("未找到 WSL。请先在 Windows 中安装 WSL 和 Linux 发行版。");
            using (var process = new Process())
            using (var output = new MemoryStream())
            {
                process.StartInfo = new ProcessStartInfo(Executable, "--list --quiet")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true
                };
                // Recent WSL versions support UTF-8. Boxed WSL can still return UTF-16LE.
                process.StartInfo.EnvironmentVariables["WSL_UTF8"] = "1";
                try { process.Start(); }
                catch (Win32Exception error) { throw new InvalidOperationException("无法启动 WSL。请检查 Windows 中的 WSL 安装。", error); }
                var read = process.StandardOutput.BaseStream.CopyToAsync(output);
                if (!process.WaitForExit(8000) || !read.Wait(1000))
                {
                    try { if (!process.HasExited) process.Kill(); }
                    catch (Win32Exception) { }
                    throw new TimeoutException("读取 WSL 发行版列表超时，请重启 DeskMeld 后重试。");
                }
                if (process.ExitCode != 0)
                    throw new InvalidOperationException("无法读取 WSL 发行版。请确认 WSL 已启用并已安装 Linux 发行版。");
                var bytes = output.ToArray();
                var text = Array.IndexOf(bytes, (byte)0) >= 0 ? Encoding.Unicode.GetString(bytes) : Encoding.UTF8.GetString(bytes);
                var distributions = text.TrimStart('\uFEFF').Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(name => name.Trim()).Where(name => name.Length != 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (distributions.Length == 0)
                    throw new InvalidOperationException("尚未安装 WSL 发行版。");
                return distributions;
            }
        });
    }

    public static string BuildCommand(string distribution, string directory)
    {
        if (String.IsNullOrWhiteSpace(directory)) directory = Home;
        if (directory != Home && (!directory.StartsWith("/", StringComparison.Ordinal) || directory.IndexOfAny(new[] { '\0', '\r', '\n' }) >= 0))
            throw new ArgumentException("请输入 Linux 绝对路径，例如 /home/user，或用 ~ 打开主目录。");
        if (directory.Contains("\"")) throw new ArgumentException("WSL 工作目录不能包含双引号。");
        if (!String.IsNullOrEmpty(distribution) && (distribution.Any(Char.IsWhiteSpace) || distribution.IndexOfAny(new[] { '\0', '"' }) >= 0))
            throw new ArgumentException("此发行版名称无法作为 WSL 参数传递。");
        // wsl.exe parses its own flags. A quoted --distribution value is
        // treated as part of the name, while --cd accepts a quoted path with spaces.
        return "\"" + Executable + "\"" +
            (String.IsNullOrEmpty(distribution) ? "" : " --distribution " + distribution) +
            " --cd " + (directory.Any(Char.IsWhiteSpace) ? "\"" + directory + "\"" : directory);
    }
}
