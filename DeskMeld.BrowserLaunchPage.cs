using System;
using System.IO;
using System.Text;

// Give each Chromium app window an identifiable title before it opens the real page.
internal sealed class BrowserLaunchPage : IDisposable
{
    private readonly string directory;
    public readonly string Title = "DeskMeld-" + Guid.NewGuid().ToString("N");
    public readonly string Address;

    public BrowserLaunchPage(string url)
    {
        directory = Path.Combine(Path.GetTempPath(), Title);
        var path = Path.Combine(directory, "launch.html");
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(path, "<!doctype html><meta charset=utf-8><title>" + Title + @"</title>
<style>html { background: #0c0c0c; }</style>
<script>
let attempt = 0;
const expires = Date.now() + 150000;
function waitForMount() {
    if (Date.now() >= expires) { window.close(); return; }
    const script = document.createElement('script');
    script.src = 'ready.js?v=' + ++attempt;
    script.onerror = () => {
        script.remove();
        setTimeout(waitForMount, 150);
    };
    script.onload = () => {
        const destination = new TextDecoder().decode(Uint8Array.from(atob(location.hash.slice(1)), c => c.charCodeAt(0)));
        location.replace(destination);
    };
    document.head.appendChild(script);
}
waitForMount();
</script>");
            // Keep the destination out of the temporary files, including for private panes.
            Address = new Uri(path).AbsoluteUri + "#" + Convert.ToBase64String(Encoding.UTF8.GetBytes(url));
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void AllowNavigation()
    {
        using (File.Create(Path.Combine(directory, "ready.js"))) { }
    }

    public bool MatchesWindowTitle(string title)
    {
        // Chromium can put the file path in the caption before parsing <title>.
        return title.StartsWith(Title, StringComparison.Ordinal) ||
            title.Replace('\\', '/').IndexOf("/" + Title + "/launch.html", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public void Dispose()
    {
        try { Directory.Delete(directory, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
