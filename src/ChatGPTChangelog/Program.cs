using System.Diagnostics;
using System.Globalization;

namespace ChatGPTChangelog;

internal static class Program
{
    internal static readonly string Version = typeof(Program).Assembly.GetName().Version!.ToString(3);
    const string Usage = """
        ChatGPT Changelog for Windows (unofficial)

        Double-click to scan the installed app and select ChatGPT Changes.md in Explorer.
        No arguments required. Settings, conversations and account data are not read.

          --no-open                  Do not open File Explorer
          --output <directory>       Keep the report and a separate history in this folder
          --resources <directory>    Read a local app resources folder instead of auto-detection
          --build <version>          Numeric package version for --resources (requires --output)
          --help                     Show this help
          --version                  Show the tool version
          --licenses                 Show license and bundled runtime notices
        """;

    public static async Task<int> Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        if (args is ["--help"] or ["-h"]) { Console.WriteLine(Usage); return 0; }
        if (args is ["--version"]) { Console.WriteLine(Version); return 0; }
        if (args is ["--licenses"])
        {
            foreach (var name in new[] { "ProjectLicense", "RuntimeLicense", "RuntimeNotices" })
            {
                using var stream = typeof(Program).Assembly.GetManifestResourceStream(name);
                if (stream == null) continue;
                using var reader = new StreamReader(stream);
                Console.WriteLine(reader.ReadToEnd());
            }
            return 0;
        }
        bool open = true;
        string? output = null, resources = null, build = null;
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--no-open": open = false; break;
                    case "--output" when i + 1 < args.Length: output = Path.GetFullPath(args[++i]); break;
                    case "--resources" when i + 1 < args.Length: resources = Path.GetFullPath(args[++i]); break;
                    case "--build" when i + 1 < args.Length: build = args[++i]; break;
                    default: throw new ArgumentException(Usage);
                }
            }
            if ((build != null || resources != null) &&
                (resources == null || !System.Version.TryParse(build, out _) || output == null))
                throw new ArgumentException("Supply --resources, --build and --output together.");

            Console.WriteLine($"ChatGPT Changelog {Version}  |  Offline scan");
            var app = resources == null ? WindowsApp.Detect() : new Installation(resources, build!);
            var history = output == null ? KnownFolder(Environment.SpecialFolder.LocalApplicationData)
                                         : Path.Combine(output, ".snapshots");
            output ??= KnownFolder(Environment.SpecialFolder.MyDocuments);
            var store = new Store(output, history);
            using var guard = store.Lock();
            Console.WriteLine($"Reading ChatGPT {app.Build} ...");
            var events = resources == null ? WindowsApp.RecentDeployments() : Task.FromResult<Deployment[]>([]);
            var snapshot = new Extract().Scan(app, await events, DateTimeOffset.UtcNow);
            if (resources == null && WindowsApp.Detect() != app)
                throw new InvalidOperationException("ChatGPT updated during this scan. Please run again.");
            Console.WriteLine($"Text IDs {snapshot.Labels.Count:N0}  |  Settings entries {snapshot.Settings.Count:N0}  |  Commands {snapshot.Commands.Count:N0}");
            var report = store.Update(snapshot);
            Console.WriteLine("Saved " + report);
            if (open && OperatingSystem.IsWindows()) Reveal(report);
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("Could not complete the report. " + error.Message);
            Console.Error.WriteLine("Help: https://github.com/AntonioDomenech/chatgpt-changelog#troubleshooting");
            if (args.Length == 0 && !Console.IsInputRedirected)
            {
                Console.WriteLine("Press Enter to close.");
                Console.ReadLine();
            }
            return 1;
        }
    }

    static string KnownFolder(Environment.SpecialFolder folder)
    {
        var path = Environment.GetFolderPath(folder, Environment.SpecialFolderOption.Create);
        if (path.Length == 0) throw new DirectoryNotFoundException($"Windows could not find {folder}.");
        return Path.Combine(path, "ChatGPT Changelog");
    }

    static void Reveal(string report)
    {
        try
        {
            using var explorer = Process.Start(new ProcessStartInfo(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))
            {
                UseShellExecute = false,
                Arguments = "/select,\"" + report + "\""
            });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Console.WriteLine("Open the folder shown above to get your report.");
            if (!Console.IsInputRedirected) Console.ReadLine();
        }
    }
}
