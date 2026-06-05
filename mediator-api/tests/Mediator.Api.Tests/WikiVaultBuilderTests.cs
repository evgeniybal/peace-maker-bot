using System.IO.Compression;
using Mediator.Api.Services;

namespace Mediator.Api.Tests;

public class WikiVaultBuilderTests : IDisposable
{
    private readonly string _root;

    public WikiVaultBuilderTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"vault-test-{Guid.NewGuid()}");
        Directory.CreateDirectory(_root);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string MakeDir(string name, params (string relPath, string content)[] files)
    {
        var dir = Path.Combine(_root, name);
        Directory.CreateDirectory(dir);
        foreach (var (relPath, content) in files)
        {
            var full = Path.Combine(dir, relPath);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, content);
        }
        return dir;
    }

    private static List<string> EntryNames(MemoryStream ms)
    {
        ms.Position = 0;
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read, leaveOpen: true);
        return zip.Entries.Select(e => e.FullName).ToList();
    }

    private static string ReadEntry(MemoryStream ms, string name)
    {
        ms.Position = 0;
        using var zip = new ZipArchive(ms, ZipArchiveMode.Read, leaveOpen: true);
        using var reader = new StreamReader(zip.GetEntry(name)!.Open());
        return reader.ReadToEnd();
    }

    [Fact]
    public void Build_MapsPersonaAndSessions()
    {
        var persona = MakeDir("user-1", ("персона.md", "p"), ("паттерны/x.md", "x"));
        var sessions = MakeDir("rel-1", ("сессии/уборка/уборка-раунд-01.md", "r"), ("темы/t.md", "t"));
        using var ms = WikiVaultBuilder.Build(persona, sessions);
        var names = EntryNames(ms);
        Assert.Contains("персона/персона.md", names);
        Assert.Contains("персона/паттерны/x.md", names);
        Assert.Contains("пара/сессии/уборка/уборка-раунд-01.md", names);
        Assert.Contains("пара/темы/t.md", names);
        Assert.Contains("_index.md", names);
    }

    [Fact]
    public void Build_IndexLinksPersonaAndRounds()
    {
        var persona = MakeDir("user-2", ("персона.md", "p"));
        var sessions = MakeDir("rel-2",
            ("сессии/уборка/уборка-раунд-01.md", "r1"), ("сессии/уборка/уборка-раунд-02.md", "r2"));
        using var ms = WikiVaultBuilder.Build(persona, sessions);
        var index = ReadEntry(ms, "_index.md");
        Assert.Contains("[[персона]]", index);
        Assert.Contains("[[уборка-раунд-01]]", index);
        Assert.Contains("[[уборка-раунд-02]]", index);
    }

    [Fact]
    public void Build_ExcludesArchived()
    {
        var persona = MakeDir("user-3", ("паттерны/keep.md", "k"), ("archived/old.md", "o"));
        using var ms = WikiVaultBuilder.Build(persona, null);
        var names = EntryNames(ms);
        Assert.Contains("персона/паттерны/keep.md", names);
        Assert.DoesNotContain(names, n => n.Contains("archived"));
    }

    [Fact]
    public void Build_PersonaOnly_NoSessionsEntries()
    {
        var persona = MakeDir("user-4", ("персона.md", "p"));
        using var ms = WikiVaultBuilder.Build(persona, null);
        var names = EntryNames(ms);
        Assert.DoesNotContain(names, n => n.StartsWith("пара/"));
        Assert.Contains("_index.md", names);
    }
}
