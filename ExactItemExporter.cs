using System.Collections.Concurrent;
using System.Text.Json;

namespace Medi0cr3ExtractsV2;

internal static class ExactItemExporter
{
    internal sealed record Summary(int Items, int FpsItems, int ShipItems);

    public static async Task<Summary> ExportAsync(
        DataCoreCatalog catalog,
        LocalizationCatalog localization,
        TagCatalog tags,
        string outputRoot,
        HardwareBudget hardware)
    {
        var records = catalog.OfType("EntityClassDefinition")
            .Where(record => record.IsRoot)
            .GroupBy(record => record.Id, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToArray();
        var builder = new NativeItemBuilder(catalog, localization);
        var built = new ConcurrentBag<BuiltItem>();
        var done = 0;
        using var timer = new Timer(_ =>
            Console.Write($"\r[Items] {Volatile.Read(ref done):N0}/{records.Length:N0} entity definitions   "),
            null, 250, 500);

        await Parallel.ForEachAsync(records, hardware.Parallel(), async (record, token) =>
        {
            try
            {
                var item = await builder.BuildAsync(record, token);
                if (item is null) return;
                var classification = item.GetValueOrDefault("classification") as string;
                var type = item.GetValueOrDefault("type") as string;
                built.Add(new(record, item,
                    classification?.StartsWith("FPS.", StringComparison.Ordinal) == true,
                    classification?.StartsWith("Ship.", StringComparison.Ordinal) == true ||
                    type?.Equals("TractorBeam", StringComparison.OrdinalIgnoreCase) == true));
            }
            catch (JsonException) { }
            catch (InvalidDataException) { }
            finally { Interlocked.Increment(ref done); }
        });
        timer.Change(Timeout.Infinite, Timeout.Infinite);
        Console.WriteLine($"\r[Items] {records.Length:N0}/{records.Length:N0} entity definitions");

        var items = built.OrderBy(value => value.Item.GetValueOrDefault("className") as string, StringComparer.OrdinalIgnoreCase).ToArray();
        await WriteArrayAsync(Path.Combine(outputRoot, "items.json"), items.Select(value => value.Item));
        await WriteArrayAsync(Path.Combine(outputRoot, "fps-items.json"), items.Where(value => value.IsFps).Select(value => value.Item));
        await WriteArrayAsync(Path.Combine(outputRoot, "ship-items.json"), items.Where(value => value.IsShip).Select(value => value.Item));
        await WriteIndividualAsync(Path.Combine(outputRoot, "items"), items, catalog, hardware);
        return new(items.Length, items.Count(value => value.IsFps), items.Count(value => value.IsShip));
    }

    private static async Task WriteArrayAsync(string path, IEnumerable<Dictionary<string, object?>> values)
    {
        await using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20, true);
        await JsonSerializer.SerializeAsync(stream, values, JsonOptions);
        await stream.WriteAsync("\n"u8.ToArray());
    }

    private static async Task WriteIndividualAsync(string directory, BuiltItem[] items, DataCoreCatalog catalog, HardwareBudget hardware)
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
        Directory.CreateDirectory(directory);
        var used = new ConcurrentDictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        await Parallel.ForEachAsync(items, hardware.Parallel(), async (built, token) =>
        {
            var className = built.Item.GetValueOrDefault("className") as string ?? JsonQuery.ClassPart(built.Record.Name);
            var baseName = SafeFileName(className);
            var fileName = baseName;
            var suffix = 2;
            while (!used.TryAdd(fileName, 0)) fileName = $"{baseName}_{suffix++}";
            var entity = await catalog.OpenValueAsync(built.Record, token);
            var attach = ItemClassifier.AttachDefinition(entity);
            var raw = JsonSerializer.Deserialize<object>(entity.GetRawText());
            var wrapper = new Dictionary<string, object?>
            {
                ["Raw"] = new Dictionary<string, object?>
                {
                    ["Entity"] = new Dictionary<string, object?>
                    {
                        ["Data"] = raw,
                        ["ClassName"] = className,
                        ["__ref"] = built.Record.Id,
                        ["__type"] = attach is null ? null : JsonQuery.Text(attach.Value, "Type")
                    }
                },
                ["Item"] = built.Item
            };
            await using var stream = new FileStream(Path.Combine(directory, fileName + ".json"), FileMode.Create, FileAccess.Write, FileShare.None, 65536, true);
            await JsonSerializer.SerializeAsync(stream, wrapper, JsonOptions, token);
            await stream.WriteAsync("\n"u8.ToArray(), token);
        });
    }

    private static string SafeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var result = string.Concat(value.Select(character => invalid.Contains(character) ? '_' : char.ToLowerInvariant(character))).Trim('_', '.', ' ');
        return result.Length == 0 ? "unknown-item" : result;
    }

    private sealed record BuiltItem(DataCoreRecord Record, Dictionary<string, object?> Item, bool IsFps, bool IsShip);
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
}
