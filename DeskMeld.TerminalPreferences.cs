using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

internal static class TerminalPreferences
{
    public static Tuple<string, int> GetFont()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var paths = new[]
        {
            Path.Combine(local, "Packages", "Microsoft.WindowsTerminal_8wekyb3d8bbwe", "LocalState", "settings.json"),
            Path.Combine(local, "Microsoft", "Windows Terminal", "settings.json"),
            Path.Combine(local, "Packages", "Microsoft.WindowsTerminalPreview_8wekyb3d8bbwe", "LocalState", "settings.json")
        };
        foreach (var path in paths)
        {
            if (!File.Exists(path)) continue;
            try { return ReadFontSettings(File.ReadAllText(path)); }
            catch { }
        }
        return Tuple.Create("Cascadia Mono", 12);
    }
    internal static Tuple<string, int> ReadFontSettings(string json)
    {
        string face = "Cascadia Mono"; int size = 12;
        var root = new JavaScriptSerializer().DeserializeObject(RemoveComments(json)) as Dictionary<string, object>;
        var profiles = Get(root, "profiles") as Dictionary<string, object>;
        ReadFont(Get(profiles, "defaults") as Dictionary<string, object>, ref face, ref size);
        var entries = Get(profiles, "list") as object[] ?? new object[0];
        var list = entries.OfType<Dictionary<string, object>>().ToArray();
        // DeskMeld launches Windows PowerShell, even when Terminal's default is WSL,
        // cmd or PowerShell 7. Use that shell's overrides on top of profiles.defaults.
        var selected = Convert.ToString(Get(root, "defaultProfile"));
        var profile = list.FirstOrDefault(entry => IsWindowsPowerShell(entry) && String.Equals(Convert.ToString(Get(entry, "guid")), selected, StringComparison.OrdinalIgnoreCase))
            ?? list.FirstOrDefault(IsWindowsPowerShell);
        ReadFont(profile, ref face, ref size);
        return Tuple.Create(face, Math.Max(6, Math.Min(96, size)));
    }
    private static bool IsWindowsPowerShell(Dictionary<string, object> profile)
    {
        // This is the Windows Terminal built-in Windows PowerShell profile GUID.
        if (String.Equals(Convert.ToString(Get(profile, "guid")), "{61c54bbd-c2c6-5271-96e7-009a87ff44bf}", StringComparison.OrdinalIgnoreCase)) return true;
        if (String.Equals(Convert.ToString(Get(profile, "name")), "Windows PowerShell", StringComparison.OrdinalIgnoreCase)) return true;
        var command = Environment.ExpandEnvironmentVariables(Convert.ToString(Get(profile, "commandline")) ?? "").TrimStart();
        var executable = command.StartsWith("\"") ? command.Substring(1).Split('"')[0] : command.Split(' ')[0];
        executable = executable.Replace('\\', '/').Split('/').Last();
        return executable.Equals("powershell.exe", StringComparison.OrdinalIgnoreCase) || executable.Equals("powershell", StringComparison.OrdinalIgnoreCase);
    }
    private static object Get(Dictionary<string, object> dictionary, string key) { object value; return dictionary != null && dictionary.TryGetValue(key, out value) ? value : null; }
    private static void ReadFont(Dictionary<string, object> profile, ref string face, ref int size)
    {
        var font = Get(profile, "font") as Dictionary<string, object>;
        var nextFace = Convert.ToString(Get(font, "face") ?? Get(profile, "fontFace"));
        if (!String.IsNullOrWhiteSpace(nextFace)) face = nextFace;
        double nextSize;
        if (Double.TryParse(Convert.ToString(Get(font, "size") ?? Get(profile, "fontSize"), CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out nextSize)
            && !Double.IsNaN(nextSize) && !Double.IsInfinity(nextSize)) size = (int)Math.Round(Math.Max(6, Math.Min(96, nextSize)));
    }
    private static string RemoveComments(string json)
    {
        // JSONC allows comments and trailing commas. Scan outside strings so URLs,
        // escaped quotes and paths in unrelated settings remain intact.
        var clean = new StringBuilder(); bool quoted = false, escaped = false;
        for (int i = 0; i < json.Length; i++)
        {
            char c = json[i];
            if (quoted)
            {
                clean.Append(c);
                if (escaped) escaped = false;
                else if (c == '\\') escaped = true;
                else if (c == '"') quoted = false;
                continue;
            }
            if (c == '"') { quoted = true; clean.Append(c); continue; }
            if (c == '/' && i + 1 < json.Length && json[i + 1] == '/')
            {
                while (i + 1 < json.Length && json[i + 1] != '\n' && json[i + 1] != '\r') i++;
                clean.Append(' '); continue;
            }
            if (c == '/' && i + 1 < json.Length && json[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < json.Length && !(json[i] == '*' && json[i + 1] == '/')) i++;
                i++; clean.Append(' '); continue;
            }
            clean.Append(c);
        }
        var input = clean.ToString(); clean.Clear(); quoted = escaped = false;
        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];
            if (!quoted && c == ',')
            {
                int next = i + 1; while (next < input.Length && Char.IsWhiteSpace(input[next])) next++;
                if (next < input.Length && (input[next] == '}' || input[next] == ']')) continue;
            }
            clean.Append(c);
            if (escaped) escaped = false;
            else if (quoted && c == '\\') escaped = true;
            else if (c == '"') quoted = !quoted;
        }
        return clean.ToString();
    }
}
