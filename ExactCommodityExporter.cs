using System.Text.Json;

namespace Medi0cr3ExtractsV2;

internal static class ExactCommodityExporter
{
    public static async Task<int> ExportAsync(DataCoreCatalog catalog, LocalizationCatalog localization, string output, CancellationToken token = default)
    {
        var results = new List<Dictionary<string, object?>>();
        var mineable = new Dictionary<string, (double? Instability, double? Resistance)>(StringComparer.OrdinalIgnoreCase);
        foreach (var record in catalog.OfType("MineableElement"))
        {
            var value = await catalog.OpenValueAsync(record, token); var reference = Find(value, "resourceType"); var id = reference is null ? null : Text(reference.Value, "_RecordId_");
            if (id is not null) mineable[id] = (FindNumber(value, "elementInstability"), FindNumber(value, "elementResistance"));
        }
        foreach (var database in catalog.OfType("ResourceTypeDatabase"))
        {
            using var document = await catalog.OpenAsync(database, token);
            if (!document.RootElement.TryGetProperty("_RecordValue_", out var value)) continue;
            Walk(value, [], results, catalog, localization, mineable);
        }
        results.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(Convert.ToString(a["Name"]), Convert.ToString(b["Name"])));
        var directory = Path.Combine(output, "resources"); Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, "commodities.json"), JsonSerializer.Serialize(results, JsonOptions), token);
        return results.Count;
    }

    private static void Walk(JsonElement node, string[] groups, List<Dictionary<string, object?>> output, DataCoreCatalog catalog, LocalizationCatalog localization, IReadOnlyDictionary<string, (double? Instability, double? Resistance)> mineable)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            var type = Text(node, "_Type_");
            var nextGroups = groups;
            if (type == "ResourceTypeGroup")
            {
                var group = ClassPart(Text(node, "_RecordName_") ?? "");
                if (group.Length > 0) nextGroups = [.. groups, group];
            }
            if (type == "ResourceType") output.Add(Format(node, nextGroups, catalog, localization, mineable));
            foreach (var property in node.EnumerateObject()) Walk(property.Value, nextGroups, output, catalog, localization, mineable);
        }
        else if (node.ValueKind == JsonValueKind.Array) foreach (var child in node.EnumerateArray()) Walk(child, groups, output, catalog, localization, mineable);
    }

    private static Dictionary<string, object?> Format(JsonElement node, string[] groups, DataCoreCatalog catalog, LocalizationCatalog localization, IReadOnlyDictionary<string, (double? Instability, double? Resistance)> mineable)
    {
        var uuid = Text(node, "_RecordId_") ?? "";
        var key = System.Xml.XmlConvert.EncodeName(ClassPart(Text(node, "_RecordName_") ?? ""));
        var refinedRef = Text(node, "refinedVersion"); var refinedUuid = ResolveId(refinedRef, catalog); var refinedName = ResolveName(refinedRef, catalog);
        var containers = ReadContainers(node, catalog); mineable.TryGetValue(uuid, out var mineableData);
        return new(StringComparer.Ordinal)
        {
            ["UUID"] = uuid, ["Key"] = key,
            ["Name"] = localization.Translate(Text(node, "displayName")) ?? key,
            ["Description"] = localization.Translate(Text(node, "description")),
            ["RefinedVersionUUID"] = refinedUuid, ["RefinedVersionName"] = refinedName,
            ["ValidateDefaultCargoBox"] = false,
            ["HasDefaultCargoContainers"] = containers.Count > 0, ["CargoContainers"] = containers,
            ["QualityDistributionUUID"] = RawXmlReference(node, "qualityDistributionRecord"),
            ["QualityLocationOverrideUUID"] = RawXmlReference(node, "locationOverrideRecord"),
            ["Tier"] = null, ["DensityGPerCc"] = FindNumber(node, "gramsPerCubicCentimeter"),
            ["Instability"] = mineableData.Instability, ["Resistance"] = mineableData.Resistance, ["CommodityGroups"] = Array.Empty<string>()
        };
    }
    private static string? RawXmlReference(JsonElement node, string property)
    {
        var found = Find(node, property); if (found is not { ValueKind: JsonValueKind.String }) return null; var value = found.Value.GetString(); return value?.EndsWith(".json", StringComparison.OrdinalIgnoreCase) == true ? value[..^5] + ".xml" : value;
    }

    private static List<Dictionary<string, object?>> ReadContainers(JsonElement node, DataCoreCatalog catalog)
    {
        var result = new List<Dictionary<string, object?>>();
        if (!node.TryGetProperty("defaultCargoContainers", out var containers) || containers.ValueKind != JsonValueKind.Object) return result;
        foreach (var (key, size) in ContainerSizes)
        {
            var reference = Text(containers, key); if (reference is null) continue; if (reference.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) reference = reference[..^5] + ".xml";
            result.Add(new() { ["UUID"] = reference, ["Name"] = key, ["Size"] = size });
        }
        return result;
    }

    private static string? ResolveNestedReference(JsonElement node, string property, DataCoreCatalog catalog)
    {
        var element = Find(node, property); if (element is null) return null;
        var reference = element.Value.ValueKind == JsonValueKind.String ? element.Value.GetString() : Text(element.Value, "_RecordId_") ?? Text(element.Value, "_RecordPath_");
        return ResolveId(reference, catalog);
    }
    private static string? ResolveId(string? reference, DataCoreCatalog catalog)
    {
        if (reference is null) return null;
        if (Guid.TryParse(reference, out _)) return reference;
        return catalog.TryByPath(reference, out var record) ? record.Id : null;
    }
    private static string? ResolveName(string? reference, DataCoreCatalog catalog) => reference is not null && catalog.TryByPath(reference, out var record) ? ClassPart(record.Name) : null;
    private static JsonElement? Find(JsonElement node, string property)
    {
        if (node.ValueKind == JsonValueKind.Object) { if (node.TryGetProperty(property, out var direct)) return direct.Clone(); foreach (var p in node.EnumerateObject()) { var found = Find(p.Value, property); if (found is not null) return found; } }
        else if (node.ValueKind == JsonValueKind.Array) foreach (var value in node.EnumerateArray()) { var found = Find(value, property); if (found is not null) return found; }
        return null;
    }
    private static double? FindNumber(JsonElement node, string property) { var value = Find(node, property); return value is { ValueKind: JsonValueKind.Number } ? value.Value.GetDouble() : null; }
    private static string? Text(JsonElement node, string property) => node.ValueKind == JsonValueKind.Object && node.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static bool Bool(JsonElement node, string property) => node.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.True;
    private static string ClassPart(string value) { var i = value.IndexOf('.'); return i >= 0 ? value[(i + 1)..] : value; }
    private static readonly (string Key, double Size)[] ContainerSizes = [("one_eighthSCU", .125), ("one_quarterSCU", .25), ("one_halfSCU", .5), ("oneSCU", 1), ("twoSCU", 2), ("fourSCU", 4), ("eightSCU", 8), ("sixteenSCU", 16), ("twentyFourSCU", 24), ("thirtyTwoSCU", 32)];
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
}
