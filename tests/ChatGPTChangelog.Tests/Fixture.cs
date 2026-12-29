using System.Text;
using System.Text.Json;
using ChatGPTChangelog;

namespace ChatGPTChangelog.Tests;

// Synthetic archives only. No ChatGPT binary, translation catalog or account needed.
internal sealed class Fixture : IDisposable
{
    public readonly string Root = Directory.CreateTempSubdirectory("changelog tests ").FullName;
    public string Resources => Path.Combine(Root, "sample resources");
    public string Output => Path.Combine(Root, "my report");
    public string History => Path.Combine(Root, "state");
    public Store Store => new(Output, History);
    public string Document => Path.Combine(Output, Store.FileName);

    public static void Archive(string file, string script, bool alias = false, int offset = 0)
    {
        var bytes = Encoding.UTF8.GetBytes(script);
        var member = new { size = bytes.Length, offset = offset.ToString() };
        var files = new Dictionary<string, object> { ["demo.js"] = member, ["ignored.txt"] = member };
        if (alias) files["same.js"] = member;
        var index = JsonSerializer.SerializeToUtf8Bytes(new { files = new { assets = new { files } } });
        var padded = (index.Length + 3) & ~3;
        using var writer = new BinaryWriter(File.Create(file));
        writer.Write(4);
        writer.Write(padded + 8);
        writer.Write(padded + 4);
        writer.Write(index.Length);
        writer.Write(index);
        writer.Write(new byte[padded - index.Length]);
        writer.Write(bytes);
    }

    public Snapshot Make(int revision, string extra = "", string? version = null)
    {
        Directory.CreateDirectory(Resources);
        var native = """
            const menu = {messageId:"trayMenu.open",defaultMessage:"Open workspace"};
            const shortcuts = [
              {...cmd("openShelf"),unifiedSearchGroupKey:"panels",browser:{defaultKeybindings:[{key:"Other"}]},
               electron:{menuTitle:"Open shelf",defaultKeybindings:[{key:"CmdOrCtrl+J"}]}},
              {id:"sendNote",electron:{menuTitle:"Send note",platformDefaultKeybindings:{macOS:[{key:"Command+S"}],default:[{key:"Ctrl+Enter"}]}}},
              {id:"record",electron:{menuTitle:"Record",platformDefaultKeybindings:{macOS:[{key:"Alt+A"}],default:[]}}}
            ];
            """;
        var view = """
            const a = {id:"settings.nav.general",defaultMessage:"General"};
            const b = {id:"settings.nav.appearance",defaultMessage:"Appearance"};
            const c = {section:"general",id:"night-theme",title:t.z({id:"settings.night",defaultMessage:"Night theme"})};
            const d = {id:"sidebar.save",defaultMessage:"Save draft"};
            const e = {id:"composer.legacy",defaultMessage:"Old option"};
            const f = {id:"sidebar.library",defaultMessage:"My bookshelf"};
            """;
        if (revision >= 2)
        {
            native = native.Replace("CmdOrCtrl+J", "Ctrl+Shift+J").Replace("panels", "navigation");
            view = view.Replace("section:\"general\"", "section:\"appearance\"")
                .Replace("Save draft", "Keep draft").Replace("composer.legacy", "composer.quick")
                .Replace("Old option", "Quick insert").Replace("sidebar.library", "home.library");
        }
        if (revision >= 3) view = view.Replace("Keep draft", "Save for later");
        for (int i = 0; i < 100; i++)
            view += "\n{id:\"filler." + i + "\",defaultMessage:\"Unchanged\"}";
        Archive(Path.Combine(Resources, "app.asar"), native, alias: true);
        Archive(Path.Combine(Resources, "webview.asar"), view + "\n" + extra);
        return new Extract().Scan(new(Resources, version ?? $"1.0.{revision}.0"), [],
            new DateTimeOffset(2026, 1, revision, 12, 0, 0, TimeSpan.Zero));
    }

    public void Dispose() => Directory.Delete(Root, recursive: true);
}
