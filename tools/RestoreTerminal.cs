using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;

internal static class RestoreTerminal
{
    private sealed class Package
    {
        public string Id, Version, Hash; public string[][] Files;
        public Package(string id, string version, string hash, string[][] files) { Id = id; Version = version; Hash = hash; Files = files; }
    }
    private static int Main(string[] args)
    {
        try
        {
            var root = Path.GetFullPath(args.Length == 0 ? "." : args[0]);
            var cache = Path.Combine(root, ".packages"); var runtime = Path.Combine(root, "runtime");
            Directory.CreateDirectory(cache); Directory.CreateDirectory(runtime);
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            var packages = new[] {
                new Package("easywindowsterminalcontrol", "1.0.38", "aWth2SqkSw0mnlK1QFzxHNi5zm1Ivett6ItAuoekF5aJeUGyEKhxqJzIEiI6inhnjnfqzGVf4MztN39I0dTwTg==", new[] { new[] { "lib/net472/EasyWindowsTerminalControl.dll", "EasyWindowsTerminalControl.dll" } }),
            new Package("ci.microsoft.terminal.wpf", "1.25.260303002", "dQ8sGT/vD8Gvc01J1Y7Xmf/xb+kLDtkHqrhPgY+Mr11ojIG3mCNCyQ0h0K53MdQF4h28Wid7xprReLYUC2xlKQ==", new[] { new[] { "lib/net472/Microsoft.Terminal.Wpf.dll", "Microsoft.Terminal.Wpf.dll" }, new[] { "runtimes/win-x64/native/Microsoft.Terminal.Control.dll", "Microsoft.Terminal.Control.dll" } }),
            new Package("microsoft.windows.console.conpty", "1.24.260710001", "OKMRdAbPiFfqRAid/FJpjuL+ijMGA/JzWKYY4JdJsZ+RuZrwuRMFwOEI+mnEEjexid7hfGupMzA8ANcOQsoYDw==", new[] { new[] { "runtimes/win-x64/native/conpty.dll", "conpty.dll" }, new[] { "build/native/runtimes/x64/OpenConsole.exe", "OpenConsole.exe" } }),
            new Package("system.memory", "4.6.3", "NXcNYlWoXe5cz9sb8Huo6x2dCZVYkhwKtgE00n/MoI8V4ZI/7/t+EI5bOhQFlZfFjjqM8+U6prjU/aARt7H/tA==", new[] { new[] { "lib/net462/System.Memory.dll", "System.Memory.dll" } }),
            new Package("system.buffers", "4.6.1", "qve/dFwECwehSWlZmpkrrlIeATCvo/Hw2koyMrUVcDBy5gXAQrnwX8pHEoqgj8DgkrWuWW1DrQbFqoMbo+Fvrg==", new[] { new[] { "lib/net462/System.Buffers.dll", "System.Buffers.dll" } }),
            new Package("system.numerics.vectors", "4.6.1", "/rkvpUeUPlCY/2qYVQKiUsj5IKaXZcy2+SQAGAfemAdyEF5AgIgYOFNSTMWDXo09JWFX9HB+wV1yCyi2Mwi3TA==", new[] { new[] { "lib/net462/System.Numerics.Vectors.dll", "System.Numerics.Vectors.dll" } }),
            new Package("system.runtime.compilerservices.unsafe", "6.1.2", "t2aXWJZBkAkRrTOnw31OBELKEVSDD5YvC3O5dXaHFsR66/nRTKm1y3Iq6NwFI5u5IlKrWYfdan66V+GKKkY8hQ==", new[] { new[] { "lib/net462/System.Runtime.CompilerServices.Unsafe.dll", "System.Runtime.CompilerServices.Unsafe.dll" } })
            };
            foreach (var package in packages)
            {
                var archive = Path.Combine(cache, package.Id + "." + package.Version + ".nupkg");
                if (!File.Exists(archive) || !Check(archive, package.Hash))
                {
                    Console.WriteLine("Downloading " + package.Id + " " + package.Version);
                    var temporary = archive + ".tmp";
                    try
                    {
                        using (var client = new WebClient()) client.DownloadFile("https://api.nuget.org/v3-flatcontainer/" + package.Id + "/" + package.Version + "/" + package.Id + "." + package.Version + ".nupkg", temporary);
                        if (!Check(temporary, package.Hash)) throw new InvalidDataException("Package checksum mismatch: " + package.Id);
                        File.Copy(temporary, archive, true);
                    }
                    finally { if (File.Exists(temporary)) File.Delete(temporary); }
                }
                using (var zip = ZipFile.OpenRead(archive))
                {
                    foreach (var pair in package.Files)
                    {
                        ZipArchiveEntry match = null;
                        foreach (var entry in zip.Entries) if (entry.FullName.Replace('\\', '/') == pair[0]) { match = entry; break; }
                        if (match == null) throw new InvalidDataException("Package entry missing: " + pair[0]);
                        using (var input = match.Open()) using (var buffer = new MemoryStream())
                        {
                            input.CopyTo(buffer); var data = buffer.ToArray(); var target = Path.Combine(runtime, pair[1]);
                            bool same = false;
                            if (File.Exists(target))
                            {
                                var current = File.ReadAllBytes(target); same = current.Length == data.Length;
                                for (int index = 0; same && index < data.Length; index++) if (current[index] != data[index]) same = false;
                            }
                            if (!same) File.WriteAllBytes(target, data);
                        }
                    }
                }
            }
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }
    }
    private static bool Check(string path, string expected)
    {
        using (var input = File.OpenRead(path)) using (var hash = SHA512.Create()) return Convert.ToBase64String(hash.ComputeHash(input)) == expected;
    }
}
