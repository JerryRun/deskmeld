using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

internal sealed class FloeSshSession
{
    public string ID;
    public string Name;
    public string Protocol;
    public string Host;
    public int Port;
    public string User;
    public string AuthMethod;
    public string Secret;
    public string PrivateKey;
    public string Group;
    public bool SSHKeepAlive;
    public int ServerAliveInterval;
    public int ServerAliveCountMax;
    public bool TerminalAutoPassword;

    public string Endpoint { get { return User + "@" + Host + ":" + Port; } }
    public bool HasPassword { get { return !String.IsNullOrEmpty(Secret); } }
}

internal sealed class FloeSshSessionResult
{
    public readonly List<FloeSshSession> Sessions;
    public readonly bool ConfigFound;
    public readonly string Error;

    public FloeSshSessionResult(List<FloeSshSession> sessions, bool configFound, string error)
    {
        Sessions = sessions ?? new List<FloeSshSession>();
        ConfigFound = configFound;
        Error = error;
    }
}

internal static class FloeSshSessions
{
    private const string DefaultGroup = "我的会话";
    private sealed class CacheEntry
    {
        public string Stamp;
        public FloeSshSessionResult Result;
    }
#pragma warning disable 0649
    private sealed class SessionDto
    {
        public string id;
        public string name;
        public string protocol;
        public string host;
        public int port;
        public string user;
        public string auth_method;
        public string secret;
        public string private_key;
        public string group;
        public bool ssh_keep_alive;
        public int server_alive_interval;
        public int server_alive_count_max;
        public bool? terminal_auto_password;
    }
#pragma warning restore 0649
    private static readonly object cacheGate = new object();
    private static readonly Dictionary<string, CacheEntry> cache = new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);
    private static readonly JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue };

    public static string DefaultDirectory
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Floe"); }
    }

    public static FloeSshSessionResult TryGetCached(string directory)
    {
        directory = NormalizeDirectory(directory);
        var stamp = BuildStamp(directory);
        if (stamp == null)
        {
            lock (cacheGate) cache.Remove(directory);
            return null;
        }
        lock (cacheGate)
        {
            CacheEntry entry;
            return cache.TryGetValue(directory, out entry) && entry.Stamp == stamp ? entry.Result : null;
        }
    }

    public static FloeSshSessionResult LoadFrom(string directory)
    {
        directory = NormalizeDirectory(directory);
        var sessionsPath = Path.Combine(directory, "sessions.json");
        try
        {
            if (!File.Exists(sessionsPath))
            {
                lock (cacheGate) cache.Remove(directory);
                return new FloeSshSessionResult(new List<FloeSshSession>(), false, null);
            }
            var stamp = BuildStamp(directory);
            lock (cacheGate)
            {
                CacheEntry entry;
                if (stamp != null && cache.TryGetValue(directory, out entry) && entry.Stamp == stamp) return entry.Result;
            }

            var items = serializer.Deserialize<SessionDto[]>(File.ReadAllText(sessionsPath, Encoding.UTF8));
            var sessions = new List<FloeSshSession>();
            if (items != null)
            {
                foreach (var item in items)
                {
                    var session = Normalize(item);
                    if (session != null) sessions.Add(session);
                }
            }
            sessions.Sort(delegate(FloeSshSession left, FloeSshSession right)
            {
                var group = String.CompareOrdinal(left.Group, right.Group);
                return group != 0 ? group : StringComparer.OrdinalIgnoreCase.Compare(left.Name, right.Name);
            });
            var result = new FloeSshSessionResult(sessions, true, null);
            if (stamp != null) lock (cacheGate) cache[directory] = new CacheEntry { Stamp = stamp, Result = result };
            return result;
        }
        catch (Exception error)
        {
            lock (cacheGate) cache.Remove(directory);
            return new FloeSshSessionResult(new List<FloeSshSession>(), File.Exists(sessionsPath), "无法读取 Floe 会话配置：" + error.Message);
        }
    }

    internal static List<BrowserBookmarkNode> BuildTree(IEnumerable<FloeSshSession> sessions)
    {
        var roots = new List<BrowserBookmarkNode>();
        var groups = new Dictionary<string, BrowserBookmarkNode>(StringComparer.Ordinal);
        foreach (var session in sessions)
        {
            BrowserBookmarkNode group;
            if (!groups.TryGetValue(session.Group, out group))
            {
                group = new BrowserBookmarkNode(session.Group, null);
                groups[session.Group] = group;
                roots.Add(group);
            }
            group.Children.Add(new BrowserBookmarkNode(session.Name, session.Endpoint) { Payload = session.ID });
        }
        return roots;
    }

    public static string DecryptPassword(string directory, FloeSshSession session)
    {
        if (session == null || !session.TerminalAutoPassword || String.IsNullOrEmpty(session.Secret)) return "";
        var keyPath = Path.Combine(NormalizeDirectory(directory), "session.key");
        byte[] key;
        try { key = File.ReadAllBytes(keyPath); }
        catch (Exception error) { throw new InvalidOperationException("无法读取 Floe 的 session.key：" + error.Message, error); }
        if (key.Length != 32) throw new InvalidOperationException("Floe 的 session.key 长度无效。");
        try { return FloeSecretCipher.Decrypt(key, session.Secret); }
        finally { Array.Clear(key, 0, key.Length); }
    }

    internal static string DecryptPassword(byte[] key, string secret)
    {
        return FloeSecretCipher.Decrypt(key, secret);
    }

    internal static void ClearCache()
    {
        lock (cacheGate) cache.Clear();
    }

    private static FloeSshSession Normalize(SessionDto item)
    {
        if (item == null) return null;
        var protocol = (item.protocol ?? "").Trim().ToLowerInvariant();
        if (protocol != "sftp" || String.IsNullOrWhiteSpace(item.id)) return null;
        var host = (item.host ?? "").Trim();
        var user = (item.user ?? "").Trim();
        if (host == "" || user == "") return null;
        var privateKey = (item.private_key ?? "").Trim();
        var auth = (item.auth_method ?? "").Trim().ToLowerInvariant();
        if (auth != "password" && auth != "key") auth = privateKey != "" ? "key" : "password";
        return new FloeSshSession
        {
            ID = item.id.Trim(),
            Name = String.IsNullOrWhiteSpace(item.name) ? user + "@" + host : item.name.Trim(),
            Protocol = protocol,
            Host = host,
            Port = item.port > 0 ? item.port : 22,
            User = user,
            AuthMethod = auth,
            Secret = item.secret ?? "",
            PrivateKey = privateKey,
            Group = String.IsNullOrWhiteSpace(item.group) ? DefaultGroup : item.group.Trim(),
            SSHKeepAlive = item.ssh_keep_alive,
            ServerAliveInterval = item.server_alive_interval,
            ServerAliveCountMax = item.server_alive_count_max,
            TerminalAutoPassword = item.terminal_auto_password != false,
        };
    }

    private static string NormalizeDirectory(string directory)
    {
        if (String.IsNullOrWhiteSpace(directory)) directory = DefaultDirectory;
        try { return Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
        catch { return directory; }
    }

    private static string BuildStamp(string directory)
    {
        try
        {
            var sessionsPath = Path.Combine(directory, "sessions.json");
            if (!File.Exists(sessionsPath)) return null;
            var sessions = new FileInfo(sessionsPath);
            var keyPath = Path.Combine(directory, "session.key");
            var key = new FileInfo(keyPath);
            return sessionsPath + "|" + sessions.LastWriteTimeUtc.Ticks + "|" + sessions.Length + "|" + keyPath + "|" +
                (key.Exists ? key.LastWriteTimeUtc.Ticks + "|" + key.Length : "missing");
        }
        catch { return null; }
    }
}

internal static class FloeSecretCipher
{
    private const int BcryptAuthenticatedCipherModeInfoVersion = 1;
    private const int NonceSize = 12;
    private const int TagSize = 16;

    [StructLayout(LayoutKind.Sequential)]
    private struct AuthInfo
    {
        public int Size;
        public int Version;
        public IntPtr Nonce;
        public int NonceLength;
        public IntPtr AuthData;
        public int AuthDataLength;
        public IntPtr Tag;
        public int TagLength;
        public IntPtr MacContext;
        public int MacContextLength;
        public int AadLength;
        public long DataLength;
        public int Flags;
    }

    [DllImport("bcrypt.dll", CharSet = CharSet.Unicode)] private static extern int BCryptOpenAlgorithmProvider(out IntPtr algorithm, string id, string implementation, uint flags);
    [DllImport("bcrypt.dll", CharSet = CharSet.Unicode)] private static extern int BCryptSetProperty(IntPtr handle, string property, byte[] input, int inputLength, int flags);
    [DllImport("bcrypt.dll")] private static extern int BCryptGenerateSymmetricKey(IntPtr algorithm, out IntPtr key, IntPtr keyObject, int keyObjectLength, byte[] secret, int secretLength, uint flags);
    [DllImport("bcrypt.dll")] private static extern int BCryptDecrypt(IntPtr key, byte[] input, int inputLength, ref AuthInfo info, byte[] iv, int ivLength, byte[] output, int outputLength, out int resultLength, uint flags);
    [DllImport("bcrypt.dll")] private static extern int BCryptDestroyKey(IntPtr key);
    [DllImport("bcrypt.dll")] private static extern int BCryptCloseAlgorithmProvider(IntPtr algorithm, uint flags);

    public static string Decrypt(byte[] keyBytes, string encoded)
    {
        if (keyBytes == null || keyBytes.Length != 32) throw new InvalidOperationException("Floe 的 session.key 长度必须是 32 字节。");
        var data = DecodeBase64(encoded);
        if (data.Length < NonceSize + TagSize) throw new InvalidOperationException("Floe 保存的密码数据不完整。");

        var nonce = new byte[NonceSize];
        var tag = new byte[TagSize];
        var cipher = new byte[data.Length - NonceSize - TagSize];
        Buffer.BlockCopy(data, 0, nonce, 0, NonceSize);
        Buffer.BlockCopy(data, NonceSize, cipher, 0, cipher.Length);
        Buffer.BlockCopy(data, data.Length - TagSize, tag, 0, TagSize);
        var plain = new byte[cipher.Length];
        IntPtr algorithm = IntPtr.Zero, key = IntPtr.Zero;
        GCHandle noncePin = default(GCHandle), tagPin = default(GCHandle);
        try
        {
            Check(BCryptOpenAlgorithmProvider(out algorithm, "AES", null, 0), "打开 AES 算法");
            var mode = Encoding.Unicode.GetBytes("ChainingModeGCM\0");
            Check(BCryptSetProperty(algorithm, "ChainingMode", mode, mode.Length, 0), "设置 AES-GCM 模式");
            Check(BCryptGenerateSymmetricKey(algorithm, out key, IntPtr.Zero, 0, keyBytes, keyBytes.Length, 0), "生成 Floe 解密密钥");
            noncePin = GCHandle.Alloc(nonce, GCHandleType.Pinned);
            tagPin = GCHandle.Alloc(tag, GCHandleType.Pinned);
            var info = new AuthInfo
            {
                Size = Marshal.SizeOf(typeof(AuthInfo)),
                Version = BcryptAuthenticatedCipherModeInfoVersion,
                Nonce = noncePin.AddrOfPinnedObject(),
                NonceLength = nonce.Length,
                Tag = tagPin.AddrOfPinnedObject(),
                TagLength = tag.Length,
            };
            int result;
            Check(BCryptDecrypt(key, cipher, cipher.Length, ref info, null, 0, plain, plain.Length, out result, 0), "解密 Floe 保存的密码");
            if (result != plain.Length) throw new InvalidOperationException("Floe 保存的密码解密长度无效。");
            return Encoding.UTF8.GetString(plain, 0, result);
        }
        finally
        {
            if (noncePin.IsAllocated) noncePin.Free();
            if (tagPin.IsAllocated) tagPin.Free();
            if (key != IntPtr.Zero) BCryptDestroyKey(key);
            if (algorithm != IntPtr.Zero) BCryptCloseAlgorithmProvider(algorithm, 0);
            Array.Clear(data, 0, data.Length);
            Array.Clear(cipher, 0, cipher.Length);
            Array.Clear(tag, 0, tag.Length);
            Array.Clear(plain, 0, plain.Length);
        }
    }

    private static void Check(int status, string operation)
    {
        if (status != 0) throw new InvalidOperationException(operation + "失败（BCrypt 0x" + status.ToString("X8") + "）。");
    }

    private static byte[] DecodeBase64(string encoded)
    {
        var value = (encoded ?? "").Trim();
        if (value.Length == 0) throw new InvalidOperationException("Floe 保存的密码格式无效。");
        var remainder = value.Length % 4;
        if (remainder == 1) throw new InvalidOperationException("Floe 保存的密码格式无效。");
        if (remainder != 0) value += new string('=', 4 - remainder);
        try { return Convert.FromBase64String(value); }
        catch (FormatException error) { throw new InvalidOperationException("Floe 保存的密码格式无效。", error); }
    }
}
