using System.Collections.Concurrent;
using System.Text.Json;

namespace Medi0cr3ExtractsV2;

internal sealed record GameTag(string Uuid, string Name, string LegacyGuid, string[] Children);

internal sealed class TagCatalog
{
    private readonly Dictionary<string, GameTag> byUuid;
    private readonly Dictionary<string, string> parentByChild;
    private TagCatalog(IEnumerable<GameTag> tags)
    {
        byUuid = tags.GroupBy(t => t.Uuid, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        parentByChild = new(StringComparer.OrdinalIgnoreCase);
        foreach (var tag in byUuid.Values) foreach (var child in tag.Children) parentByChild.TryAdd(child, tag.Uuid);
    }
    public int Count => byUuid.Count;
    public IReadOnlyCollection<GameTag> Entries => byUuid.Values;
    public string? Name(string uuid) => byUuid.TryGetValue(uuid, out var tag) ? tag.Name : null;
    public GameTag? Get(string uuid) => byUuid.TryGetValue(uuid, out var tag) ? tag : null;
    public IEnumerable<string> Ancestors(string uuid) { var current = uuid; var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); while (current.Length > 0 && seen.Add(current)) { yield return current; current = parentByChild.GetValueOrDefault(current) ?? ""; } }
    public IEnumerable<string> Descendants(string uuid)
    {
        var pending = new Stack<string>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); pending.Push(uuid);
        while (pending.TryPop(out var current)) { if (!seen.Add(current)) continue; yield return current; if (byUuid.TryGetValue(current, out var tag)) foreach (var child in tag.Children) pending.Push(child); }
    }

    public static async Task<TagCatalog> BuildAsync(DataCoreCatalog catalog, HardwareBudget hardware)
    {
        var records = catalog.OfType("Tag"); var tags = new ConcurrentBag<GameTag>();
        await Parallel.ForEachAsync(records, hardware.Parallel(), async (record, token) =>
        {
            var value = await catalog.OpenValueAsync(record, token);
            var uuid = JsonQuery.Text(value, "_RecordId_") ?? record.Id;
            var name = JsonQuery.Text(value, "tagName") ?? JsonQuery.Text(value, "name");
            if (uuid.Length == 0 || string.IsNullOrWhiteSpace(name)) return;
            var children = new List<string>();
            var childNode = JsonQuery.Property(value, "children");
            if (childNode is { ValueKind: JsonValueKind.Array }) foreach (var child in childNode.Value.EnumerateArray())
            {
                var id = child.ValueKind == JsonValueKind.String ? child.GetString() : JsonQuery.Text(child, "_RecordId_") ?? JsonQuery.Text(child, "value");
                if (!string.IsNullOrWhiteSpace(id)) children.Add(id.ToLowerInvariant());
            }
            tags.Add(new(uuid.ToLowerInvariant(), name, JsonQuery.Text(value, "legacyGUID") ?? "", children.ToArray()));
        });
        return new TagCatalog(tags);
    }
}
