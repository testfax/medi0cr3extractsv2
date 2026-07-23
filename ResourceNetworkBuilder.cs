using System.Text.Json;

namespace Medi0cr3ExtractsV2;

internal static class ResourceNetworkBuilder
{
    public static Dictionary<string, object?>? Build(JsonElement entity, string itemType)
    {
        var components = JsonQuery.Property(entity, "Components");
        if (components is null) return null;
        var direct = JsonQuery.Property(components.Value, "ItemResourceComponentParams");
        var found = JsonQuery.ObjectsOfType(components.Value, "ItemResourceComponentParams").FirstOrDefault();
        JsonElement? component = direct ?? (found.ValueKind == JsonValueKind.Undefined ? null : found);
        if (component is null) return null;
        var statesNode = JsonQuery.Property(component.Value, "states"); var states = statesNode is null ? [] : Children(statesNode.Value).Select(ParseState).Where(x => x is not null).ToArray();
        var output = Clean(new()
        {
            ["IsNetworked"] = JsonQuery.Boolean(component.Value, "isResourceNetworked") ?? false,
            ["IsRelay"] = JsonQuery.Boolean(component.Value, "isRelay") ?? false,
            ["DefaultPriority"] = JsonQuery.Number(component.Value, "defaultPriority"), ["States"] = states,
            ["Repair"] = Attributes(JsonQuery.Property(component.Value, "selfRepair"), ["_Type_", "__type"]),
            ["Usage"] = BuildUsage(statesNode, itemType), ["Generation"] = BuildGeneration(statesNode)
        });
        return output.Count == 0 ? null : output;
    }

    private static Dictionary<string, object?>? ParseState(JsonElement state)
    {
        var deltas = JsonQuery.Property(state, "deltas"); var signature = JsonQuery.Property(state, "signatureParams");
        var linked = JsonQuery.Property(state, "linkedInteractionStates"); var ranges = JsonQuery.Property(state, "powerRanges") ?? JsonQuery.Property(state, "rangeParams");
        var output = Clean(new()
        {
            ["Name"] = JsonQuery.Text(state, "name"), ["Deltas"] = deltas is null ? [] : Children(deltas.Value).Select(ParseDelta).Where(x => x is not null).ToArray(),
            ["Signature"] = ParseSignature(signature), ["LinkedInteractionStates"] = linked is null ? [] : Children(linked.Value).Select(x => Attributes(x)).Where(x => x is not null).ToArray(),
            ["PowerRanges"] = ranges is null ? [] : Children(ranges.Value).Select(x => Attributes(x)).Where(x => x is not null).ToArray()
        });
        return output.Count == 0 ? null : output;
    }

    private static Dictionary<string, object?>? ParseDelta(JsonElement delta)
    {
        var type = JsonQuery.Text(delta, "_Type_") ?? ""; Dictionary<string, object?> output;
        if (type.Contains("Consumption", StringComparison.OrdinalIgnoreCase))
        {
            var consumption = Amount(JsonQuery.Property(delta, "consumption")); output = new() { ["Type"] = "Consumption", ["Resource"] = consumption?.GetValueOrDefault("Resource"), ["Rate"] = consumption?.GetValueOrDefault("Rate"), ["RawUnit"] = consumption?.GetValueOrDefault("RawUnit"), ["MinimumFraction"] = JsonQuery.Number(delta, "minimumConsumptionFraction"), ["Composition"] = Composition(JsonQuery.Property(delta, "consumptionComposition")) };
        }
        else if (type.Contains("Generation", StringComparison.OrdinalIgnoreCase))
        {
            var generation = Amount(JsonQuery.Property(delta, "generation")); output = new() { ["Type"] = "Generation", ["Resource"] = generation?.GetValueOrDefault("Resource"), ["Rate"] = generation?.GetValueOrDefault("Rate"), ["RawUnit"] = generation?.GetValueOrDefault("RawUnit"), ["NoOverGeneration"] = AttributeValue(delta, "noOverGeneration"), ["Composition"] = Composition(JsonQuery.Property(delta, "composition")) };
        }
        else if (type.Contains("Conversion", StringComparison.OrdinalIgnoreCase) || type.Contains("Storage", StringComparison.OrdinalIgnoreCase))
        {
            var consumption = Amount(JsonQuery.Property(delta, "consumption")); var generation = Amount(JsonQuery.Property(delta, "generation")); var storage = type.Contains("Storage", StringComparison.OrdinalIgnoreCase);
            output = new() { ["Type"] = storage ? "Storage" : "Conversion", ["Resource"] = consumption?.GetValueOrDefault("Resource"), ["Rate"] = consumption?.GetValueOrDefault("Rate"), ["RawUnit"] = consumption?.GetValueOrDefault("RawUnit"), ["GeneratedResource"] = generation?.GetValueOrDefault("Resource"), ["GeneratedRate"] = generation?.GetValueOrDefault("Rate"), ["GeneratedRawUnit"] = generation?.GetValueOrDefault("RawUnit"), [storage ? "Discharge" : "MinimumFraction"] = storage ? AttributeValue(delta, "discharge") : JsonQuery.Number(delta, "minimumConsumptionFraction"), ["NoOverGeneration"] = storage ? null : AttributeValue(delta, "noOverGeneration"), ["ConsumptionComposition"] = Composition(JsonQuery.Property(delta, "consumptionComposition")), ["GeneratedComposition"] = storage ? null : Composition(JsonQuery.Property(delta, "generatedComposition")) };
        }
        else if (type.Contains("NetworkReflection", StringComparison.OrdinalIgnoreCase)) output = new() { ["Type"] = "NetworkReflection", ["Resource"] = JsonQuery.Text(delta, "resource"), ["BinaryEvaluation"] = AttributeValue(delta, "binaryEvaluation") };
        else output = new() { ["Type"] = "Other", ["Attributes"] = Attributes(delta) };
        output = Clean(output); return output.Count == 0 ? null : output;
    }

    private static Dictionary<string, object?>? Amount(JsonElement? block)
    {
        if (block is null) return null; var output = new Dictionary<string, object?> { ["Resource"] = JsonQuery.Text(block.Value, "resource") }; var rateNode = JsonQuery.Property(block.Value, "resourceAmountPerSecond"); var rate = Rate(rateNode); if (rate is not null) foreach (var pair in rate) output[pair.Key] = pair.Value; return Clean(output);
    }
    private static Dictionary<string, object?>? Rate(JsonElement? node)
    {
        if (node is null) return null;
        var units = JsonQuery.Text(node.Value, "_Type_") is null ? Children(node.Value) : [node.Value];
        foreach (var unit in units)
        {
            var type = JsonQuery.Text(unit, "_Type_") ?? "";
            var (field, factor) = type switch { "SStandardResourceUnit" => ("standardResourceUnits", 1d), "SPowerSegmentResourceUnit" => ("units", 1d), "SCentiResourceUnit" => ("centiResourceUnits", .01d), "SMicroResourceUnit" => ("microResourceUnits", .000001d), _ => ("", 0d) };
            if (field.Length > 0 && JsonQuery.Number(unit, field) is { } amount) return new() { ["Rate"] = amount * factor };
            var numeric = unit.EnumerateObject().FirstOrDefault(p => p.Value.ValueKind == JsonValueKind.Number); if (numeric.Name is not null) return new() { ["RawUnit"] = type, ["AmountPerSecond"] = numeric.Value.GetDouble() };
        }
        return null;
    }
    private static object[] Composition(JsonElement? node)
    {
        if (node is null) return []; var values = JsonQuery.Property(node.Value, "values"); if (values is null) return [];
        return Children(values.Value).Select(value =>
        {
            var resource = JsonQuery.Property(value, "containerResource");
            var reference = resource is null || resource.Value.ValueKind == JsonValueKind.Null ? "00000000-0000-0000-0000-000000000000" : resource.Value.ValueKind == JsonValueKind.String ? resource.Value.GetString() : JsonQuery.Text(resource.Value, "_RecordId_") ?? JsonQuery.Text(resource.Value, "value");
            return (object)new Dictionary<string, object?> { ["ContainerResource"] = reference, ["Ratio"] = JsonQuery.Number(value, "ratio") };
        }).ToArray();
    }
    private static Dictionary<string, object?>? ParseSignature(JsonElement? node)
    {
        if (node is null) return null; var em = JsonQuery.Property(node.Value, "EMSignature"); var ir = JsonQuery.Property(node.Value, "IRSignature"); var output = new Dictionary<string, object?>(); var emValue = em is null ? null : JsonQuery.Number(em.Value, "nominalSignature"); var irValue = ir is null ? null : JsonQuery.Number(ir.Value, "nominalSignature"); if (emValue is not null && emValue != 0) output["EM"] = emValue; if (irValue is not null && irValue != 0) output["IR"] = irValue; return output.Count == 0 ? null : output;
    }

    private static Dictionary<string, object?>? BuildUsage(JsonElement? statesNode, string itemType)
    {
        var online = FindOnlineState(statesNode); if (online is null) return null; var deltas = JsonQuery.Property(online.Value, "deltas"); var parsed = deltas is null ? [] : Children(deltas.Value).ToArray();
        var generator = parsed.Any(x => (JsonQuery.Text(x, "_Type_") ?? "").Contains("Generation", StringComparison.OrdinalIgnoreCase)); JsonElement? power = null, coolant = null;
        foreach (var delta in parsed) { var consumption = JsonQuery.Property(delta, "consumption"); var generation = JsonQuery.Property(delta, "generation"); var consumed = consumption is null ? null : JsonQuery.Text(consumption.Value, "resource"); var generated = generation is null ? null : JsonQuery.Text(generation.Value, "resource"); if (power is null && (consumed == "Power" || generator && generated == "Power")) power = delta; if (coolant is null && consumed == "Coolant") coolant = delta; }
        var powerBlock = power is null ? null : JsonQuery.Property(power.Value, generator ? "generation" : "consumption"); var coolantBlock = coolant is null ? null : JsonQuery.Property(coolant.Value, "consumption");
        var powerMax = RateValue(powerBlock); var coolantMaxRaw = RateValue(coolantBlock); var powerFraction = power is null ? 1 : JsonQuery.Number(power.Value, "minimumConsumptionFraction") ?? 1; var coolantFraction = coolant is null ? 1 : JsonQuery.Number(coolant.Value, "minimumConsumptionFraction") ?? 1; double? powerMinRaw = powerMax is null && coolantMaxRaw is null ? 0d : powerMax * powerFraction;
        var lowRange = 1d; var ranges = JsonQuery.Property(online.Value, "powerRanges"); if (ranges is not null) foreach (var range in Children(ranges.Value)) if ((JsonQuery.Number(range, "registerRange") ?? 0) == 1) { lowRange = JsonQuery.Number(range, "modifier") ?? 1; break; }
        double? powerMin = powerMinRaw is null ? null : Math.Round(powerMinRaw.Value, 3); double? roundedPowerMax = powerMax is null ? null : Math.Round(powerMax.Value, 3);
        double? coolantMin = itemType == "QuantumDrive" ? 0d : powerMinRaw is not null ? Math.Round(powerMinRaw.Value * lowRange, 3) : coolantMaxRaw is not null ? Math.Round(coolantMaxRaw.Value * coolantFraction, 3) : null;
        double? coolantMax = powerMax is not null ? roundedPowerMax : coolantMaxRaw is not null ? Math.Round(coolantMaxRaw.Value, 3) : null;
        return new() { ["Power"] = new Dictionary<string, object?> { ["Minimum"] = powerMin, ["Maximum"] = roundedPowerMax }, ["Coolant"] = new Dictionary<string, object?> { ["Minimum"] = coolantMin, ["Maximum"] = coolantMax } };
    }
    private static Dictionary<string, object?>? BuildGeneration(JsonElement? statesNode)
    {
        var online = FindOnlineState(statesNode); if (online is null) return null; var deltas = JsonQuery.Property(online.Value, "deltas"); if (deltas is null) return null;
        foreach (var delta in Children(deltas.Value))
        {
            var generation = JsonQuery.Property(delta, "generation"); if (generation is null) continue; var resource = JsonQuery.Text(generation.Value, "resource"); var value = RateValue(generation); if (resource == "Coolant") return new() { ["Coolant"] = value }; if (resource == "Power") return new() { ["Power"] = value ?? 0 };
        }
        return null;
    }
    private static JsonElement? FindOnlineState(JsonElement? statesNode) { if (statesNode is null) return null; foreach (var state in Children(statesNode.Value)) if ((JsonQuery.Text(state, "name") ?? "").Equals("Online", StringComparison.OrdinalIgnoreCase)) return state; return null; }
    private static double? RateValue(JsonElement? block) { if (block is null) return null; var rate = Rate(JsonQuery.Property(block.Value, "resourceAmountPerSecond")); return rate?.GetValueOrDefault("Rate") is double d ? d : rate?.GetValueOrDefault("AmountPerSecond") is double raw ? raw : rate?.GetValueOrDefault("Rate") is long l ? l : null; }
    private static IEnumerable<JsonElement> Children(JsonElement node)
    {
        if (node.ValueKind == JsonValueKind.Array) { foreach (var value in node.EnumerateArray()) yield return value; yield break; }
        if (node.ValueKind != JsonValueKind.Object) yield break;
        foreach (var property in node.EnumerateObject()) { if (property.Name.StartsWith('_')) continue; if (property.Value.ValueKind == JsonValueKind.Array) foreach (var value in property.Value.EnumerateArray()) yield return value; else if (property.Value.ValueKind == JsonValueKind.Object) yield return property.Value; }
    }
    private static Dictionary<string, object?>? Attributes(JsonElement? node, string[]? excluded = null)
    {
        if (node is null || node.Value.ValueKind != JsonValueKind.Object) return null; var skip = new HashSet<string>(excluded ?? [], StringComparer.OrdinalIgnoreCase) { "_Type_", "_RecordId_", "_RecordName_" }; var output = new Dictionary<string, object?>(); foreach (var p in node.Value.EnumerateObject()) { if (skip.Contains(p.Name) || p.Value.ValueKind is JsonValueKind.Array or JsonValueKind.Object or JsonValueKind.Null) continue; output[Pascal(p.Name)] = Scalar(p.Value); } return output.Count == 0 ? null : output;
    }
    private static object? Scalar(JsonElement value) => value.ValueKind switch { JsonValueKind.String => value.GetString(), JsonValueKind.Number when value.TryGetInt64(out var i) => i, JsonValueKind.Number => value.GetDouble(), JsonValueKind.True => 1, JsonValueKind.False => 0, _ => null };
    private static object? AttributeValue(JsonElement node, string property) => JsonQuery.Property(node, property) is { } value ? Scalar(value) : null;
    private static string Pascal(string value) => value.Length == 0 ? value : char.ToUpperInvariant(value[0]) + value[1..];
    private static Dictionary<string, object?> Clean(Dictionary<string, object?> value) { foreach (var key in value.Where(p => p.Value is null || p.Value is Array a && a.Length == 0 || p.Value is System.Collections.ICollection c && c.Count == 0).Select(p => p.Key).ToArray()) value.Remove(key); return value; }
}
