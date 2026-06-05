using System.Text.RegularExpressions;

namespace Mediator.Api.Services;

public sealed record WikiGraphNode(string Id, string Title, string Type, string Group, string Content);
public sealed record WikiGraphLink(string Source, string Target);
public sealed record WikiGraph(IReadOnlyList<WikiGraphNode> Nodes, IReadOnlyList<WikiGraphLink> Links);

/// <summary>
/// Parses wiki markdown directories into a graph for the web graph view.
/// Mirrors WikiVaultBuilder's composition: persona dir → group "персона",
/// project dir → group "пара", archived/ excluded. Node id = filename without
/// extension (the target of [[wikilinks]]). Links to ids that don't exist in
/// the vault are dropped — the graph never shows dangling edges.
/// </summary>
public static partial class WikiGraphBuilder
{
    [GeneratedRegex(@"\[\[([^\]]+)\]\]")]
    private static partial Regex WikiLink();

    // A line consisting only of [[link]] tokens — the trailing links block
    // wiki_writer.py appends; hidden from the content panel (edges are drawn).
    [GeneratedRegex(@"^\s*(\[\[[^\]]+\]\]\s*)+$")]
    private static partial Regex LinkOnlyLine();

    [GeneratedRegex(@"^type:\s*(.+)$", RegexOptions.Multiline)]
    private static partial Regex FrontmatterType();

    public static WikiGraph Build(string? personaDir, string? projectDir)
    {
        var nodes = new List<WikiGraphNode>();
        var rawById = new Dictionary<string, string>();
        if (personaDir is not null) Collect(personaDir, "персона", nodes, rawById);
        if (projectDir is not null) Collect(projectDir, "пара", nodes, rawById);

        var ids = nodes.Select(n => n.Id).ToHashSet();
        var links = new List<WikiGraphLink>();
        var seen = new HashSet<(string, string)>();
        foreach (var node in nodes)
            foreach (Match m in WikiLink().Matches(rawById[node.Id]))
            {
                var target = m.Groups[1].Value.Trim();
                if (target == node.Id || !ids.Contains(target)) continue;
                if (seen.Add((node.Id, target)))
                    links.Add(new WikiGraphLink(node.Id, target));
            }

        return new WikiGraph(nodes, links);
    }

    private static void Collect(string dir, string group,
        List<WikiGraphNode> nodes, Dictionary<string, string> rawById)
    {
        foreach (var file in Directory.EnumerateFiles(dir, "*.md", SearchOption.AllDirectories)
                     .OrderBy(f => f, StringComparer.Ordinal))
        {
            var rel = Path.GetRelativePath(dir, file).Replace('\\', '/');
            if (rel.StartsWith("archived/") || rel.Contains("/archived/"))
                continue;

            var id = Path.GetFileNameWithoutExtension(file);
            if (!rawById.TryAdd(id, ""))
                continue; // same filename in both wikis — first (persona) wins
            var raw = File.ReadAllText(file);
            rawById[id] = raw;

            var (body, type) = StripFrontmatter(raw);
            var folder = rel.Contains('/') ? rel[..rel.IndexOf('/')] : group;
            var title = body.Split('\n')
                .Select(l => l.Trim())
                .FirstOrDefault(l => l.StartsWith("# "))?[2..].Trim() ?? id;

            nodes.Add(new WikiGraphNode(id, title, type ?? folder, group, StripTrailingLinks(body)));
        }
    }

    private static (string Body, string? Type) StripFrontmatter(string raw)
    {
        if (!raw.StartsWith("---"))
            return (raw.Trim(), null);
        var end = raw.IndexOf("\n---", 3, StringComparison.Ordinal);
        if (end < 0)
            return (raw.Trim(), null);
        var frontmatter = raw[..end];
        var body = raw[(end + 4)..].TrimStart('\n');
        var type = FrontmatterType().Match(frontmatter) is { Success: true } m
            ? m.Groups[1].Value.Trim() : null;
        return (body.Trim(), type);
    }

    private static string StripTrailingLinks(string body)
    {
        var lines = body.Split('\n').ToList();
        while (lines.Count > 0 &&
               (string.IsNullOrWhiteSpace(lines[^1]) || LinkOnlyLine().IsMatch(lines[^1])))
            lines.RemoveAt(lines.Count - 1);
        return string.Join('\n', lines);
    }
}
