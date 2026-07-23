using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text.Json;
using System.Xml;

namespace Medi0cr3ExtractsV2;
internal static class NativeAliasGenerator
{
    private sealed record StarRecord(string Id, string Name, string ShortName, string? Parent, string? Type);
    private sealed record AliasRecord(string LongLocation, string ShortLocation, string System, string? Type, string StarMapUuid, string? ParentUuid, string Socpak);

    public static async Task<int> GenerateAsync(string assetsRoot, string recordsRoot, string output, int workers)
    {
        var localization = LoadLocalization(assetsRoot);
        var starmap = LoadStarmap(recordsRoot, localization);
        if (starmap.Count == 0) throw new InvalidDataException("StarBreaker DataCore JSON contains no starmap records");
        var systemRoot = FindDirectory(assetsRoot, "ObjectContainers", "PU", "system") ?? throw new DirectoryNotFoundException("Extracted PU system SOC directory was not found");
        var files = Directory.EnumerateFiles(systemRoot, "*.socpak", SearchOption.AllDirectories).ToArray();
        var aliases = new ConcurrentDictionary<string, AliasRecord>(StringComparer.OrdinalIgnoreCase); var processed = 0; var failed = 0;
        using var timer = new Timer(_ => Console.Write($"\r[Aliases] {Volatile.Read(ref processed):N0}/{files.Length:N0}   "), null, 0, 500);
        await Parallel.ForEachAsync(files, new ParallelOptions { MaxDegreeOfParallelism = workers }, (file, _) =>
        {
            try { ReadSocpak(file, systemRoot, starmap, aliases); } catch { Interlocked.Increment(ref failed); } finally { Interlocked.Increment(ref processed); }
            return ValueTask.CompletedTask;
        });
        timer.Change(Timeout.Infinite, Timeout.Infinite); Console.WriteLine($"\r[Aliases] {files.Length:N0}/{files.Length:N0}; {failed:N0} unreadable");
        var ordered = aliases.OrderBy(x => x.Key, StringComparer.Ordinal).ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
        await using var stream = File.Create(output); await JsonSerializer.SerializeAsync(stream, new { generatedAt = DateTimeOffset.UtcNow, aliasCount = ordered.Count, aliases = ordered }, new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        return ordered.Count;
    }

    private static Dictionary<string, StarRecord> LoadStarmap(string root, Dictionary<string, string> localization)
    {
        var map = new Dictionary<string, StarRecord>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories).Where(p => p.Replace('\\', '/').Contains("/starmap/", StringComparison.OrdinalIgnoreCase)))
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(file)); var item = doc.RootElement;
            var id = FindString(item, "_RecordId_"); var recordName = FindString(item, "_RecordName_");
            if (id is null || recordName is null) continue;
            var value = FindObject(item, "_RecordValue_") ?? item;
            var rawName = DirectString(value, "name") ?? recordName.Split('.').Last();
            var name = Localize(rawName, localization); var shortName = recordName.Split('.').Last();
            var parent = NestedString(value, "parent", "_RecordId_"); var type = NestedString(value, "type", "_RecordName_")?.Split('.').Last();
            map[id] = new StarRecord(id, name, shortName, parent, type);
        }
        return map;
    }

    private static void ReadSocpak(string path, string systemRoot, IReadOnlyDictionary<string, StarRecord> starmap, ConcurrentDictionary<string, AliasRecord> aliases)
    {
        using var zip = ZipFile.OpenRead(path); var expected = Path.GetFileNameWithoutExtension(path) + ".xml";
        var entry = zip.Entries.FirstOrDefault(e => e.Name.Equals(expected, StringComparison.OrdinalIgnoreCase)) ?? zip.Entries.FirstOrDefault(e => e.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && !e.Name.Contains("metadata", StringComparison.OrdinalIgnoreCase) && !e.Name.Contains("_editor", StringComparison.OrdinalIgnoreCase));
        if (entry is null) return;
        var system = Path.GetRelativePath(systemRoot, path).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0].ToLowerInvariant();
        using var stream = entry.Open(); using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true, IgnoreWhitespace = true });
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || reader.Name != "Child" || reader.GetAttribute("external") != "1") continue;
            var reference = reader.GetAttribute("name"); var id = reader.GetAttribute("starMapRecord");
            if (reference is null || id is null || !starmap.TryGetValue(id, out var location)) continue;
            var normalized = reference.Replace('\\', '/').TrimStart('/'); var file = Path.GetFileName(normalized); var stem = Path.GetFileNameWithoutExtension(file);
            var record = new AliasRecord(location.Name, location.ShortName, system, location.Type, id, location.Parent, normalized);
            Add(normalized); Add(file); Add(stem); Add(reader.GetAttribute("entityName"));
            void Add(string? key) { key = key?.Trim().Replace('\\', '/').ToLowerInvariant(); if (!string.IsNullOrEmpty(key)) aliases.AddOrUpdate(key, record, (_, current) => string.CompareOrdinal(record.Socpak, current.Socpak) < 0 ? record : current); }
        }
    }

    private static Dictionary<string, string> LoadLocalization(string root)
    {
        var file = Directory.EnumerateFiles(root, "global.ini", SearchOption.AllDirectories).FirstOrDefault(p => p.Replace('\\', '/').Contains("/localization/english/", StringComparison.OrdinalIgnoreCase));
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); if (file is null) return result;
        foreach (var line in File.ReadLines(file)) { var i = line.IndexOf('='); if (i > 0) result[line[..i].Trim()] = line[(i + 1)..].Trim(); } return result;
    }
    private static string Localize(string value, Dictionary<string, string> map) => value.StartsWith('@') && map.TryGetValue(value[1..], out var translated) ? translated : value;
    private static string? FindDirectory(string root, params string[] suffix) => Directory.EnumerateDirectories(root, suffix[^1], SearchOption.AllDirectories).FirstOrDefault(p => p.EndsWith(Path.Combine(suffix), StringComparison.OrdinalIgnoreCase));
    private static string? DirectString(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
    private static string? NestedString(JsonElement e, string parent, string child) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(parent, out var p) ? FindString(p, child) : null;
    private static JsonElement? FindObject(JsonElement e, string name) { if (e.ValueKind == JsonValueKind.Object) { if (e.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object) return value; foreach (var p in e.EnumerateObject()) { var found = FindObject(p.Value, name); if (found is not null) return found; } } else if (e.ValueKind == JsonValueKind.Array) foreach (var x in e.EnumerateArray()) { var found = FindObject(x, name); if (found is not null) return found; } return null; }
    private static string? FindString(JsonElement e, string name) { if (e.ValueKind == JsonValueKind.Object) { if (e.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String) return value.GetString(); foreach (var p in e.EnumerateObject()) { var found = FindString(p.Value, name); if (found is not null) return found; } } else if (e.ValueKind == JsonValueKind.Array) foreach (var x in e.EnumerateArray()) { var found = FindString(x, name); if (found is not null) return found; } return null; }
}
