using System.Collections.Concurrent;
using System.Text.Json;

namespace Medi0cr3ExtractsV2;

internal static class ExactResourceExporter
{
    internal sealed record Summary(int Resources, int Locations);

    public static async Task<Summary> ExportAsync(
        DataCoreCatalog catalog,
        LocalizationCatalog localization,
        string outputRoot,
        HardwareBudget hardware)
    {
        var presets = catalog.OfType("HarvestablePreset").Where(record => record.IsRoot).ToArray();
        var resources = new ConcurrentDictionary<string, Dictionary<string, object?>>(StringComparer.OrdinalIgnoreCase);
        var presetResources = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        await Parallel.ForEachAsync(presets, hardware.Parallel(), async (preset, token) =>
        {
            var value = await catalog.OpenValueAsync(preset, token);
            var entityReference = JsonQuery.Property(value, "entityClass");
            var entityRecord = ResolveRecord(catalog, entityReference);
            if (entityRecord is null) return;

            var entity = await catalog.OpenValueAsync(entityRecord, token);
            var resource = BuildResource(entityRecord, entity, preset, value, localization);
            resources.AddOrUpdate(entityRecord.Id, resource, (_, existing) => Merge(existing, resource));
            presetResources[preset.Id] = entityRecord.Id;
            presetResources[preset.Name] = entityRecord.Id;
            presetResources[preset.RelativePath] = entityRecord.Id;
        });

        // Preserve resource containers that are valid resource entities but are not
        // reached through a HarvestablePreset.
        var entities = catalog.OfType("EntityClassDefinition").Where(record => record.IsRoot).ToArray();
        await Parallel.ForEachAsync(entities, hardware.Parallel(), async (record, token) =>
        {
            if (resources.ContainsKey(record.Id)) return;
            var entity = await catalog.OpenValueAsync(record, token);
            if (JsonQuery.ObjectsOfType(entity, "ResourceContainer").FirstOrDefault().ValueKind == JsonValueKind.Undefined) return;
            var attach = ItemClassifier.AttachDefinition(entity);
            var className = JsonQuery.ClassPart(record.Name);
            var identity = $"{className} {record.RelativePath}";
            if (!IsResourceIdentity(identity, attach)) return;
            resources.TryAdd(record.Id, BuildResource(record, entity, null, null, localization));
        });

        var locations = new ConcurrentBag<Dictionary<string, object?>>();
        var providers = catalog.OfType("HarvestableProviderPreset").Where(record => record.IsRoot).ToArray();
        await Parallel.ForEachAsync(providers, hardware.Parallel(), async (provider, token) =>
        {
            var value = await catalog.OpenValueAsync(provider, token);
            var location = await BuildLocationAsync(catalog, localization, provider, value, resources, presetResources, token);
            if (location is not null) locations.Add(location);
        });

        var orderedResources = resources.Values
            .OrderBy(value => Convert.ToString(value.GetValueOrDefault("Kind")), StringComparer.OrdinalIgnoreCase)
            .ThenBy(value => Convert.ToString(value.GetValueOrDefault("Name")), StringComparer.OrdinalIgnoreCase)
            .ThenBy(value => Convert.ToString(value.GetValueOrDefault("UUID")), StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var orderedLocations = locations
            .OrderBy(value => LocationSort(value, "System"), StringComparer.OrdinalIgnoreCase)
            .ThenBy(value => LocationSort(value, "Name"), StringComparer.OrdinalIgnoreCase)
            .ThenBy(value => ProviderName(value), StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var directory = Path.Combine(outputRoot, "resources");
        Directory.CreateDirectory(directory);
        await WriteAsync(Path.Combine(directory, "resources.json"), orderedResources);
        await WriteAsync(Path.Combine(directory, "locations.json"), orderedLocations);
        return new(orderedResources.Length, orderedLocations.Length);
    }

    private static Dictionary<string, object?> BuildResource(
        DataCoreRecord entityRecord,
        JsonElement entity,
        DataCoreRecord? presetRecord,
        JsonElement? preset,
        LocalizationCatalog localization)
    {
        var attach = ItemClassifier.AttachDefinition(entity);
        var className = JsonQuery.ClassPart(entityRecord.Name);
        var identity = $"{className} {entityRecord.RelativePath} {presetRecord?.Name}";
        var kind = ResourceKind(identity);
        var name = ResolveItemName(attach, localization) ?? Humanize(className);
        var parts = BuildParts(entityRecord, entity, localization);
        var output = new Dictionary<string, object?>
        {
            ["UUID"] = entityRecord.Id,
            ["Key"] = className,
            ["Name"] = name,
            ["Kind"] = kind,
            ["Signature"] = FindNumber(entity, "signature"),
            ["HarvestableUUID"] = presetRecord?.Id,
            ["HarvestableKey"] = presetRecord is null ? null : JsonQuery.ClassPart(presetRecord.Name),
            ["RespawnInSlotTime"] = preset is null ? null : FindNumber(preset.Value, "respawnInSlotTime"),
            ["DespawnTimeSeconds"] = preset is null ? null : FindNumber(preset.Value, "despawnTimeSeconds"),
            ["AdditionalWaitForNearbyPlayersSeconds"] = preset is null ? null : FindNumber(preset.Value, "additionalWaitForNearbyPlayersSeconds"),
            ["Parts"] = parts
        };

        var container = JsonQuery.ObjectsOfType(entity, "ResourceContainer").FirstOrDefault();
        if (container.ValueKind != JsonValueKind.Undefined)
        {
            var capacity = BuildCapacity(container);
            var types = BuildComposition(container, null);
            if (types.Length > 0 || capacity.Count > 0)
                output["Composition"] = Compact(new() { ["Parts"] = types, ["Capacity"] = capacity.Count == 0 ? null : capacity });
        }

        return Compact(output);
    }

    private static object[] BuildParts(DataCoreRecord owner, JsonElement entity, LocalizationCatalog localization)
    {
        var container = JsonQuery.ObjectsOfType(entity, "ResourceContainer").FirstOrDefault();
        if (container.ValueKind == JsonValueKind.Undefined) return [];
        var attach = ItemClassifier.AttachDefinition(entity);
        var className = JsonQuery.ClassPart(owner.Name);
        return
        [
            Compact(new()
            {
                ["UUID"] = owner.Id,
                ["Key"] = className,
                ["Name"] = ResolveItemName(attach, localization) ?? Humanize(className),
                ["ResourceTypes"] = BuildComposition(container, null),
                ["Immutable"] = JsonQuery.Boolean(container, "immutable") ?? false,
                ["FillFraction"] = FindNumber(container, "defaultFillFraction") ?? 1d,
                ["Capacity"] = BuildCapacity(container)
            })
        ];
    }

    private static object[] BuildComposition(JsonElement container, IReadOnlyDictionary<string, Dictionary<string, object?>>? resources)
    {
        var composition = JsonQuery.DescendantProperty(container, "defaultComposition");
        if (composition is not { ValueKind: JsonValueKind.Array }) return [];
        return composition.Value.EnumerateArray().Select(entry =>
        {
            var reference = JsonQuery.Property(entry, "resource") ?? JsonQuery.Property(entry, "entry");
            var uuid = Reference(reference);
            Dictionary<string, object?>? resource = null;
            if (resources is not null) resources.TryGetValue(uuid ?? "", out resource);
            return (object)Compact(new()
            {
                ["ResourceTypeUUID"] = uuid,
                ["Key"] = resource?.GetValueOrDefault("Key"),
                ["Name"] = resource?.GetValueOrDefault("Name"),
                ["Weight"] = FindNumber(entry, "weight") ?? 1d
            });
        }).ToArray();
    }

    private static Dictionary<string, object?> BuildCapacity(JsonElement container)
    {
        var scu = FindNumber(container, "standardCargoUnits");
        var micro = FindNumber(container, "microSCU") ?? FindNumber(container, "microScu");
        if (scu is not null) return new() { ["UnitName"] = "SCU", ["Value"] = scu, ["SCU"] = scu };
        if (micro is not null) return new() { ["UnitName"] = "µSCU", ["Value"] = micro, ["SCU"] = micro / 1_000_000d };
        return [];
    }

    private static async Task<Dictionary<string, object?>?> BuildLocationAsync(
        DataCoreCatalog catalog,
        LocalizationCatalog localization,
        DataCoreRecord provider,
        JsonElement value,
        ConcurrentDictionary<string, Dictionary<string, object?>> resources,
        IReadOnlyDictionary<string, string> presetResources,
        CancellationToken token)
    {
        var groupsNode = JsonQuery.Property(value, "harvestableGroups");
        if (groupsNode is not { ValueKind: JsonValueKind.Array }) return null;
        var groups = new List<object>();
        foreach (var group in groupsNode.Value.EnumerateArray())
        {
            var elements = JsonQuery.Property(group, "harvestables");
            if (elements is not { ValueKind: JsonValueKind.Array }) continue;
            var rows = elements.Value.EnumerateArray().ToArray();
            var total = rows.Sum(row => FindNumber(row, "relativeProbability") ?? 0d);
            var deposits = new List<object>();
            foreach (var row in rows)
            {
                var resourceUuid = await ResolveDepositResourceAsync(catalog, row, presetResources, token);
                if (string.IsNullOrWhiteSpace(resourceUuid)) continue;
                if (!resources.ContainsKey(resourceUuid) && catalog.TryById(resourceUuid, out var entityRecord))
                {
                    var entity = await catalog.OpenValueAsync(entityRecord, token);
                    resources.TryAdd(resourceUuid, BuildResource(entityRecord, entity, null, null, localization));
                }
                resources.TryGetValue(resourceUuid, out var resource);
                var deposit = Compact(new()
                {
                    ["ResourceUUID"] = resourceUuid,
                    ["ResourceTypeUUIDs"] = ResourceTypeUuids(resource),
                    ["RelativeProbability"] = total > 0 ? (FindNumber(row, "relativeProbability") ?? 0d) / total : null,
                    ["Geometries"] = GeometryTags(row),
                    ["Clustering"] = await BuildClusteringAsync(catalog, JsonQuery.Property(row, "clustering"), token),
                    ["HarvestableSetup"] = await BuildSetupAsync(catalog, JsonQuery.Property(row, "harvestableSetup"), token),
                    ["Items"] = resource?.GetValueOrDefault("Parts")
                });
                deposits.Add(deposit);
            }
            groups.Add(Compact(new()
            {
                ["GroupName"] = JsonQuery.Text(group, "groupName"),
                ["GroupProbability"] = NormalizeProbability(FindNumber(group, "groupProbability")),
                ["Deposits"] = deposits.ToArray()
            }));
        }

        var providerName = JsonQuery.ClassPart(provider.Name);
        var resolved = ResolveProviderLocation(providerName, provider.RelativePath);
        return new()
        {
            ["Provider"] = Compact(new()
            {
                ["UUID"] = provider.Id,
                ["Name"] = providerName,
                ["PresetFile"] = Path.GetFileNameWithoutExtension(provider.RelativePath).ToLowerInvariant()
            }),
            ["Locations"] = new object[]
            {
                Compact(new()
                {
                    ["Key"] = resolved.Key,
                    ["Object"] = null,
                    ["Location"] = resolved.Name,
                    ["Tag"] = null,
                    ["MatchStrategy"] = resolved.MatchStrategy,
                    ["System"] = resolved.System,
                    ["Name"] = resolved.Name,
                    ["Type"] = resolved.Type
                })
            },
            ["Areas"] = BuildAreas(value),
            ["Groups"] = groups.ToArray()
        };
    }

    private static async Task<string?> ResolveDepositResourceAsync(
        DataCoreCatalog catalog,
        JsonElement row,
        IReadOnlyDictionary<string, string> presetResources,
        CancellationToken token)
    {
        var direct = ResolveRecord(catalog, JsonQuery.Property(row, "harvestableEntityClass"));
        if (direct is not null) return direct.Id;
        var preset = ResolveRecord(catalog, JsonQuery.Property(row, "harvestable"));
        if (preset is null) return null;
        if (presetResources.TryGetValue(preset.Id, out var known)) return known;
        var value = await catalog.OpenValueAsync(preset, token);
        return ResolveRecord(catalog, JsonQuery.Property(value, "entityClass"))?.Id;
    }

    private static async Task<object?> BuildClusteringAsync(DataCoreCatalog catalog, JsonElement? reference, CancellationToken token)
    {
        var record = ResolveRecord(catalog, reference);
        if (record is null) return null;
        var value = await catalog.OpenValueAsync(record, token);
        var parameters = JsonQuery.Property(value, "clusterParamsArray");
        var rows = parameters is { ValueKind: JsonValueKind.Array }
            ? parameters.Value.EnumerateArray().Select(row => (object)Compact(new()
            {
                ["RelativeProbability"] = FindNumber(row, "relativeProbability"),
                ["MinSize"] = FindNumber(row, "minSize"),
                ["MaxSize"] = FindNumber(row, "maxSize"),
                ["MinProximity"] = FindNumber(row, "minProximity"),
                ["MaxProximity"] = FindNumber(row, "maxProximity")
            })).ToArray()
            : [];
        return Compact(new()
        {
            ["UUID"] = record.Id,
            ["Key"] = JsonQuery.ClassPart(record.Name),
            ["ProbabilityOfClustering"] = NormalizeProbability(FindNumber(value, "probabilityOfClustering")),
            ["Params"] = rows,
            ["MinSize"] = rows.OfType<Dictionary<string, object?>>().Select(row => Number(row.GetValueOrDefault("MinSize"))).DefaultIfEmpty().Min(),
            ["MaxSize"] = rows.OfType<Dictionary<string, object?>>().Select(row => Number(row.GetValueOrDefault("MaxSize"))).DefaultIfEmpty().Max(),
            ["MinProximity"] = rows.OfType<Dictionary<string, object?>>().Select(row => Number(row.GetValueOrDefault("MinProximity"))).DefaultIfEmpty().Min(),
            ["MaxProximity"] = rows.OfType<Dictionary<string, object?>>().Select(row => Number(row.GetValueOrDefault("MaxProximity"))).DefaultIfEmpty().Max()
        });
    }

    private static async Task<object?> BuildSetupAsync(DataCoreCatalog catalog, JsonElement? reference, CancellationToken token)
    {
        var record = ResolveRecord(catalog, reference);
        if (record is null) return null;
        var value = await catalog.OpenValueAsync(record, token);
        var slots = JsonQuery.ObjectsOfType(value, "SubHarvestableSlot").Select(slot => (object)Compact(new()
        {
            ["Harvestable"] = Compact(new() { ["Ref"] = Reference(JsonQuery.Property(slot, "harvestable")) }),
            ["RelativeProbability"] = FindNumber(slot, "relativeProbability"),
            ["RespawnTimeMultiplier"] = FindNumber(slot, "harvestableRespawnTimeMultiplier"),
            ["MinCount"] = FindNumber(slot, "minCount") ?? 1d,
            ["MaxCount"] = FindNumber(slot, "maxCount") ?? 1d
        })).ToArray();
        return Compact(new()
        {
            ["UUID"] = record.Id,
            ["Key"] = JsonQuery.ClassPart(record.Name),
            ["RespawnInSlotTime"] = FindNumber(value, "respawnInSlotTime"),
            ["MovementHarvestDistance"] = FindNumber(value, "distance"),
            ["RequiredDamageRatio"] = FindNumber(value, "requiredDamageRatio"),
            ["AllInteractionsClearSpawnPoint"] = FindBool(value, "allInteractionsClearSpawnPoint"),
            ["SubHarvestableSlots"] = slots
        });
    }

    private static object[] BuildAreas(JsonElement provider)
    {
        var areas = JsonQuery.Property(provider, "areas");
        if (areas is not { ValueKind: JsonValueKind.Array }) return [];
        return areas.Value.EnumerateArray().Select(area => (object)Compact(new()
        {
            ["Name"] = JsonQuery.Text(area, "name"),
            ["GlobalModifier"] = FindNumber(area, "globalModifier"),
            ["Modifiers"] = JsonQuery.ObjectsOfType(area, "HarvestableModifier").Select(modifier => (object)Compact(new()
            {
                ["Modifier"] = FindNumber(modifier, "harvestableModifier"),
                ["Geometries"] = GeometryTags(modifier)
            })).ToArray()
        })).ToArray();
    }

    private static object[] GeometryTags(JsonElement value) =>
        JsonQuery.ObjectsOfType(value, "HarvestableGeometry")
            .Select(geometry => Reference(JsonQuery.Property(geometry, "tag")))
            .Where(tag => !string.IsNullOrWhiteSpace(tag))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Cast<object>()
            .ToArray();

    private static object[] ResourceTypeUuids(Dictionary<string, object?>? resource)
    {
        if (resource?.GetValueOrDefault("Parts") is not object[] parts) return [];
        return parts.OfType<Dictionary<string, object?>>()
            .SelectMany(part => part.GetValueOrDefault("ResourceTypes") as object[] ?? [])
            .OfType<Dictionary<string, object?>>()
            .Select(type => type.GetValueOrDefault("ResourceTypeUUID"))
            .Where(value => value is not null)
            .Distinct()
            .ToArray()!;
    }

    private static (string? Key, string? System, string Name, string Type, string MatchStrategy) ResolveProviderLocation(string provider, string path)
    {
        var raw = provider.StartsWith("HPP_", StringComparison.OrdinalIgnoreCase) ? provider[4..] : provider;
        var segments = raw.Split('_', StringSplitOptions.RemoveEmptyEntries);
        var system = segments.FirstOrDefault(value => value.Equals("Stanton", StringComparison.OrdinalIgnoreCase) || value.Equals("Pyro", StringComparison.OrdinalIgnoreCase) || value.Equals("Nyx", StringComparison.OrdinalIgnoreCase));
        string name;
        if (system is not null && segments.Length > 1)
        {
            var index = Array.FindIndex(segments, value => value.Equals(system, StringComparison.OrdinalIgnoreCase));
            name = string.Join(" ", segments.Skip(index).Select(Humanize));
        }
        else name = string.Join(" ", segments.Select(Humanize));
        var type = raw.Contains("cave", StringComparison.OrdinalIgnoreCase) ? "cave"
            : raw.Contains("derelict", StringComparison.OrdinalIgnoreCase) ? "special"
            : raw.Contains("ring", StringComparison.OrdinalIgnoreCase) ? "asteroid_ring"
            : "unknown";
        return (raw, system is null ? null : Humanize(system), name, type, "provider-name");
    }

    private static DataCoreRecord? ResolveRecord(DataCoreCatalog catalog, JsonElement? reference)
    {
        var value = Reference(reference);
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (Guid.TryParse(value, out _) && catalog.TryById(value, out var byId)) return byId;
        if (catalog.TryByPath(value, out var byPath)) return byPath;
        if (catalog.TryByName(value, out var byName)) return byName;
        return null;
    }

    private static string? Reference(JsonElement? node)
    {
        if (node is null) return null;
        if (node.Value.ValueKind == JsonValueKind.String) return node.Value.GetString();
        return JsonQuery.Text(node.Value, "_RecordId_") ?? JsonQuery.Text(node.Value, "_RecordPath_") ?? JsonQuery.Text(node.Value, "_RecordName_");
    }

    private static string ResourceKind(string identity) =>
        identity.Contains("salvage", StringComparison.OrdinalIgnoreCase) ? "salvageable"
        : identity.Contains("cave", StringComparison.OrdinalIgnoreCase) ? "cave_harvestable"
        : identity.Contains("mining", StringComparison.OrdinalIgnoreCase) || identity.Contains("mineable", StringComparison.OrdinalIgnoreCase) ? "mineable"
        : "harvestable";

    private static bool IsResourceIdentity(string identity, JsonElement? attach)
    {
        var type = attach is null ? "" : $"{JsonQuery.Text(attach.Value, "Type")} {JsonQuery.Text(attach.Value, "SubType")}";
        return ResourceKind(identity) != "harvestable"
            || type.Contains("Commodity", StringComparison.OrdinalIgnoreCase)
            || type.Contains("Resource", StringComparison.OrdinalIgnoreCase)
            || identity.Contains("harvest", StringComparison.OrdinalIgnoreCase);
    }

    private static string? ResolveItemName(JsonElement? attach, LocalizationCatalog localization)
    {
        if (attach is null) return null;
        var loc = JsonQuery.DescendantProperty(attach.Value, "Localization");
        return loc is null ? null : localization.Translate(JsonQuery.Text(loc.Value, "Name"));
    }

    private static Dictionary<string, object?> Merge(Dictionary<string, object?> existing, Dictionary<string, object?> incoming)
    {
        foreach (var pair in incoming)
            if (!existing.TryGetValue(pair.Key, out var current) || current is null || current is string text && text.Length == 0)
                existing[pair.Key] = pair.Value;
        return existing;
    }

    private static Dictionary<string, object?> Compact(Dictionary<string, object?> value) =>
        value.Where(pair => pair.Value is not null).ToDictionary(pair => pair.Key, pair => pair.Value);

    private static double? FindNumber(JsonElement node, string property)
    {
        var value = JsonQuery.DescendantProperty(node, property);
        return value is { ValueKind: JsonValueKind.Number } ? value.Value.GetDouble() : null;
    }

    private static bool? FindBool(JsonElement node, string property)
    {
        var value = JsonQuery.DescendantProperty(node, property);
        return value?.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null };
    }

    private static double Number(object? value) => value is null ? 0d : Convert.ToDouble(value);
    private static double? NormalizeProbability(double? value) => value is null ? null : value > 1d ? value / 100d : value;
    private static string Humanize(string value) => string.Join(" ", value.Replace('-', '_').Split('_', StringSplitOptions.RemoveEmptyEntries).Select(word => word.Length == 0 ? word : char.ToUpperInvariant(word[0]) + word[1..]));
    private static string LocationSort(Dictionary<string, object?> value, string key) => value.GetValueOrDefault("Locations") is object[] { Length: > 0 } locations && locations[0] is Dictionary<string, object?> location ? Convert.ToString(location.GetValueOrDefault(key)) ?? "" : "";
    private static string ProviderName(Dictionary<string, object?> value) => value.GetValueOrDefault("Provider") is Dictionary<string, object?> provider ? Convert.ToString(provider.GetValueOrDefault("Name")) ?? "" : "";

    private static async Task WriteAsync(string path, object value)
    {
        await using var stream = File.Create(path);
        await JsonSerializer.SerializeAsync(stream, value, Options);
        await stream.WriteAsync("\n"u8.ToArray());
    }

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
}
