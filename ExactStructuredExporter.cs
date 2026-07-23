using System.Collections.Concurrent;
using System.Text.Json;

namespace Medi0cr3ExtractsV2;

internal static class ExactStructuredExporter
{
    internal sealed record Summary(int Blueprints, int Contracts, int Starmap, int TradeLocations);

    public static async Task<Summary> ExportAsync(DataCoreCatalog catalog, LocalizationCatalog localization, TagCatalog tags, string outputRoot, HardwareBudget hardware)
    {
        var blueprints = await BuildAsync(catalog.OfType("CraftingBlueprintRecord").Where(record => record.IsRoot), record => BlueprintAsync(catalog, localization, record), hardware);
        var contractRecords = catalog.OfType("ContractEntry").Concat(catalog.OfType("MissionBrokerEntry"))
            .GroupBy(record => record.Id, StringComparer.OrdinalIgnoreCase).Select(group => group.First()).ToArray();
        var contracts = await BuildAsync(contractRecords, record => ContractAsync(catalog, localization, record), hardware);
        var starmap = await BuildAsync(catalog.OfType("StarMapObject").Where(record => record.IsRoot), record => StarmapAsync(catalog, localization, tags, record), hardware);
        var trade = await BuildAsync(catalog.OfType("MissionLocationTemplate").Where(record => record.IsRoot), record => TradeAsync(catalog, localization, tags, record), hardware);

        await WriteArrayAsync(Path.Combine(outputRoot, "blueprints.json"), blueprints);
        await WriteArrayAsync(Path.Combine(outputRoot, "contracts.json"), contracts);
        await WriteArrayAsync(Path.Combine(outputRoot, "starmap.json"), starmap);
        await WriteArrayAsync(Path.Combine(outputRoot, "trade_locations.json"), trade);
        await WriteIndividualsAsync(Path.Combine(outputRoot, "blueprints"), blueprints, "Key", hardware);
        await WriteIndividualsAsync(Path.Combine(outputRoot, "contracts"), contracts, "UUID", hardware);
        return new(blueprints.Length, contracts.Length, starmap.Length, trade.Length);
    }

    private static async Task<Dictionary<string, object?>?> BlueprintAsync(DataCoreCatalog catalog, LocalizationCatalog localization, DataCoreRecord record)
    {
        var value = await catalog.OpenValueAsync(record); var blueprint = JsonQuery.Property(value, "blueprint") ?? value;
        var outputNode = JsonQuery.DescendantProperty(blueprint, "entityClass") ?? JsonQuery.DescendantProperty(blueprint, "outputEntity") ?? JsonQuery.DescendantProperty(blueprint, "output");
        object output = Array.Empty<object>();
        var outputResolved = await ResolveNameAsync(catalog, localization, outputNode);
        if (outputResolved.Record is { } entityRecord)
        {
            var entity = await catalog.OpenValueAsync(entityRecord); var attach = ItemClassifier.AttachDefinition(entity);
            output = Compact(new()
            {
                ["UUID"] = entityRecord.Id, ["Class"] = Path.GetFileNameWithoutExtension(entityRecord.RelativePath).ToLowerInvariant(),
                ["Type"] = attach is null ? null : JsonQuery.Text(attach.Value, "Type"), ["Subtype"] = attach is null ? null : JsonQuery.Text(attach.Value, "SubType"),
                ["Grade"] = attach is null ? null : Convert.ToString(NumberValue(JsonQuery.Property(attach.Value, "Grade")), System.Globalization.CultureInfo.InvariantCulture),
                ["Name"] = attach is null ? null : localization.Translate(JsonQuery.DescendantProperty(attach.Value, "Localization") is { } loc ? JsonQuery.Text(loc, "Name") : null)
            });
        }
        var tiers = new List<object?>(); var tierNode = JsonQuery.Property(blueprint, "tiers");
        if (tierNode is not null) { var index = 0; foreach (var tier in Children(tierNode.Value)) tiers.Add(Compact(new() { ["TierIndex"] = index++, ["CraftTimeSeconds"] = CraftTime(tier), ["Requirements"] = await FormatRequirementsAsync(tier, catalog, localization) })); }
        return Compact(new()
        {
            ["UUID"] = record.Id, ["Key"] = JsonQuery.ClassPart(record.Name), ["Kind"] = "creation",
            ["CategoryUUID"] = Reference(JsonQuery.DescendantProperty(blueprint, "category")), ["Output"] = output,
            ["Availability"] = new Dictionary<string, object?> { ["Default"] = false, ["RewardPools"] = Array.Empty<object>() },
            ["Tiers"] = tiers, ["Dismantle"] = await BuildDismantleAsync(blueprint, catalog, localization)
        });
    }

    private static async Task<Dictionary<string, object?>?> BuildDismantleAsync(JsonElement blueprint, DataCoreCatalog catalog, LocalizationCatalog localization)
    {
        var returns = new List<object?>(); var tiers = JsonQuery.Property(blueprint, "tiers"); if (tiers is null) return null;
        foreach (var tier in Children(tiers.Value))
        {
            var root = JsonQuery.DescendantProperty(tier, "mandatoryCost"); if (root is null) continue;
            foreach (var leaf in CostLeaves(root.Value))
            {
                var type = JsonQuery.Text(leaf, "_Type_"); var isResource = type == "CraftingCost_Resource"; var reference = JsonQuery.Property(leaf, isResource ? "resource" : "entityClass");
                if (reference is null) continue; var resolved = await ResolveNameAsync(catalog, localization, reference);
                if (isResource)
                {
                    var quantity = NumberValue(JsonQuery.DescendantProperty(JsonQuery.Property(leaf, "quantity") ?? default, "standardCargoUnits"));
                    returns.Add(Compact(new() { ["Kind"] = "resource", ["UUID"] = Reference(reference) ?? resolved.Record?.Id, ["Name"] = resolved.Name, ["QuantityScu"] = quantity is null ? null : Math.Round(Convert.ToDouble(quantity) * 0.5, 9) }));
                }
                else if (type == "CraftingCost_Item")
                {
                    var quantity = NumberValue(JsonQuery.Property(leaf, "quantity")); var count = quantity is null ? 0 : (long)Math.Floor(Convert.ToDouble(quantity) * 0.5);
                    if (count > 0) returns.Add(Compact(new() { ["Kind"] = "item", ["UUID"] = Reference(reference) ?? resolved.Record?.Id, ["Name"] = resolved.Name, ["Quantity"] = count }));
                }
            }
        }
        return new() { ["TimeSeconds"] = 15, ["Efficiency"] = 0.5, ["Returns"] = returns.ToArray() };
    }

    private static IEnumerable<JsonElement> CostLeaves(JsonElement cost)
    {
        var type = JsonQuery.Text(cost, "_Type_"); if (type is "CraftingCost_Item" or "CraftingCost_Resource" or "CraftingCost_Blueprint" or "CraftingCost_BlueprintRef") { yield return cost; yield break; }
        foreach (var child in CostChildren(cost)) foreach (var leaf in CostLeaves(child)) yield return leaf;
    }

    private static async Task<Dictionary<string, object?>?> FormatRequirementsAsync(JsonElement tier, DataCoreCatalog catalog, LocalizationCatalog localization)
    {
        var costs = JsonQuery.DescendantProperty(tier, "mandatoryCost"); if (costs is null) return null;
        var children = new List<object?>();
        if (IsSyntheticSelect(costs.Value))
            foreach (var child in CostChildren(costs.Value)) children.Add(await FormatCostAsync(child, catalog, localization));
        else children.Add(await FormatCostAsync(costs.Value, catalog, localization));
        return new() { ["Kind"] = "root", ["Children"] = children.Where(x => x is not null).ToArray() };
    }

    private static async Task<Dictionary<string, object?>?> FormatCostAsync(JsonElement cost, DataCoreCatalog catalog, LocalizationCatalog localization)
    {
        var type = JsonQuery.Text(cost, "_Type_") ?? "";
        var kind = type switch { "CraftingCost_Select" => "group", "CraftingCost_Item" => "item", "CraftingCost_Resource" => "resource", "CraftingCost_Blueprint" or "CraftingCost_BlueprintRef" => "blueprint_ref", _ => "unknown" };
        if (kind == "group")
        {
            var children = new List<object?>(); foreach (var child in CostChildren(cost)) children.Add(await FormatCostAsync(child, catalog, localization));
            var modifiers = await FormatModifiersAsync(cost, catalog, localization);
            return Compact(new() { ["Kind"] = "group", ["Key"] = JsonQuery.Text(JsonQuery.Property(cost, "nameInfo") ?? default, "debugName"), ["Name"] = Localized(localization, JsonQuery.Text(JsonQuery.Property(cost, "nameInfo") ?? default, "displayName")), ["RequiredCount"] = NumberValue(JsonQuery.Property(cost, "count")), ["Modifiers"] = HasModifierContainer(cost) || modifiers.Length > 0 ? modifiers : null, ["Children"] = children.Where(x => x is not null).ToArray() });
        }
        if (kind is "item" or "resource" or "blueprint_ref")
        {
            var referenceNode = JsonQuery.Property(cost, kind == "item" ? "entityClass" : kind == "resource" ? "resource" : "blueprintRecord") ?? JsonQuery.Property(cost, "blueprint");
            var id = Reference(referenceNode); var resolved = await ResolveNameAsync(catalog, localization, referenceNode); id ??= resolved.Record?.Id;
            var result = new Dictionary<string, object?> { ["Kind"] = kind, ["UUID"] = id, ["Name"] = resolved.Name };
            if (kind == "resource") result["QuantityScu"] = NumberValue(JsonQuery.DescendantProperty(JsonQuery.Property(cost, "quantity") ?? default, "standardCargoUnits"));
            else result["Quantity"] = NumberValue(JsonQuery.Property(cost, "quantity"));
            result["MinQuality"] = NumberValue(JsonQuery.Property(cost, "minQuality"));
            var modifiers = await FormatModifiersAsync(cost, catalog, localization); if (HasModifierContainer(cost) || modifiers.Length > 0) result["Modifiers"] = modifiers;
            return Compact(result);
        }
        return Compact(new() { ["Kind"] = "unknown", ["XmlNodeName"] = type });
    }

    private static IEnumerable<JsonElement> CostChildren(JsonElement cost) => JsonQuery.Property(cost, "options") is { } options ? Children(options) : [];
    private static bool HasModifierContainer(JsonElement cost) => JsonQuery.Property(cost, "modifiers") is not null || JsonQuery.Property(cost, "gameplayPropertyModifiers") is not null;
    private static bool IsSyntheticSelect(JsonElement cost)
    {
        if (JsonQuery.Text(cost, "_Type_") != "CraftingCost_Select") return false;
        var children = CostChildren(cost).ToArray(); if (children.Length == 0 || children.Any(c => JsonQuery.Text(c, "_Type_") != "CraftingCost_Select")) return false;
        var name = JsonQuery.Text(JsonQuery.Property(cost, "nameInfo") ?? default, "debugName"); var count = NumberValue(JsonQuery.Property(cost, "count"));
        return count is null || Convert.ToDouble(count) == children.Length;
    }

    private static async Task<object[]> FormatModifiersAsync(JsonElement cost, DataCoreCatalog catalog, LocalizationCatalog localization)
    {
        var output = new List<object>();
        foreach (var modifier in JsonQuery.ObjectsOfType(cost, "CraftingGameplayPropertyModifierCommon"))
        {
            var reference = JsonQuery.Property(modifier, "gameplayPropertyRecord"); var resolved = await ResolveNameAsync(catalog, localization, reference); Dictionary<string, object?>? property = null;
            if (resolved.Record is not null)
            {
                var v = await catalog.OpenValueAsync(resolved.Record); var className = JsonQuery.ClassPart(resolved.Record.Name); var key = className.StartsWith("GPP_", StringComparison.OrdinalIgnoreCase) ? className[4..].ToLowerInvariant() : className.ToLowerInvariant();
                var scaleNode = JsonQuery.ObjectsOfType(v, "CraftingDisplayTransformation_Scale").FirstOrDefault(); var scale = scaleNode.ValueKind == JsonValueKind.Undefined ? null : NumberValue(JsonQuery.Property(scaleNode, "scale"));
                property = Compact(new() { ["Key"] = key, ["Name"] = Localized(localization, FirstText(v, "propertyName", "displayName", "name")), ["UnitFormat"] = Localized(localization, FirstText(v, "unitFormat")), ["DisplayScale"] = scale });
            }
            var rangeList = (JsonQuery.Property(modifier, "valueRanges") is { } ranges ? Children(ranges) : []).Where(range => (JsonQuery.Text(range, "_Type_") ?? "").StartsWith("CraftingGameplayPropertyModifierValueRange_", StringComparison.Ordinal)).ToArray();
            if (rangeList.Length == 0 && JsonQuery.Property(modifier, "valueRange") is { } single) rangeList = Children(single).ToArray(); if (rangeList.Length == 0) continue;
            var first = rangeList[0]; var firstType = JsonQuery.Text(first, "_Type_") ?? ""; var additive = firstType.EndsWith("LinearIntegerAdditive", StringComparison.Ordinal); var rangeType = additive ? "linear_integer_additive" : "linear";
            object[]? segments = null;
            if (rangeList.Length > 1 || additive) segments = rangeList.Select(range => (object)Compact(new() { ["QualityMin"] = NumberValue(JsonQuery.Property(range, "startQuality")), ["QualityMax"] = NumberValue(JsonQuery.Property(range, "endQuality")), [additive ? "AdditiveAtStart" : "ModifierAtStart"] = NumberValue(JsonQuery.Property(range, additive ? "additiveModifierAtStart" : "modifierAtStart")), [additive ? "AdditiveAtEnd" : "ModifierAtEnd"] = NumberValue(JsonQuery.Property(range, additive ? "additiveModifierAtEnd" : "modifierAtEnd")) })).ToArray();
            output.Add(Compact(new() { ["UUID"] = Reference(reference) ?? resolved.Record?.Id, ["Key"] = property?.GetValueOrDefault("Key"), ["QualityRange"] = Compact(new() { ["Min"] = NumberValue(JsonQuery.Property(first, "startQuality")) ?? NumberValue(JsonQuery.Property(first, "minInputValue")), ["Max"] = NumberValue(JsonQuery.Property(first, "endQuality")) ?? NumberValue(JsonQuery.Property(first, "maxInputValue")) }), ["ModifierRange"] = Compact(new() { ["AtMinQuality"] = NumberValue(JsonQuery.Property(first, "modifierAtStart")) ?? NumberValue(JsonQuery.Property(first, "minOutputMultiplier")), ["AtMaxQuality"] = NumberValue(JsonQuery.Property(first, "modifierAtEnd")) ?? NumberValue(JsonQuery.Property(first, "maxOutputMultiplier")) }), ["ValueRangeType"] = rangeType, ["ValueSegments"] = segments, ["Name"] = property?.GetValueOrDefault("Name"), ["UnitFormat"] = property?.GetValueOrDefault("UnitFormat"), ["DisplayScale"] = property?.GetValueOrDefault("DisplayScale") }));
        }
        return output.ToArray();
    }

    private static async Task<(DataCoreRecord? Record, string? Name)> ResolveNameAsync(DataCoreCatalog catalog, LocalizationCatalog localization, JsonElement? reference)
    {
        DataCoreRecord? record = null; var id = Reference(reference); var path = reference is null ? null : reference.Value.ValueKind == JsonValueKind.String ? reference.Value.GetString() : JsonQuery.Text(reference.Value, "_RecordPath_");
        if (id is not null) catalog.TryById(id, out record!); if (record is null && path is not null) catalog.TryByPath(path, out record!); if (record is null) return (null, null);
        var value = await catalog.OpenValueAsync(record); var attach = ItemClassifier.AttachDefinition(value); var raw = attach is null ? FirstText(value, "displayName", "name") : FirstText(attach.Value, "displayName", "name");
        return (record, Localized(localization, raw) ?? JsonQuery.ClassPart(record.Name));
    }

    private static object? CraftTime(JsonElement tier)
    {
        var time = JsonQuery.DescendantProperty(tier, "craftTime"); if (time is null) return NumberValue(JsonQuery.DescendantProperty(tier, "craftTimeSeconds"));
        return (NumberValue(JsonQuery.Property(time.Value, "days")) is { } d ? Convert.ToDouble(d) * 86400 : 0) + (NumberValue(JsonQuery.Property(time.Value, "hours")) is { } h ? Convert.ToDouble(h) * 3600 : 0) + (NumberValue(JsonQuery.Property(time.Value, "minutes")) is { } m ? Convert.ToDouble(m) * 60 : 0) + (NumberValue(JsonQuery.Property(time.Value, "seconds")) is { } s ? Convert.ToDouble(s) : 0);
    }

    private static object? NumberValue(JsonElement? value) => value?.ValueKind switch { JsonValueKind.Number when value.Value.TryGetInt64(out var i) => i, JsonValueKind.Number => value.Value.GetDouble(), JsonValueKind.String when double.TryParse(value.Value.GetString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) => d, _ => null };
    private static string? Localized(LocalizationCatalog localization, string? value)
    {
        if (value is "@LOC_EMPTY" or "@blank_space" or "@LOC_PLACEHOLDER" or "@LOC_UNINITIALIZED") return null;
        return localization.Translate(value) ?? value;
    }
    private static string? ResolvedText(LocalizationCatalog localization, string? value) => value?.StartsWith('@') == true ? localization.Translate(value) : value?.Trim();

    private static async Task<Dictionary<string, object?>?> ContractAsync(DataCoreCatalog catalog, LocalizationCatalog localization, DataCoreRecord record)
    {
        var value = await catalog.OpenValueAsync(record);
        var titleRaw = FirstText(value, "title", "Title", "titleText"); var descriptionRaw = FirstText(value, "description", "Description", "descriptionText");
        var title = localization.Translate(titleRaw) ?? titleRaw; var description = localization.Translate(descriptionRaw) ?? descriptionRaw;
        return Compact(new()
        {
            ["UUID"] = record.Id, ["DebugName"] = FirstText(value, "debugName", "name") ?? JsonQuery.ClassPart(record.Name),
            ["Type"] = FirstText(value, "handlerType", "contractType", "missionType"), ["MissionType"] = Reference(JsonQuery.DescendantProperty(value, "missionType")),
            ["MissionGiver"] = FirstText(value, "missionGiver", "giver"), ["Title"] = title, ["TitleKey"] = Key(titleRaw), ["DisplayTitle"] = title,
            ["Description"] = description, ["DescriptionKey"] = Key(descriptionRaw), ["DisplayDescription"] = description,
            ["LocationPools"] = Array.Empty<object>(), ["MissionTokens"] = new Dictionary<string, object?>(), ["HaulingOrders"] = Array.Empty<object>(),
            ["GeneratorClass"] = JsonQuery.ClassPart(record.Name), ["NotForRelease"] = JsonQuery.DescendantProperty(value, "notForRelease")?.ToString(), ["WorkInProgress"] = JsonQuery.DescendantProperty(value, "workInProgress")?.ToString()
        });
    }

    private static async Task<Dictionary<string, object?>?> StarmapAsync(DataCoreCatalog catalog, LocalizationCatalog localization, TagCatalog tags, DataCoreRecord record)
    {
        var value = await catalog.OpenValueAsync(record); var className = JsonQuery.ClassPart(record.Name);
        var nameRaw = FirstText(value, "displayName", "name"); var descriptionRaw = FirstText(value, "description");
        var quantum = Compact(new()
        {
            ["ObstructionRadius"] = FindNumber(value, "obstructionRadius", "quantumTravelObstructionRadius"), ["ArrivalRadius"] = FindNumber(value, "arrivalRadius", "quantumTravelArrivalRadius"),
            ["ArrivalPointDetectionOffset"] = FindNumber(value, "arrivalPointDetectionOffset"), ["AdoptionRadius"] = FindNumber(value, "adoptionRadius"), ["SubPointRadiusMultiplier"] = FindNumber(value, "subPointRadiusMultiplier")
        });
        return new Dictionary<string, object?>
        {
            ["UUID"] = record.Id, ["Name"] = ResolvedNonEmptyText(localization, nameRaw) ?? Headline(className), ["Description"] = ResolvedNonEmptyText(localization, descriptionRaw),
            ["ParentUUID"] = ResolveReferenceId(catalog, JsonQuery.DescendantProperty(value, "parent")), ["NavIcon"] = FirstText(value, "navIcon"), ["RespawnLocationType"] = FirstText(value, "respawnLocationType"),
            ["IsScannable"] = FindBool(value, "isScannable"), ["HideInStarmap"] = FindBool(value, "hideInStarmap"), ["HideInWorld"] = FindBool(value, "hideInWorld"),
            ["HideWhenInAdoptionRadius"] = FindBool(value, "hideWhenInAdoptionRadius"), ["BlockTravel"] = FindBool(value, "blockTravel"), ["OnlyShowWhenParentSelected"] = FindBool(value, "onlyShowWhenParentSelected"),
            ["ShowOrbitLine"] = FindBool(value, "showOrbitLine"), ["NoAutoBodyRecovery"] = FindBool(value, "noAutoBodyRecovery"), ["Size"] = FindNumber(value, "size"), ["MinimumDisplaySize"] = FindNumber(value, "minimumDisplaySize"),
            ["QuantumTravel"] = quantum.Count == 0 ? null : quantum, ["LocationHierarchyTag"] = ReferencedTag(value, "locationHierarchyTag", tags),
            ["Type"] = null, ["Jurisdiction"] = await JurisdictionAsync(catalog, localization, JsonQuery.DescendantProperty(value, "jurisdiction")),
            ["Affiliation"] = await AffiliationAsync(catalog, localization, JsonQuery.DescendantProperty(value, "affiliation")), ["RadarContactType"] = await RadarContactAsync(catalog, localization, tags, JsonQuery.DescendantProperty(value, "radarContactType")),
            ["AsteroidRing"] = await AsteroidRingAsync(catalog, JsonQuery.DescendantProperty(value, "asteroidRings") ?? JsonQuery.DescendantProperty(value, "asteroidRing")), ["Amenities"] = Array.Empty<object>()
        };
    }

    private static async Task<Dictionary<string, object?>?> TradeAsync(DataCoreCatalog catalog, LocalizationCatalog localization, TagCatalog tags, DataCoreRecord record)
    {
        var value = await catalog.OpenValueAsync(record);
        var produced = TagRefs(value, "produces", tags); var consumed = TagRefs(value, "consumes", tags);
        if (produced.Positive.Length + produced.Negative.Length + consumed.Positive.Length + consumed.Negative.Length == 0) return null;
        var display = FirstLocalizedVariant(value) ?? FirstText(value, "displayName");
        return new()
        {
            ["UUID"] = record.Id, ["ClassName"] = JsonQuery.ClassPart(record.Name), ["DisplayName"] = ResolvedText(localization, display),
            ["Disabled"] = FindBool(value, "disabled") ?? false,
            ["ProducesTags"] = new Dictionary<string, object?> { ["Positive"] = produced.Positive, ["Negative"] = produced.Negative },
            ["ConsumesTags"] = new Dictionary<string, object?> { ["Positive"] = consumed.Positive, ["Negative"] = consumed.Negative }
        };
    }

    private static (object[] Positive, object[] Negative) TagRefs(JsonElement value, string prefix, TagCatalog tags)
    {
        object[] Collect(string polarity)
        {
            var section = JsonQuery.DescendantProperty(value, prefix + "Tags");
            var node = section is null ? null : JsonQuery.Property(section.Value, char.ToLowerInvariant(polarity[0]) + polarity[1..] + "Tags");
            node ??= JsonQuery.DescendantProperty(value, prefix + polarity + "Tags") ?? JsonQuery.DescendantProperty(value, prefix + polarity + "TagReferences");
            if (node is null) return [];
            return Guids(node.Value).Select(id => (object)new Dictionary<string, object?> { ["UUID"] = id, ["Name"] = null }).ToArray();
        }
        return (Collect("Positive"), Collect("Negative"));
    }

    private static async Task<Dictionary<string, object?>?> ReferenceSummaryAsync(DataCoreCatalog catalog, LocalizationCatalog localization, JsonElement? reference)
    {
        var id = ResolveReferenceId(catalog, reference); if (id is null || !catalog.TryById(id, out var record)) return id is null ? null : new() { ["UUID"] = id };
        var value = await catalog.OpenValueAsync(record); var name = FirstText(value, "displayName", "name");
        return Compact(new() { ["UUID"] = id, ["Name"] = localization.Translate(name) ?? name ?? JsonQuery.ClassPart(record.Name), ["Classification"] = FirstText(value, "classification") });
    }
    private static async Task<Dictionary<string, object?>?> JurisdictionAsync(DataCoreCatalog catalog, LocalizationCatalog localization, JsonElement? reference)
    {
        var id = ResolveReferenceId(catalog, reference); if (id is null || !catalog.TryById(id, out var record)) return null; var value = await catalog.OpenValueAsync(record);
        return new() { ["UUID"] = id, ["Name"] = ResolvedText(localization, FirstText(value, "name")), ["BaseFine"] = FindNumber(value, "baseFine"), ["MaxStolenGoodsPossessionScu"] = FindNumber(value, "maxStolenGoodsPossessionSCU"), ["IsPrison"] = FindBool(value, "isPrison") ?? false };
    }
    private static async Task<Dictionary<string, object?>?> AffiliationAsync(DataCoreCatalog catalog, LocalizationCatalog localization, JsonElement? reference)
    {
        var id = ResolveReferenceId(catalog, reference); if (id is null || !catalog.TryById(id, out var record)) return null; var value = await catalog.OpenValueAsync(record); var raw = FirstText(value, "displayName", "name");
        return new() { ["UUID"] = id, ["DisplayName"] = ResolvedText(localization, raw) };
    }
    private static async Task<Dictionary<string, object?>?> RadarContactAsync(DataCoreCatalog catalog, LocalizationCatalog localization, TagCatalog tags, JsonElement? reference)
    {
        var id = ResolveReferenceId(catalog, reference); if (id is null || !catalog.TryById(id, out var record)) return null; var value = await catalog.OpenValueAsync(record); var tag = ResolveReferenceId(catalog, JsonQuery.DescendantProperty(value, "tag"));
        return new() { ["UUID"] = id, ["Name"] = FirstText(value, "name"), ["DisplayName"] = ResolvedText(localization, FirstText(value, "displayName")), ["TagUUID"] = tag, ["TagName"] = null, ["IsObjectOfInterest"] = FindBool(value, "isObjectOfInterest") ?? false };
    }
    private static async Task<Dictionary<string, object?>?> AsteroidRingAsync(DataCoreCatalog catalog, JsonElement? reference)
    {
        if (reference is { ValueKind: JsonValueKind.Array } array && array.GetArrayLength() > 0) reference = array[0];
        if (reference is { ValueKind: JsonValueKind.Object } inline && JsonQuery.Text(inline, "_Type_") == "StarMapAsteroidRing")
            return new() { ["DensityScale"] = FindNumber(inline, "densityScale"), ["SizeScale"] = FindNumber(inline, "sizeScale"), ["InnerRadius"] = FindNumber(inline, "innerRadius"), ["OuterRadius"] = FindNumber(inline, "outerRadius"), ["Depth"] = FindNumber(inline, "depth") };
        var id = ResolveReferenceId(catalog, reference); if (id is null || !catalog.TryById(id, out var record)) return null; var value = await catalog.OpenValueAsync(record);
        return new() { ["DensityScale"] = FindNumber(value, "densityScale"), ["SizeScale"] = FindNumber(value, "sizeScale"), ["InnerRadius"] = FindNumber(value, "innerRadius"), ["OuterRadius"] = FindNumber(value, "outerRadius"), ["Depth"] = FindNumber(value, "depth") };
    }
    private static string? ResolvedNonEmptyText(LocalizationCatalog localization, string? value)
    {
        var resolved = ResolvedText(localization, value); return string.IsNullOrEmpty(resolved) ? null : resolved;
    }
    private static string? ResolveReferenceId(DataCoreCatalog catalog, JsonElement? reference)
    {
        var id = Reference(reference); if (id is not null) return id; if (reference is null) return null;
        var path = reference.Value.ValueKind == JsonValueKind.String ? reference.Value.GetString() : JsonQuery.Text(reference.Value, "_RecordPath_"); return path is not null && catalog.TryByPath(path, out var record) ? record.Id : null;
    }

    private static Dictionary<string, object?>? ReferencedTag(JsonElement value, string property, TagCatalog tags)
    {
        var id = Reference(JsonQuery.DescendantProperty(value, property)); return id is null ? null : new() { ["UUID"] = id, ["Name"] = null };
    }

    private static async Task<Dictionary<string, object?>[]> BuildAsync(IEnumerable<DataCoreRecord> source, Func<DataCoreRecord, Task<Dictionary<string, object?>?>> builder, HardwareBudget hardware)
    {
        var records = source.GroupBy(record => record.Id, StringComparer.OrdinalIgnoreCase).Select(group => group.First()).ToArray(); var result = new ConcurrentBag<Dictionary<string, object?>>();
        await Parallel.ForEachAsync(records, hardware.Parallel(), async (record, _) => { try { var value = await builder(record); if (value is not null) result.Add(value); } catch (JsonException) { } catch (InvalidDataException) { } });
        return result.OrderBy(value => Convert.ToString(value.GetValueOrDefault("Key") ?? value.GetValueOrDefault("Name") ?? value.GetValueOrDefault("UUID")), StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static async Task WriteArrayAsync(string path, object values) { await using var stream = File.Create(path); await JsonSerializer.SerializeAsync(stream, values, Options); await stream.WriteAsync("\n"u8.ToArray()); }
    private static async Task WriteIndividualsAsync(string directory, Dictionary<string, object?>[] values, string key, HardwareBudget hardware)
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, true); Directory.CreateDirectory(directory);
        await Parallel.ForEachAsync(values.Select((value, index) => (value, index)), hardware.Parallel(), async (entry, token) =>
        {
            var identity = Convert.ToString(entry.value.GetValueOrDefault(key)) ?? $"record_{entry.index:D6}"; var safe = string.Concat(identity.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : char.ToLowerInvariant(c)));
            await using var stream = File.Create(Path.Combine(directory, safe + ".json")); await JsonSerializer.SerializeAsync(stream, entry.value, Options, token); await stream.WriteAsync("\n"u8.ToArray(), token);
        });
    }
    private static async Task WriteStarmapPositionsAsync(DataCoreCatalog catalog, Dictionary<string, object?>[] objects, string path)
    {
        var output = new SortedDictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in objects) { var id = Convert.ToString(item.GetValueOrDefault("UUID")); if (id is null || !catalog.TryById(id, out var record)) continue; var value = await catalog.OpenValueAsync(record); var position = JsonQuery.DescendantProperty(value, "position"); output[id] = position is null ? null : JsonSerializer.Deserialize<object>(position.Value.GetRawText()); }
        await WriteArrayOrObjectAsync(path, output);
    }
    private static async Task WriteArrayOrObjectAsync(string path, object value) { await using var stream = File.Create(path); await JsonSerializer.SerializeAsync(stream, value, Options); await stream.WriteAsync("\n"u8.ToArray()); }
    private static IEnumerable<JsonElement> Children(JsonElement node) => node.ValueKind == JsonValueKind.Array ? node.EnumerateArray() : node.ValueKind == JsonValueKind.Object ? node.EnumerateObject().Select(property => property.Value) : [];
    private static IEnumerable<string> Guids(JsonElement node) { if (node.ValueKind == JsonValueKind.String && Guid.TryParse(node.GetString(), out _)) yield return node.GetString()!; else if (node.ValueKind == JsonValueKind.Object) foreach (var property in node.EnumerateObject()) foreach (var id in Guids(property.Value)) yield return id; else if (node.ValueKind == JsonValueKind.Array) foreach (var child in node.EnumerateArray()) foreach (var id in Guids(child)) yield return id; }
    private static string? Reference(JsonElement? node) { if (node is null) return null; if (node.Value.ValueKind == JsonValueKind.String && Guid.TryParse(node.Value.GetString(), out _)) return node.Value.GetString(); return JsonQuery.Text(node.Value, "_RecordId_") ?? Guids(node.Value).FirstOrDefault(); }
    private static string? FirstText(JsonElement node, params string[] names) { foreach (var name in names) { var found = JsonQuery.DescendantProperty(node, name); if (found is { ValueKind: JsonValueKind.String }) return found.Value.GetString(); } return null; }
    private static string? FirstLocalizedVariant(JsonElement node)
    {
        var variants = JsonQuery.DescendantProperty(node, "variants"); if (variants is null) return null;
        foreach (var child in Children(variants.Value)) { var value = JsonQuery.Text(child, "string"); if (value?.StartsWith('@') == true) return value; }
        return null;
    }
    private static double? FindNumber(JsonElement node, params string[] names) { foreach (var name in names) { var found = JsonQuery.DescendantProperty(node, name); if (found is { ValueKind: JsonValueKind.Number }) return found.Value.GetDouble(); } return null; }
    private static bool? FindBool(JsonElement node, string name) { var found = JsonQuery.DescendantProperty(node, name); return found?.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null }; }
    private static string? Key(string? value) => value?.TrimStart('@');
    private static string Headline(string value) => string.Join(' ', System.Text.RegularExpressions.Regex.Split(value, "(?=[A-Z])|[_-]").Where(part => part.Length > 0).Select(part => part.Length == 0 ? part : char.ToUpperInvariant(part[0]) + part[1..]));
    private static Dictionary<string, object?> Compact(Dictionary<string, object?> value) { foreach (var key in value.Where(pair => pair.Value is null).Select(pair => pair.Key).ToArray()) value.Remove(key); return value; }
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
}
