using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Medi0cr3ExtractsV2;

internal static class EnrichedExporter
{
    internal sealed record Summary(int Ships, int Items, int FpsItems, int ShipItems, int Blueprints, int Contracts, int Starmap, int TradeLocations, int Commodities, int Manufacturers, int Factions);

    public static async Task<Summary> RunAsync(string recordsRoot, string assetsRoot, string outputRoot, HardwareBudget hardware)
    {
        var files = Directory.EnumerateFiles(recordsRoot, "*.json", SearchOption.AllDirectories).ToArray();
        var labels = await LoadLabelsAsync(assetsRoot);
        var sets = DatasetNames.ToDictionary(n => n, _ => new ConcurrentBag<byte[]>(), StringComparer.OrdinalIgnoreCase);
        var positions = new ConcurrentDictionary<string, JsonNode?>(StringComparer.OrdinalIgnoreCase);
        var done = 0;
        using var timer = new Timer(_ => Console.Write($"\r[Enrichment] {Volatile.Read(ref done):N0}/{files.Length:N0} records   "), null, 250, 500);

        await Parallel.ForEachAsync(files, hardware.Parallel(), async (file, token) =>
        {
            try
            {
                var relative = Path.GetRelativePath(recordsRoot, file).Replace('\\', '/');
                var kinds = Classify(relative);
                using var document = JsonDocument.Parse(await File.ReadAllBytesAsync(file, token));
                AddKindsFromContent(document.RootElement, kinds);
                if (kinds.Count == 0) return;
                if (kinds.Remove("commodities"))
                {
                    foreach (var commodity in FindObjectsOfType(document.RootElement, "ResourceType"))
                        sets["commodities"].Add(JsonSerializer.SerializeToUtf8Bytes(NormalizeCommodity(commodity), JsonOptions));
                }
                var common = Normalize(document.RootElement, relative, labels);
                var bytes = JsonSerializer.SerializeToUtf8Bytes(common, JsonOptions);
                foreach (var kind in kinds) sets[kind].Add(bytes);
                if (kinds.Contains("starmap"))
                {
                    var key = StringValue(common, "UUID") ?? StringValue(common, "ClassName") ?? relative;
                    positions.TryAdd(key, ExtractPosition(document.RootElement));
                }
            }
            catch (JsonException) { }
            finally { Interlocked.Increment(ref done); }
        });
        timer.Change(Timeout.Infinite, Timeout.Infinite);
        Console.WriteLine($"\r[Enrichment] {files.Length:N0}/{files.Length:N0} records");

        foreach (var name in DatasetNames) await WriteDatasetAsync(outputRoot, name, sets[name], hardware.Workers, IndividualDirectories.Contains(name));
        var resources = Path.Combine(outputRoot, "resources"); Directory.CreateDirectory(resources);
        File.Move(Path.Combine(outputRoot, "commodities.json"), Path.Combine(resources, "commodities.json"), true);
        await WriteCommodityTradeLocationsAsync(Path.Combine(resources, "commodities.json"), Path.Combine(resources, "commodity_trade_locations.json"));
        await File.WriteAllTextAsync(Path.Combine(outputRoot, "starmap_positions.json"), JsonSerializer.Serialize(positions, JsonOptions));
        await File.WriteAllTextAsync(Path.Combine(outputRoot, "labels.json"), JsonSerializer.Serialize(new SortedDictionary<string, string>(labels, StringComparer.OrdinalIgnoreCase), JsonOptions));
        await WriteTagsAsync(recordsRoot, Path.Combine(outputRoot, "tags.json"));

        return new(sets["ships"].Count, sets["items"].Count, sets["fps-items"].Count, sets["ship-items"].Count,
            sets["blueprints"].Count, sets["contracts"].Count, sets["starmap"].Count, sets["trade_locations"].Count,
            sets["commodities"].Count, sets["manufacturers"].Count, sets["factions"].Count);
    }

    private static List<string> Classify(string path)
    {
        var p = path.ToLowerInvariant(); var result = new List<string>(3);
        var vehicle = p.Contains("entities/spaceships/") || p.Contains("entities/groundvehicles/");
        var entity = p.Contains("entities/");
        if (vehicle) result.Add("ships");
        if (entity && !vehicle) result.Add("items");
        if (entity && IsFpsPath(p)) result.Add("fps-items");
        if (entity && IsShipItemPath(p)) result.Add("ship-items");
        if (p.Contains("crafting/blueprints/")) result.Add("blueprints");
        if (p.Contains("contracts/") || p.Contains("missionbroker/")) result.Add("contracts");
        if (p.Contains("starmap/")) result.Add("starmap");
        if (p.Contains("resourcetypedatabase/")) result.Add("commodities");
        if (p.Contains("missionlocation") || p.Contains("trade") && p.Contains("location")) result.Add("trade_locations");
        if (p.Contains("scitemmanufacturer/")) result.Add("manufacturers");
        if (p.Contains("faction")) result.Add("factions");
        return result;
    }

    private static void AddKindsFromContent(JsonElement root, List<string> kinds)
    {
        AddIfType(root, kinds, "CraftingBlueprintRecord", "blueprints");
        AddIfType(root, kinds, "ContractGeneratorRecord", "contracts");
        AddIfType(root, kinds, "MissionBrokerEntry", "contracts");
        AddIfType(root, kinds, "StarMapObject", "starmap");
        AddIfType(root, kinds, "MissionLocationTemplate", "trade_locations");
        AddIfType(root, kinds, "SCItemManufacturer", "manufacturers");
        AddIfType(root, kinds, "Faction", "factions");
        if (FindObjectsOfType(root, "ResourceType").Any() && !kinds.Contains("commodities")) kinds.Add("commodities");
    }

    private static void AddIfType(JsonElement root, List<string> kinds, string type, string dataset)
    {
        if (!kinds.Contains(dataset) && FindObjectsOfType(root, type).Any()) kinds.Add(dataset);
    }

    private static IEnumerable<JsonElement> FindObjectsOfType(JsonElement node, string type)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            if (node.TryGetProperty("_Type_", out var t) && t.ValueKind == JsonValueKind.String && t.GetString()?.Equals(type, StringComparison.OrdinalIgnoreCase) == true) yield return node;
            foreach (var property in node.EnumerateObject()) foreach (var found in FindObjectsOfType(property.Value, type)) yield return found;
        }
        else if (node.ValueKind == JsonValueKind.Array) foreach (var value in node.EnumerateArray()) foreach (var found in FindObjectsOfType(value, type)) yield return found;
    }

    private static bool IsFpsPath(string p) => p.Contains("/characters/") || p.Contains("/fps/") || p.Contains("personalweapon") || p.Contains("/armor/") || p.Contains("/armour/") || p.Contains("/clothing/") || p.Contains("/consumables/");
    private static bool IsShipItemPath(string p) => p.Contains("/ships/") || p.Contains("shipweapon") || p.Contains("/weapons/") || p.Contains("/components/") || p.Contains("/turrets/") || p.Contains("/thrusters/");

    private static JsonObject Normalize(JsonElement source, string relative, IReadOnlyDictionary<string, string> labels)
    {
        var uuid = FindString(source, "UUID", "Uuid", "GUID", "Guid", "_RecordId_", "__ref");
        var className = FindString(source, "ClassName", "className", "_RecordName_", "Name", "name") ?? Path.GetFileNameWithoutExtension(relative);
        var nameKey = FindString(source, "vehicleName", "itemName", "displayName", "Name", "name");
        var descriptionKey = FindString(source, "vehicleDescription", "itemDescription", "description", "Description");
        return new JsonObject
        {
            ["UUID"] = uuid,
            ["ClassName"] = className,
            ["Name"] = Translate(nameKey, labels) ?? CleanClassName(className),
            ["NameKey"] = nameKey,
            ["Description"] = Translate(descriptionKey, labels),
            ["DescriptionKey"] = descriptionKey,
            ["Reference"] = uuid,
            ["sourceRecord"] = relative,
            ["data"] = JsonNode.Parse(source.GetRawText())
        };
    }

    private static JsonObject NormalizeCommodity(JsonElement source)
    {
        var recordName = FindString(source, "_RecordName_") ?? "";
        var key = recordName.StartsWith("ResourceType.", StringComparison.OrdinalIgnoreCase) ? recordName[13..] : recordName;
        return new JsonObject
        {
            ["UUID"] = FindString(source, "_RecordId_"), ["Key"] = key,
            ["Name"] = FindString(source, "displayName") ?? key, ["Description"] = FindString(source, "description"),
            ["RefinedVersionUUID"] = FindString(source, "refinedVersion"),
            ["ValidateDefaultCargoBox"] = FindElement(source, "validateDefaultCargoBox") is { ValueKind: JsonValueKind.True },
            ["HasDefaultCargoContainers"] = FindElement(source, "defaultCargoContainers") is { ValueKind: JsonValueKind.Object },
            ["DensityGPerCc"] = FindElement(source, "gramsPerCubicCentimeter")?.GetDouble(),
            ["data"] = JsonNode.Parse(source.GetRawText())
        };
    }

    private static async Task WriteCommodityTradeLocationsAsync(string commoditiesPath, string output)
    {
        using var document = JsonDocument.Parse(await File.ReadAllBytesAsync(commoditiesPath));
        await using var stream = File.Create(output); using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }); writer.WriteStartArray();
        foreach (var commodity in document.RootElement.EnumerateArray())
        {
            writer.WriteStartObject();
            writer.WriteString("CommodityUUID", commodity.TryGetProperty("UUID", out var id) ? id.GetString() : null);
            writer.WriteString("CommodityKey", commodity.TryGetProperty("Key", out var key) ? key.GetString() : null);
            writer.WriteString("CommodityName", commodity.TryGetProperty("Name", out var name) ? name.GetString() : null);
            writer.WriteStartArray("SoldAt"); writer.WriteEndArray(); writer.WriteStartArray("BoughtAt"); writer.WriteEndArray();
            writer.WriteEndObject();
        }
        writer.WriteEndArray(); await writer.FlushAsync();
    }

    private static JsonNode? ExtractPosition(JsonElement source)
    {
        var position = FindElement(source, "Position", "position", "Coordinates", "coordinates");
        return position?.ValueKind is JsonValueKind.Object or JsonValueKind.Array ? JsonNode.Parse(position.Value.GetRawText()) : null;
    }

    private static JsonElement? FindElement(JsonElement node, params string[] names)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in node.EnumerateObject()) if (names.Any(n => property.Name.Equals(n, StringComparison.OrdinalIgnoreCase))) return property.Value.Clone();
            foreach (var property in node.EnumerateObject()) { var found = FindElement(property.Value, names); if (found is not null) return found; }
        }
        else if (node.ValueKind == JsonValueKind.Array) foreach (var value in node.EnumerateArray()) { var found = FindElement(value, names); if (found is not null) return found; }
        return null;
    }

    private static string? FindString(JsonElement node, params string[] names)
    {
        var found = FindElement(node, names);
        return found is { ValueKind: JsonValueKind.String } ? found.Value.GetString() : found?.ToString();
    }

    private static string? StringValue(JsonObject node, string key) => node[key]?.GetValue<string>();

    private static async Task WriteDatasetAsync(string root, string name, ConcurrentBag<byte[]> records, int workers, bool individual)
    {
        var values = records.ToArray().OrderBy(Identity, StringComparer.OrdinalIgnoreCase).ToArray();
        await using (var stream = new FileStream(Path.Combine(root, name + ".json"), FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20, true))
        {
            await stream.WriteAsync("[\n"u8.ToArray());
            for (var i = 0; i < values.Length; i++) { if (i != 0) await stream.WriteAsync(",\n"u8.ToArray()); await stream.WriteAsync(values[i]); }
            await stream.WriteAsync("\n]\n"u8.ToArray());
        }
        if (!individual) return;
        var directory = Path.Combine(root, name);
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
        Directory.CreateDirectory(directory);
        var names = new string[values.Length]; var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < values.Length; i++)
        {
            var candidate = SafeFileName(Identity(values[i]));
            if (candidate.Length == 0) candidate = $"record_{i:D6}";
            var unique = candidate; var suffix = 2;
            while (!used.Add(unique)) unique = $"{candidate}_{suffix++}";
            names[i] = unique + ".json";
        }
        await Parallel.ForEachAsync(Enumerable.Range(0, values.Length), new ParallelOptions { MaxDegreeOfParallelism = Math.Min(workers, 16) }, async (i, token) =>
            await File.WriteAllBytesAsync(Path.Combine(directory, names[i]), values[i], token));
    }

    private static async Task<ConcurrentDictionary<string, string>> LoadLabelsAsync(string assetsRoot)
    {
        var labels = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var allFiles = Directory.Exists(assetsRoot) ? Directory.EnumerateFiles(assetsRoot, "*.ini", SearchOption.AllDirectories).ToArray() : [];
        var english = allFiles.Where(path => path.Replace('\\', '/').Contains("/Localization/english/", StringComparison.OrdinalIgnoreCase)).ToArray();
        var files = english.Length > 0 ? english : allFiles;
        await Parallel.ForEachAsync(files, async (file, token) =>
        {
            foreach (var line in await File.ReadAllLinesAsync(file, token)) { var i = line.IndexOf('='); if (i > 0 && !line.AsSpan(0, i).Contains(' ')) labels.TryAdd(line[..i].TrimStart('\uFEFF'), line[(i + 1)..]); }
        });
        return labels;
    }

    private static string Identity(byte[] json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var value = root.TryGetProperty("ClassName", out var className) ? className.GetString() : null;
        value ??= root.TryGetProperty("UUID", out var uuid) ? uuid.GetString() : null;
        return CleanClassName(value ?? "");
    }

    private static string CleanClassName(string value)
    {
        var dot = value.LastIndexOf('.');
        return dot >= 0 ? value[(dot + 1)..] : value;
    }

    private static string SafeFileName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return string.Concat(value.Select(c => invalid.Contains(c) ? '_' : char.ToLowerInvariant(c))).Trim('_', '.', ' ');
    }

    private static string? Translate(string? value, IReadOnlyDictionary<string, string> labels)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!value.StartsWith('@')) return value;
        return labels.TryGetValue(value[1..], out var translated) ? translated : null;
    }

    private static async Task WriteTagsAsync(string recordsRoot, string output)
    {
        var candidates = Directory.EnumerateFiles(recordsRoot, "*.json", SearchOption.AllDirectories).Where(p => p.Contains("tag", StringComparison.OrdinalIgnoreCase)).Take(2000);
        var tags = candidates.Select(Path.GetFileNameWithoutExtension).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase);
        await File.WriteAllTextAsync(output, JsonSerializer.Serialize(tags, JsonOptions));
    }

    private static readonly string[] DatasetNames = ["ships", "items", "fps-items", "ship-items", "blueprints", "contracts", "starmap", "trade_locations", "commodities", "manufacturers", "factions"];
    private static readonly HashSet<string> IndividualDirectories = ["ships", "items", "blueprints", "contracts", "factions"];
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
}
