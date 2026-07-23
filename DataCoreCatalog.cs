using System.Collections.Concurrent;
using System.Text.Json;

namespace Medi0cr3ExtractsV2;

internal sealed record DataCoreRecord(string Id, string Name, string Type, string RelativePath, string FilePath, bool IsRoot);

internal sealed class DataCoreCatalog
{
    private readonly Dictionary<string, DataCoreRecord> byId;
    private readonly Dictionary<string, DataCoreRecord> byName;
    private readonly Dictionary<string, DataCoreRecord> byPath;
    private readonly Dictionary<string, DataCoreRecord[]> byType;

    private DataCoreCatalog(IEnumerable<DataCoreRecord> records)
    {
        var all = records.ToArray();
        byId = all.Where(r => r.Id.Length > 0).GroupBy(r => r.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.IsRoot).First(), StringComparer.OrdinalIgnoreCase);
        byName = all.Where(r => r.Name.Length > 0).GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.IsRoot).First(), StringComparer.OrdinalIgnoreCase);
        byPath = all.Where(r => r.IsRoot).GroupBy(r => NormalizePath(r.RelativePath), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        byType = all.GroupBy(r => r.Type, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToArray(), StringComparer.OrdinalIgnoreCase);
    }

    public static async Task<DataCoreCatalog> BuildAsync(string root, HardwareBudget hardware)
    {
        var files = Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories).ToArray();
        var records = new ConcurrentBag<DataCoreRecord>(); var done = 0;
        using var timer = new Timer(_ => Console.Write($"\r[Catalog] {Volatile.Read(ref done):N0}/{files.Length:N0} records   "), null, 250, 500);
        await Parallel.ForEachAsync(files, hardware.Parallel(), async (file, token) =>
        {
            try
            {
                using var document = JsonDocument.Parse(await File.ReadAllBytesAsync(file, token));
                var rootNode = document.RootElement;
                var id = Text(rootNode, "_RecordId_") ?? "";
                var name = Text(rootNode, "_RecordName_") ?? Path.GetFileNameWithoutExtension(file);
                var type = rootNode.TryGetProperty("_RecordValue_", out var value) ? Text(value, "_Type_") : null;
                type ??= Text(rootNode, "_Type_") ?? NamePrefix(name);
                var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                records.Add(new(id, name, type, relative, file, true));
                foreach (var nested in NestedRecords(rootNode, relative, file)) records.Add(nested);
            }
            catch (JsonException) { }
            finally { Interlocked.Increment(ref done); }
        });
        timer.Change(Timeout.Infinite, Timeout.Infinite); Console.WriteLine($"\r[Catalog] {files.Length:N0}/{files.Length:N0} records");
        return new DataCoreCatalog(records);
    }

    public IReadOnlyList<DataCoreRecord> OfType(string type) => byType.TryGetValue(type, out var values) ? values : [];
    public bool TryById(string id, out DataCoreRecord record) => byId.TryGetValue(id, out record!);
    public bool TryByName(string name, out DataCoreRecord record) => byName.TryGetValue(name, out record!);
    public bool TryEntityClass(string className, out DataCoreRecord record) =>
        byName.TryGetValue(className, out record!) ||
        byName.TryGetValue("EntityClassDefinition." + className, out record!);
    public bool TryByPath(string path, out DataCoreRecord record) => byPath.TryGetValue(NormalizeReferencePath(path), out record!);
    public async Task<JsonDocument> OpenAsync(DataCoreRecord record, CancellationToken token = default) => JsonDocument.Parse(await File.ReadAllBytesAsync(record.FilePath, token));
    public async Task<JsonElement> OpenValueAsync(DataCoreRecord record, CancellationToken token = default)
    {
        using var document = await OpenAsync(record, token);
        if (record.IsRoot) return (document.RootElement.TryGetProperty("_RecordValue_", out var value) ? value : document.RootElement).Clone();
        var found = FindRecord(document.RootElement, record.Id, record.Name);
        return found?.Clone() ?? throw new InvalidDataException($"Record {record.Name} ({record.Id}) was not found in {record.RelativePath}");
    }

    private static string? Text(JsonElement node, string property) => node.ValueKind == JsonValueKind.Object && node.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static string NamePrefix(string value) { var i = value.IndexOf('.'); return i > 0 ? value[..i] : "Unknown"; }
    private static string NormalizeReferencePath(string path)
    {
        var normalized = path.Replace('\\', '/');
        if (normalized.StartsWith("file://", StringComparison.OrdinalIgnoreCase)) normalized = normalized[7..];
        while (normalized.StartsWith("./")) normalized = normalized[2..];
        var marker = "libs/foundry/records/"; var i = normalized.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (i >= 0) normalized = normalized[i..];
        return NormalizePath(normalized);
    }
    private static string NormalizePath(string path) => path.Replace('\\', '/').TrimStart('/').ToLowerInvariant();

    private static IEnumerable<DataCoreRecord> NestedRecords(JsonElement node, string relative, string file)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            var id = Text(node, "_RecordId_"); var name = Text(node, "_RecordName_"); var type = Text(node, "_Type_");
            if (!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(type)) yield return new(id, name, type, relative, file, false);
            foreach (var property in node.EnumerateObject()) foreach (var record in NestedRecords(property.Value, relative, file)) yield return record;
        }
        else if (node.ValueKind == JsonValueKind.Array) foreach (var value in node.EnumerateArray()) foreach (var record in NestedRecords(value, relative, file)) yield return record;
    }

    private static JsonElement? FindRecord(JsonElement node, string id, string name)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            if ((!string.IsNullOrEmpty(id) && Text(node, "_RecordId_")?.Equals(id, StringComparison.OrdinalIgnoreCase) == true) || Text(node, "_RecordName_")?.Equals(name, StringComparison.OrdinalIgnoreCase) == true) return node;
            foreach (var property in node.EnumerateObject()) { var found = FindRecord(property.Value, id, name); if (found is not null) return found; }
        }
        else if (node.ValueKind == JsonValueKind.Array) foreach (var value in node.EnumerateArray()) { var found = FindRecord(value, id, name); if (found is not null) return found; }
        return null;
    }
}
