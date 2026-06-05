using Mediator.Api.Services;
using System.Text.Json;

namespace Mediator.Api.Tests;

public class WikiGraphBuilderTests : IDisposable
{
    private readonly string _root;

    public WikiGraphBuilderTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"graph-test-{Guid.NewGuid()}");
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

    private static string Node(string type, string title, string body, params string[] links)
    {
        var content = $"---\ntype: {type}\ntags:\n  - t\nconfidence: high\n---\n# {title}\n{body}\n";
        if (links.Length > 0)
            content += string.Join(" ", links.Select(l => $"[[{l}]]")) + "\n";
        return content;
    }

    [Fact]
    public void Build_ParsesNodeMetadata()
    {
        var persona = MakeDir("u1",
            ("паттерны/избегание.md", Node("паттерн", "Избегание конфликта", "Тело.")));
        var graph = WikiGraphBuilder.Build(persona, null);
        var node = Assert.Single(graph.Nodes);
        Assert.Equal("избегание", node.Id);
        Assert.Equal("Избегание конфликта", node.Title);
        Assert.Equal("паттерн", node.Type);
        Assert.Equal("персона", node.Group);
    }

    [Fact]
    public void Build_FallsBackToFolderType_AndIdTitle_WithoutFrontmatterAndHeading()
    {
        var persona = MakeDir("u2", ("потребности/покой.md", "Просто текст без шапки.\n"));
        var graph = WikiGraphBuilder.Build(persona, null);
        var node = Assert.Single(graph.Nodes);
        Assert.Equal("потребности", node.Type);
        Assert.Equal("покой", node.Title);
    }

    [Fact]
    public void Build_StripsFrontmatterAndTrailingLinksFromContent()
    {
        var persona = MakeDir("u3",
            ("паттерны/x.md", Node("паттерн", "X", "Абзац с [[инлайн]] ссылкой.", "цель")),
            ("паттерны/цель.md", Node("паттерн", "Цель", "Т.")));
        var graph = WikiGraphBuilder.Build(persona, null);
        var node = graph.Nodes.Single(n => n.Id == "x");
        Assert.DoesNotContain("type:", node.Content);
        Assert.DoesNotContain("---", node.Content);
        Assert.StartsWith("# X", node.Content);
        Assert.Contains("[[инлайн]]", node.Content);          // inline links stay in body
        Assert.DoesNotContain("\n[[цель]]", node.Content);    // trailing link line stripped
    }

    [Fact]
    public void Build_ExtractsLinks_AndDropsBrokenAndDuplicates()
    {
        var persona = MakeDir("u4",
            ("паттерны/a.md", Node("паттерн", "A", "Тоже [[b]] в теле.", "b", "b", "несуществует")),
            ("паттерны/b.md", Node("паттерн", "B", "Т.")));
        var graph = WikiGraphBuilder.Build(persona, null);
        var link = Assert.Single(graph.Links);
        Assert.Equal("a", link.Source);
        Assert.Equal("b", link.Target);
    }

    [Fact]
    public void Build_ExcludesArchived()
    {
        var persona = MakeDir("u5",
            ("паттерны/keep.md", Node("паттерн", "Keep", "Т.")),
            ("archived/old.md", Node("паттерн", "Old", "Т.")));
        var graph = WikiGraphBuilder.Build(persona, null);
        Assert.Single(graph.Nodes);
        Assert.Equal("keep", graph.Nodes[0].Id);
    }

    [Fact]
    public void Build_MergesPersonaAndProject_WithCrossLinks()
    {
        var persona = MakeDir("u6", ("паттерны/избегание.md", Node("паттерн", "Избегание", "Т.")));
        var project = MakeDir("p6",
            ("сессии/уборка/уборка-раунд-01.md", Node("раунд", "Раунд 1", "Т.", "избегание")));
        var graph = WikiGraphBuilder.Build(persona, project);
        Assert.Equal(2, graph.Nodes.Count);
        Assert.Equal("персона", graph.Nodes.Single(n => n.Id == "избегание").Group);
        Assert.Equal("пара", graph.Nodes.Single(n => n.Id == "уборка-раунд-01").Group);
        var link = Assert.Single(graph.Links);
        Assert.Equal("уборка-раунд-01", link.Source);
        Assert.Equal("избегание", link.Target);
    }

    [Fact]
    public void Build_DuplicateFilenameAcrossWikis_FirstWins()
    {
        var persona = MakeDir("u7", ("паттерны/тема.md", Node("паттерн", "Из персоны", "Т.")));
        var project = MakeDir("p7", ("темы/тема.md", Node("тема", "Из пары", "Т.")));
        var graph = WikiGraphBuilder.Build(persona, project);
        var node = Assert.Single(graph.Nodes);
        Assert.Equal("персона", node.Group);
    }

    // Pins the wire contract: ASP.NET Core MVC serializes with
    // JsonSerializerDefaults.Web (camelCase). The web client and
    // react-force-graph-2d rely on lowercase nodes/links/id/source/target.
    [Fact]
    public void WikiGraph_SerializesCamelCase_WithWebDefaults()
    {
        var graph = new WikiGraph(
            new[] { new WikiGraphNode("узел", "Узел", "паттерн", "персона", "тело") },
            new[] { new WikiGraphLink("узел", "другой") });
        var json = JsonSerializer.Serialize(graph, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Contains("\"nodes\":", json);
        Assert.Contains("\"links\":", json);
        Assert.Contains("\"id\":", json);
        Assert.Contains("\"title\":", json);
        Assert.Contains("\"type\":", json);
        Assert.Contains("\"group\":", json);
        Assert.Contains("\"content\":", json);
        Assert.Contains("\"source\":", json);
        Assert.Contains("\"target\":", json);
    }
}
