using System.Text.Json;

namespace Medi0cr3ExtractsV2;

internal static class NativeSupportExporter
{
    public static async Task ExportAsync(LocalizationCatalog localization, TagCatalog tags, string outputRoot)
    {
        var labels = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in localization.Entries) labels[pair.Key] = pair.Value;
        await WriteAsync(Path.Combine(outputRoot, "labels.json"), labels);
        // v1 exposes tags through enriched records but keeps the standalone index empty.
        var tagValues = Array.Empty<object>();
        await WriteAsync(Path.Combine(outputRoot, "tags.json"), tagValues);
    }

    public static async Task ExportCommodityLocationsAsync(string outputRoot)
    {
        var commodityPath = Path.Combine(outputRoot, "resources", "commodities.json");
        using var document = JsonDocument.Parse(await File.ReadAllBytesAsync(commodityPath));
        var values = document.RootElement.EnumerateArray().Select(value => new Dictionary<string, object?>
        {
            ["CommodityUUID"] = value.TryGetProperty("UUID", out var id) ? id.GetString() : null,
            ["CommodityKey"] = value.TryGetProperty("Key", out var key) ? key.GetString() : null,
            ["CommodityName"] = value.TryGetProperty("Name", out var name) ? name.GetString() : null,
            ["SoldAt"] = Array.Empty<object>(), ["BoughtAt"] = Array.Empty<object>()
        }).ToArray();
        await WriteAsync(Path.Combine(outputRoot, "resources", "commodity_trade_locations.json"), values);
    }

    private static async Task WriteAsync(string path, object value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!); await using var stream = File.Create(path);
        await JsonSerializer.SerializeAsync(stream, value, Options); await stream.WriteAsync("\n"u8.ToArray());
    }
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
}
