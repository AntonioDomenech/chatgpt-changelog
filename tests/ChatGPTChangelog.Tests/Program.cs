using System.Text;
using ChatGPTChangelog;
using ChatGPTChangelog.Tests;

if (args is ["--smoke", var executable])
{
    using var fixture = new Fixture();
    foreach (var build in new[] { 1, 2, 2 })
    {
        var snapshot = fixture.Make(build);
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            ArgumentList = { "--no-open", "--resources", fixture.Resources, "--build", snapshot.Build, "--output", fixture.Output }
        })!;
        if (!process.WaitForExit(30000))
        {
            process.Kill();
            throw new TimeoutException("Published executable timed out.");
        }
        Check(process.ExitCode == 0);
        var report = File.ReadAllText(fixture.Document);
        Has(report, build == 1 ? "First scan" : "Differences 8");
        if (build == 2)
        {
            Has(report, "Ctrl+Shift+J");
            Has(report, "Setting section changed");
            Has(report, "Keep draft");
        }
    }
    Check(Directory.GetFiles(Path.Combine(fixture.Output, ".snapshots"), "*.gz").Length == 2);
    Console.WriteLine("PASS  published executable, isolated baseline, update and repeat");
    return 0;
}

if (args is ["--example", var destination])
{
    using var fixture = new Fixture();
    var before = fixture.Make(1);
    var after = fixture.Make(2);
    using var output = new StreamWriter(destination, false, new UTF8Encoding(false)) { NewLine = "\n" };
    output.WriteLine("> **Fictional example.** Both builds, their settings, and every change below are synthetic.\n");
    Report.Write(output, [after, before], after);
    return 0;
}

int failures = 0, tests = 0;
void Test(string name, Action<Fixture> run)
{
    tests++;
    try
    {
        using var f = new Fixture();
        run(f);
        Console.WriteLine("PASS  " + name);
    }
    catch (Exception e)
    {
        failures++;
        Console.Error.WriteLine("FAIL  " + name + "\n" + e);
    }
}
static void Check(bool ok, string why = "Assertion failed")
{
    if (!ok) throw new Exception(why);
}
static void Has(string text, string expected) => Check(text.Contains(expected), "Missing " + expected);
static void Throws<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new Exception("Expected " + typeof(T).Name);
}

Test("reads packed scripts, skips non-code and deduplicates aliases", f =>
{
    var s = f.Make(1);
    Check(s.Archives["app.asar"].Scripts == 1);
    Check(s.Labels.Count == 107);
    Check(s.Settings["night-theme"] == new Setting("general", "settings.night"));
    Check(s.Labels["desktop/trayMenu.open"].Single() == "Open workspace");
});

Test("parses JS quote styles, escapes, variants and description fields", f =>
{
    var s = f.Make(1, """
        {id:"a.key",defaultMessage:"A\nB\u2019s\x21"}
        {id:'a.key',defaultMessage:'It\'s me'}
        {"id":"a.key","defaultMessage":"A\nB\u2019s\x21"}
        {id:`valid`, description:"hint", defaultMessage:`Smile \u{1F600}`}
        {id:"expr",defaultMessage:`Hello ${name}`}
        {id:"concat",defaultMessage:"Hello " + name}
        {id:"bad",defaultMessage:"\u{110000}"}
        """);
    Check(s.Labels["view/a.key"].SequenceEqual(["A\nB’s!", "It's me"]));
    Check(s.Labels["view/valid"].Single() == "Smile 😀");
    Check(!s.Labels.ContainsKey("view/expr") && !s.Labels.ContainsKey("view/concat") && !s.Labels.ContainsKey("view/bad"));
});

Test("uses desktop bindings and the non-Mac default branch", f =>
{
    var s = f.Make(1);
    Check(Format.Keys(s.Commands["openShelf"].Keys) == "Ctrl+J");
    Check(Format.Keys(s.Commands["sendNote"].Keys) == "Ctrl+Enter");
    Check(s.Commands["record"].Keys?.Length == 0);
});

Test("compares locations, groups, bindings, additions, removals and edits", f =>
{
    var a = f.Make(1);
    var b = f.Make(2);
    var diff = Compare.Between(a, b);
    Check(diff.Count == 8);
    Check(diff.Count(c => c.Kind == Kind.Added) == 2 && diff.Count(c => c.Kind == Kind.Removed) == 2);
    Check(diff.Single(c => c.Kind == Kind.Text).Before == "Save draft");
    Check(diff.Single(c => c.Kind == Kind.Group).After == "navigation");
    Has(diff.Single(c => c.Kind == Kind.Binding).After!, "Ctrl+Shift+J");
    Has(diff.Single(c => c.Kind == Kind.Section).After!, "Appearance");
    Check(Compare.PossibleMoves(a, b, diff).Single().Text == "My bookshelf");
});

Test("does not claim a match for repeated text", f =>
{
    var a = f.Make(1, "{id:'other',defaultMessage:'My bookshelf'}");
    var b = f.Make(2);
    Check(!Compare.PossibleMoves(a, b, Compare.Between(a, b)).Any());
});

Test("handles menu title and command registry changes", f =>
{
    var a = f.Make(1);
    var b = f.Make(1);
    b.Commands.Remove("record");
    b.Commands["added"] = new("Move up", null, []);
    b.Commands["openShelf"] = new("Open stack", "panels", ["Ctrl+J"]);
    b.Settings["another"] = new("appearance", null);
    b.Settings.Remove("night-theme");
    var diff = Compare.Between(a, b);
    Check(diff.Count == 5 && diff.Single(c => c.Kind == Kind.Menu).After == "Open stack");
});

Test("first run, repeat, same-version repack, cumulative history and regeneration", f =>
{
    using var guard = f.Store.Lock();
    f.Store.Update(f.Make(1));
    Has(File.ReadAllText(f.Document), "First scan");
    f.Store.Update(f.Make(1));
    Check(Directory.GetFiles(f.History, "*.gz").Length == 1);
    f.Store.Update(f.Make(2, version: "1.0.1.0"));
    Has(File.ReadAllText(f.Document), "Differences 8");
    f.Store.Update(f.Make(3));
    File.Delete(f.Document);
    f.Store.Update(f.Make(3));
    var text = File.ReadAllText(f.Document);
    Has(text, "Save for later");
    Has(text, "Earlier comparison");
    Has(text, "Save draft");
    Check(!text.Contains(f.Root) && Directory.GetFiles(f.History, "*.gz").Length == 3);
});

Test("setting details stay inside the matching object and hints do not create edits", f =>
{
    var snap = f.Make(1, """
        {section:"general",id:"general-notes",title:a.notes,description:t.z({id:"settings.general.notes.help",defaultMessage:"Keep notes"})}
        {section:"voice",id:"voice-enabled",title:a.enabled}
        {notes:{id:"settings.general.notes.label",defaultMessage:"Notes"},enabled:{id:"settings.billing.enabled",defaultMessage:"Billing"}}
        """);
    Check(snap.Settings["general-notes"].DescriptionId == "settings.general.notes.help");
    Check(snap.Settings["general-notes"].HintId == "settings.general.notes.label");
    Check(snap.Settings["voice-enabled"].HintId == null && snap.Settings["voice-enabled"].DescriptionId == null);
    var copy = f.Make(1);
    copy.Settings["night-theme"] = new Setting("general", "settings.night", null, "fake");
    Check(Compare.Between(f.Make(1), copy).Count == 0);
});

Test("version-only update does not invent interface changes", f =>
{
    using var guard = f.Store.Lock();
    f.Store.Update(f.Make(1));
    f.Store.Update(f.Make(1, version: "1.0.2.0"));
    Has(File.ReadAllText(f.Document), "No differences found");
});

Test("incomplete or damaged snapshots preserve the last document", f =>
{
    using var guard = f.Store.Lock();
    f.Store.Update(f.Make(1));
    var report = File.ReadAllText(f.Document);
    var bad = f.Make(2);
    bad.Archives.Remove("webview.asar");
    Throws<InvalidDataException>(() => f.Store.Update(bad));
    var lost = f.Make(2);
    lost.Archives["webview.asar"] = new("different", 1, 2);
    Throws<InvalidDataException>(() => f.Store.Update(lost));
    File.AppendAllText(Directory.GetFiles(f.History, "*.gz").Single(), "corrupt");
    Throws<InvalidDataException>(() => f.Store.Update(f.Make(2)));
    Check(report == File.ReadAllText(f.Document));
});

Test("refuses a missing or truncated archive and invalid offset", f =>
{
    f.Make(1);
    var path = Path.Combine(f.Resources, "webview.asar");
    File.Delete(path);
    Throws<InvalidDataException>(() => new Extract().Scan(new(f.Resources, "1.2"), [], DateTimeOffset.UtcNow));
    File.WriteAllBytes(path, [1, 2, 3]);
    Throws<EndOfStreamException>(() => Asar.Read(path, _ => { }));
    Fixture.Archive(path, "example", offset: 1000);
    Throws<InvalidDataException>(() => Asar.Read(path, _ => { }));
});

Test("protects an unrelated document and prevents concurrent writers", f =>
{
    using var guard = f.Store.Lock();
    Throws<IOException>(() => f.Store.Lock());
    File.WriteAllText(f.Document, "Mine");
    Throws<IOException>(() => f.Store.Update(f.Make(1)));
    Check(File.ReadAllText(f.Document) == "Mine");
});

Test("renders embedded Markdown and line breaks as data", f =>
{
    var text = Format.Code("``\n# header <img> \u202e");
    Check(text.StartsWith("``` ") && !text.Contains('\n') && !text.Contains('\u202e'));
    Has(text, @"\n# header");
});

Test("filters deployment evidence by package family and takes earliest day", f =>
{
    const string xml = """
        <Events xmlns="http://schemas.microsoft.com/win/2004/08/events/event">
          <Event><System><TimeCreated SystemTime="2026-01-07T12:00:00Z"/></System><EventData><Data Name="PackageFullName">OpenAI.Codex_1.2.3.4_x64__2p2nqsd0c76g0</Data></EventData></Event>
          <Event><System><TimeCreated SystemTime="2026-01-01T12:00:00Z"/></System><EventData><Data Name="PackageFullName">OpenAI.Codex_1.2.3.4_x64__2p2nqsd0c76g0</Data></EventData></Event>
          <Event><System><TimeCreated SystemTime="2026-01-03T12:00:00Z"/></System><EventData><Data Name="PackageFullName">Other_1.2.3.4_x64__someone</Data></EventData></Event>
        </Events>
        """;
    var result = WindowsApp.ParseEvents(xml).Single();
    Check(result.Build == "1.2.3.4" && result.Date == DateOnly.FromDateTime(DateTimeOffset.Parse("2026-01-01T12:00:00Z").LocalDateTime));
});
Console.WriteLine($"{tests - failures}/{tests} tests passed");
return failures == 0 ? 0 : 1;
