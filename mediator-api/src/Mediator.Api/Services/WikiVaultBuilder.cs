using System.IO.Compression;
using System.Text;

namespace Mediator.Api.Services;

/// <summary>
/// Assembles the unified Obsidian vault ZIP: persona/ (the downloader's own wiki),
/// sessions/ (the shared project wiki), and a deterministic _index.md root node.
/// </summary>
public static class WikiVaultBuilder
{
    public static MemoryStream Build(string? personaDir, string? sessionsDir)
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var roundNames = new List<string>();
            if (sessionsDir is not null)
                AddDirectory(zip, sessionsDir, "sessions", roundNames);
            if (personaDir is not null)
                AddDirectory(zip, personaDir, "persona", null);

            var index = new StringBuilder("# Вики\n\n");
            if (personaDir is not null)
                index.AppendLine("[[persona]]");
            foreach (var round in roundNames.OrderBy(r => r, StringComparer.Ordinal))
                index.AppendLine($"[[{round}]]");

            var entry = zip.CreateEntry("_index.md");
            using var writer = new StreamWriter(entry.Open());
            writer.Write(index.ToString());
        }
        ms.Position = 0;
        return ms;
    }

    private static void AddDirectory(
        ZipArchive zip, string sourceDir, string prefix, List<string>? roundNames)
    {
        foreach (var file in Directory.EnumerateFiles(sourceDir, "*.md", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(sourceDir, file).Replace('\\', '/');
            if (rel.StartsWith("archived/") || rel.Contains("/archived/"))
                continue;
            zip.CreateEntryFromFile(file, $"{prefix}/{rel}");
            if (roundNames is not null && rel.StartsWith("rounds/"))
                roundNames.Add(Path.GetFileNameWithoutExtension(rel));
        }
    }
}
