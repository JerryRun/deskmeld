using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

internal sealed class BrowserBookmarkNode
{
    public string Name { get; private set; }
    public string Url { get; private set; }
    public string Payload { get; set; }
    public List<BrowserBookmarkNode> Children { get; private set; }
    public bool IsFolder { get { return Url == null; } }

    public BrowserBookmarkNode(string name, string url)
    {
        Name = name ?? ""; Url = url; Children = new List<BrowserBookmarkNode>();
    }
}

internal static class BrowserBookmarks
{
    private static readonly string[] RootNames = { "bookmark_bar", "other", "synced" };
    private sealed class CacheEntry
    {
        public string Stamp;
        public List<BrowserBookmarkNode> Roots;
    }
    private sealed class ProfileSet
    {
        public string[] Directories;
        public string[] Files;
        public string Stamp;
    }
    private static readonly object cacheGate = new object();
    private static readonly Dictionary<string, CacheEntry> cache = new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);

    public static List<BrowserBookmarkNode> Load(string browserKind)
    {
        return LoadFrom(UserDataPath(browserKind), browserKind);
    }

    public static List<BrowserBookmarkNode> TryGetCached(string browserKind)
    {
        return TryGetCachedFrom(UserDataPath(browserKind), browserKind);
    }

    internal static List<BrowserBookmarkNode> LoadFrom(string userData, string cacheKey)
    {
        try
        {
            var profiles = DiscoverProfiles(userData);
            if (profiles == null)
            {
                lock (cacheGate) cache.Remove(cacheKey);
                return new List<BrowserBookmarkNode>();
            }
            lock (cacheGate)
            {
                CacheEntry cached;
                if (cache.TryGetValue(cacheKey, out cached) && cached.Stamp == profiles.Stamp) return cached.Roots;
            }

            var result = new List<BrowserBookmarkNode>();
            var multipleProfiles = profiles.Files.Length > 1;
            for (var index = 0; index < profiles.Files.Length; index++)
            {
                List<BrowserBookmarkNode> roots;
                try { roots = ParseProfile(File.ReadAllText(profiles.Files[index])); }
                catch { continue; }
                if (roots.Count == 0) continue;
                if (multipleProfiles)
                {
                    var profileNode = new BrowserBookmarkNode(ProfileName(Path.GetFileName(profiles.Directories[index])), null);
                    profileNode.Children.AddRange(roots);
                    result.Add(profileNode);
                }
                else result.AddRange(roots);
            }
            lock (cacheGate) cache[cacheKey] = new CacheEntry { Stamp = profiles.Stamp, Roots = result };
            return result;
        }
        catch { return new List<BrowserBookmarkNode>(); }
    }

    internal static List<BrowserBookmarkNode> TryGetCachedFrom(string userData, string cacheKey)
    {
        var profiles = DiscoverProfiles(userData);
        if (profiles == null)
        {
            lock (cacheGate) cache.Remove(cacheKey);
            return null;
        }
        lock (cacheGate)
        {
            CacheEntry cached;
            return cache.TryGetValue(cacheKey, out cached) && cached.Stamp == profiles.Stamp ? cached.Roots : null;
        }
    }

    internal static void ClearCache()
    {
        lock (cacheGate) cache.Clear();
    }

    private static ProfileSet DiscoverProfiles(string userData)
    {
        try
        {
            if (!Directory.Exists(userData)) return null;
            var profiles = Directory.GetDirectories(userData)
                .Select(directory => new { Directory = directory, File = Path.Combine(directory, "Bookmarks") })
                .Where(profile => File.Exists(profile.File))
                .OrderBy(profile => String.Equals(Path.GetFileName(profile.Directory), "Default", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(profile => Path.GetFileName(profile.Directory), StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (profiles.Length == 0) return null;
            var files = profiles.Select(profile => profile.File).ToArray();
            return new ProfileSet { Directories = profiles.Select(profile => profile.Directory).ToArray(), Files = files, Stamp = BuildStamp(files) };
        }
        catch { return null; }
    }

    private static string BuildStamp(IEnumerable<string> files)
    {
        var stamp = new StringBuilder();
        foreach (var file in files)
        {
            var info = new FileInfo(file);
            stamp.Append(file).Append('|').Append(info.LastWriteTimeUtc.Ticks).Append('|').Append(info.Length).Append('\n');
        }
        return stamp.ToString();
    }

    internal static List<BrowserBookmarkNode> ParseProfile(string json)
    {
        var result = new List<BrowserBookmarkNode>();
        var root = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue }.DeserializeObject(json) as Dictionary<string, object>;
        var roots = Get(root, "roots") as Dictionary<string, object>;
        if (roots == null) return result;
        foreach (var key in RootNames)
        {
            var parsed = ParseNode(Get(roots, key) as Dictionary<string, object>);
            if (parsed == null) continue;
            if (parsed.IsFolder && parsed.Children.Count == 0 && String.IsNullOrWhiteSpace(parsed.Name)) continue;
            result.Add(parsed);
        }
        return result;
    }

    private static BrowserBookmarkNode ParseNode(Dictionary<string, object> node)
    {
        if (node == null) return null;
        var type = Convert.ToString(Get(node, "type"));
        var name = Convert.ToString(Get(node, "name")) ?? "";
        var url = Convert.ToString(Get(node, "url"));
        if (String.Equals(type, "url", StringComparison.OrdinalIgnoreCase) || (!String.IsNullOrWhiteSpace(url) && !String.Equals(type, "folder", StringComparison.OrdinalIgnoreCase)))
        {
            if (String.IsNullOrWhiteSpace(url)) return null;
            return new BrowserBookmarkNode(name, url.Trim());
        }
        var folder = new BrowserBookmarkNode(name, null);
        var children = Get(node, "children") as object[];
        if (children != null)
        {
            foreach (var child in children.OfType<Dictionary<string, object>>())
            {
                var parsed = ParseNode(child);
                if (parsed != null) folder.Children.Add(parsed);
            }
        }
        return folder;
    }

    private static string UserDataPath(string browserKind)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return browserKind == "chrome"
            ? Path.Combine(local, "Google", "Chrome", "User Data")
            : Path.Combine(local, "Microsoft", "Edge", "User Data");
    }

    private static string ProfileName(string directoryName)
    {
        if (String.Equals(directoryName, "Default", StringComparison.OrdinalIgnoreCase)) return "默认";
        if (directoryName.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase)) return "个人资料 " + directoryName.Substring(8);
        return directoryName;
    }

    private static object Get(Dictionary<string, object> dictionary, string key)
    {
        object value;
        return dictionary != null && dictionary.TryGetValue(key, out value) ? value : null;
    }
}
