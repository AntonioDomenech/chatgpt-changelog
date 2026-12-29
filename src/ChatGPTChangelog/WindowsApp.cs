using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;

namespace ChatGPTChangelog;

internal static partial class WindowsApp
{
    const string Family = "OpenAI.Codex_2p2nqsd0c76g0";
    const int InsufficientBuffer = 122;
    const string Channel = "Microsoft-Windows-AppXDeploymentServer/Operational";

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial int GetPackagesByPackageFamily(string family, ref uint count,
        char** names, ref uint length, char* buffer);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial int GetPackagePathByFullName(string name, ref uint length, char* path);

    internal static Version? BuildNumber(string? package)
    {
        if (package == null) return null;
        var parts = package.Split('_');
        return parts.Length == 5 && parts[0] + "_" + parts[4] == Family &&
               Version.TryParse(parts[1], out var version) ? version : null;
    }

    public static unsafe Installation Detect()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Auto-detection needs Windows.");
        uint count = 0, length = 0;
        var error = GetPackagesByPackageFamily(Family, ref count, null, ref length, null);
        const string missing = "Could not locate the ChatGPT desktop app for this user. Install or update it from Microsoft Store and try again.";
        if (error != InsufficientBuffer || count == 0 || count > 256 || length > 65536)
            throw new InvalidOperationException(missing);
        var names = stackalloc char*[(int)count];
        fixed (char* buffer = new char[length])
        {
            if (GetPackagesByPackageFamily(Family, ref count, names, ref length, buffer) != 0)
                throw new InvalidOperationException("ChatGPT changed during discovery. Try again after the update.");
            var apps = new List<(Version Version, string Path)>();
            for (int i = 0; i < count; i++)
            {
                string name = new(names[i]);
                if (BuildNumber(name) is not { } version) continue;
                uint size = 0;
                if (GetPackagePathByFullName(name, ref size, null) != InsufficientBuffer || size > 32768) continue;
                fixed (char* path = new char[size])
                {
                    if (GetPackagePathByFullName(name, ref size, path) != 0) continue;
                    var folder = Path.Combine(new string(path), "app", "resources");
                    if (File.Exists(Path.Combine(folder, "app.asar"))) apps.Add((version, folder));
                }
            }
            if (apps.Count == 0) throw new InvalidOperationException(missing);
            var app = apps.MaxBy(a => a.Version);
            return new(app.Path, app.Version.ToString());
        }
    }

    // Optional evidence only. A deployment record is not proof of an install date.
    public static async Task<Deployment[]> RecentDeployments()
    {
        const string query = "*[System[(EventID=400) and TimeCreated[timediff(@SystemTime) <= 2592000000]] " +
            "and EventData[Data[@Name='PackageDisplayName']='ChatGPT' or Data[@Name='PackageDisplayName']='Codex']]";
        try
        {
            using var tool = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "wevtutil.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.Unicode,
                RedirectStandardError = true,
                ArgumentList = { "qe", Channel, "/q:" + query, "/rd:true", "/c:500", "/f:xml", "/e:Events", "/uni:true" }
            })!;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
            var stdout = tool.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderr = tool.StandardError.ReadToEndAsync(timeout.Token);
            try
            {
                await tool.WaitForExitAsync(timeout.Token);
                await stderr;
                return tool.ExitCode == 0 ? ParseEvents(await stdout) : [];
            }
            catch (OperationCanceledException)
            {
                if (!tool.HasExited) tool.Kill();
                return [];
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            System.ComponentModel.Win32Exception or System.Xml.XmlException or InvalidOperationException)
        {
            return [];
        }
    }

    internal static Deployment[] ParseEvents(string xml)
    {
        XNamespace ns = "http://schemas.microsoft.com/win/2004/08/events/event";
        var builds = new Dictionary<string, DateOnly>();
        foreach (var ev in XDocument.Parse(xml).Descendants(ns + "Event"))
        {
            var name = ev.Descendants(ns + "Data").FirstOrDefault(d => (string?)d.Attribute("Name") == "PackageFullName");
            var time = ev.Element(ns + "System")?.Element(ns + "TimeCreated")?.Attribute("SystemTime");
            if (BuildNumber(name?.Value) is not { } version || !DateTimeOffset.TryParse(time?.Value, out var stamp)) continue;
            var date = DateOnly.FromDateTime(stamp.LocalDateTime);
            var id = version.ToString();
            if (!builds.TryGetValue(id, out var prior) || date < prior) builds[id] = date;
        }
        return builds.Select(pair => new Deployment(pair.Key, pair.Value)).OrderByDescending(d => d.Date).ToArray();
    }
}
