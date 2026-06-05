using System.IO.Compression;
using System.Text;

namespace Mediator.Api.Services;

/// <summary>
/// Assembles the unified Obsidian vault ZIP: персона/ (the downloader's own wiki),
/// пара/ (the shared project wiki — contains пара/темы/… and пара/сессии/{slug}/…),
/// and a deterministic _index.md root node.
/// The vault is fully Russian — folder prefixes included — because folders and
/// filenames are what the user sees in the Obsidian file tree and graph.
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
                AddDirectory(zip, sessionsDir, "пара", roundNames);
            if (personaDir is not null)
                AddDirectory(zip, personaDir, "персона", null);

            var index = new StringBuilder("# Вики\n\n");
            if (personaDir is not null)
                index.AppendLine("[[персона]]");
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
            if (roundNames is not null && rel.StartsWith("сессии/"))
                roundNames.Add(Path.GetFileNameWithoutExtension(rel));
        }
    }
}
