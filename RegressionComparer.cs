using System.Text.Json;

namespace Medi0cr3ExtractsV2;

internal static class RegressionComparer
{
    private static readonly string[] Files = ["manufacturers.json", "items.json", "fps-items.json", "ship-items.json", "ships.json", "blueprints.json", "starmap.json", "starmap_positions.json", "trade_locations.json", "labels.json", "tags.json", "resources/commodities.json", "resources/commodity_trade_locations.json", "resources/resources.json", "resources/locations.json"];

    public static async Task<bool> CompareAsync(string baseline, string candidate)
    {
        var reports = new List<object>(); var passed = true;
        foreach (var relative in Files)
        {
            var leftPath = Path.Combine(baseline, relative.Replace('/', Path.DirectorySeparatorChar));
            var rightPath = Path.Combine(candidate, relative.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(leftPath) || !File.Exists(rightPath))
            {
                var baselineExists = File.Exists(leftPath); var candidateExists = File.Exists(rightPath); var compatible = !baselineExists && candidateExists;
                reports.Add(new { file = relative, status = "missing", baseline = baselineExists, candidate = candidateExists, compatible });
                if (!compatible) passed = false;
                continue;
            }
            using var left = JsonDocument.Parse(await File.ReadAllBytesAsync(leftPath));
            using var right = JsonDocument.Parse(await File.ReadAllBytesAsync(rightPath));
            var report = Compare(relative, left.RootElement, right.RootElement); reports.Add(report);
            if (!(bool)report.GetType().GetProperty("compatible")!.GetValue(report)!) passed = false;
        }
        var output = Path.Combine(candidate, "regression-report.json");
        await File.WriteAllTextAsync(output, JsonSerializer.Serialize(new { generatedAt = DateTimeOffset.UtcNow, passed, baseline = Path.GetFullPath(baseline), candidate = Path.GetFullPath(candidate), files = reports }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"Regression comparison {(passed ? "PASSED" : "FAILED")}: {output}");
        return passed;
    }

    private static object Compare(string file, JsonElement left, JsonElement right)
    {
        if (left.ValueKind != right.ValueKind) return new { file, equal = false, compatible = false, baselineKind = left.ValueKind.ToString(), candidateKind = right.ValueKind.ToString(), reason = "root type differs" };
        if (left.ValueKind == JsonValueKind.Array) return CompareArray(file, left, right);
        if (left.ValueKind == JsonValueKind.Object) return CompareObject(file, left, right);
        var equal = JsonElement.DeepEquals(left, right); return new { file, equal, compatible = left.ValueKind == right.ValueKind, reason = equal ? "equal" : "value differs" };
    }

    private static object CompareArray(string file, JsonElement left, JsonElement right)
    {
        var leftMap = Index(left); var rightMap = Index(right);
        var missing = leftMap.Keys.Except(rightMap.Keys, StringComparer.OrdinalIgnoreCase).Take(25).ToArray();
        var extra = rightMap.Keys.Except(leftMap.Keys, StringComparer.OrdinalIgnoreCase).Take(25).ToArray();
        var changed = new List<object>(); var changedCount = 0;
        var pathCounts = new Dictionary<string, PathDifference>(StringComparer.Ordinal);
        foreach (var key in leftMap.Keys.Intersect(rightMap.Keys, StringComparer.OrdinalIgnoreCase))
        {
            if (JsonElement.DeepEquals(leftMap[key], rightMap[key])) continue;
            changedCount++;
            var paths = new HashSet<(string Path, string Kind)>();
            CollectDifferences(leftMap[key], rightMap[key], "$", paths);
            foreach (var (path, kind) in paths)
            {
                var id = kind + "\0" + path;
                pathCounts[id] = pathCounts.TryGetValue(id, out var current) ? current with { Count = current.Count + 1 } : new(path, kind, 1);
            }
            if (changed.Count < 25) changed.Add(new { identity = key, baselineKeys = Keys(leftMap[key]), candidateKeys = Keys(rightMap[key]), paths = paths.Take(50).Select(value => new { path = value.Path, kind = value.Kind }).ToArray() });
        }
        var equal = left.GetArrayLength() == right.GetArrayLength() && missing.Length == 0 && extra.Length == 0 && changedCount == 0;
        var schemaDifferences = DatasetSchemaDifferences(left, right);
        var compatible = missing.Length == 0 && schemaDifferences.Length == 0;
        var differencesByPath = pathCounts.Values.OrderByDescending(value => value.Count).ThenBy(value => value.Path, StringComparer.Ordinal).Take(250).ToArray();
        return new { file, equal, compatible, baselineCount = left.GetArrayLength(), candidateCount = right.GetArrayLength(), missingCount = leftMap.Keys.Except(rightMap.Keys, StringComparer.OrdinalIgnoreCase).Count(), extraCount = rightMap.Keys.Except(leftMap.Keys, StringComparer.OrdinalIgnoreCase).Count(), changedCount, missing, extra, changed, differencesByPath, schemaDifferenceCount = schemaDifferences.Length, schemaDifferences };
    }

    private sealed record PathDifference(string Path, string Kind, int Count);

    private static void CollectDifferences(JsonElement left, JsonElement right, string path, HashSet<(string Path, string Kind)> output)
    {
        if (left.ValueKind != right.ValueKind) { output.Add((path, "type")); return; }
        if (left.ValueKind == JsonValueKind.Object)
        {
            var leftProperties = left.EnumerateObject().ToDictionary(property => property.Name, property => property.Value, StringComparer.Ordinal);
            var rightProperties = right.EnumerateObject().ToDictionary(property => property.Name, property => property.Value, StringComparer.Ordinal);
            foreach (var key in leftProperties.Keys.Except(rightProperties.Keys, StringComparer.Ordinal)) output.Add(($"{path}.{key}", "missing"));
            foreach (var key in rightProperties.Keys.Except(leftProperties.Keys, StringComparer.Ordinal)) output.Add(($"{path}.{key}", "extra"));
            foreach (var key in leftProperties.Keys.Intersect(rightProperties.Keys, StringComparer.Ordinal)) CollectDifferences(leftProperties[key], rightProperties[key], $"{path}.{key}", output);
            return;
        }
        if (left.ValueKind == JsonValueKind.Array)
        {
            if (left.GetArrayLength() != right.GetArrayLength()) output.Add((path + "[]", "count"));
            var leftItems=left.EnumerateArray().ToArray();var rightItems=right.EnumerateArray().ToArray();
            if(leftItems.All(value=>value.ValueKind==JsonValueKind.Object)&&rightItems.All(value=>value.ValueKind==JsonValueKind.Object))
            {
                var key=IdentityProperty(leftItems,rightItems);
                if(key is not null)
                {
                    var lm=leftItems.Where(value=>JsonQuery.Property(value,key) is not null).GroupBy(value=>JsonQuery.Property(value,key)!.Value.ToString(),StringComparer.OrdinalIgnoreCase).ToDictionary(group=>group.Key,group=>group.First(),StringComparer.OrdinalIgnoreCase);
                    var rm=rightItems.Where(value=>JsonQuery.Property(value,key) is not null).GroupBy(value=>JsonQuery.Property(value,key)!.Value.ToString(),StringComparer.OrdinalIgnoreCase).ToDictionary(group=>group.Key,group=>group.First(),StringComparer.OrdinalIgnoreCase);
                    foreach(var id in lm.Keys.Intersect(rm.Keys,StringComparer.OrdinalIgnoreCase))CollectDifferences(lm[id],rm[id],path+"[]",output);
                    if(lm.Count!=leftItems.Length||rm.Count!=rightItems.Length)CompareByIndex(leftItems.Where(value=>JsonQuery.Property(value,key)is null).ToArray(),rightItems.Where(value=>JsonQuery.Property(value,key)is null).ToArray(),path,output);
                    return;
                }
            }
            if(leftItems.All(IsScalar)&&rightItems.All(IsScalar)){var a=leftItems.Select(value=>value.GetRawText()).Order(StringComparer.Ordinal).ToArray();var b=rightItems.Select(value=>value.GetRawText()).Order(StringComparer.Ordinal).ToArray();if(!a.SequenceEqual(b,StringComparer.Ordinal))output.Add((path+"[]","value"));return;}
            CompareByIndex(leftItems,rightItems,path,output);
            return;
        }
        if (!JsonElement.DeepEquals(left, right)) output.Add((path, "value"));
    }

    private static void CompareByIndex(JsonElement[] left,JsonElement[] right,string path,HashSet<(string Path,string Kind)> output){for(var i=0;i<Math.Min(left.Length,right.Length);i++)CollectDifferences(left[i],right[i],path+"[]",output);}
    private static bool IsScalar(JsonElement value)=>value.ValueKind is not(JsonValueKind.Object or JsonValueKind.Array);
    private static string? IdentityProperty(JsonElement[] left,JsonElement[] right)
    {
        foreach(var key in new[]{"UUID","reference","ClassName","HardpointName","PortId","Name","Type","Code","id"})
            if(left.Any(value=>JsonQuery.Property(value,key)is not null)&&right.Any(value=>JsonQuery.Property(value,key)is not null))return key;
        return null;
    }

    private static void CollectSchemaDifferences(JsonElement left, JsonElement right, string path, HashSet<(string Path, string Kind)> output)
    {
        if (left.ValueKind != right.ValueKind) { output.Add((path, "type")); return; }
        if (left.ValueKind == JsonValueKind.Object)
        {
            var expected = left.EnumerateObject().ToDictionary(property => property.Name, property => property.Value, StringComparer.Ordinal);
            var actual = right.EnumerateObject().ToDictionary(property => property.Name, property => property.Value, StringComparer.Ordinal);
            foreach (var key in expected.Keys.Except(actual.Keys, StringComparer.Ordinal)) output.Add(($"{path}.{key}", "missing"));
            foreach (var key in expected.Keys.Intersect(actual.Keys, StringComparer.Ordinal)) CollectSchemaDifferences(expected[key], actual[key], $"{path}.{key}", output);
            return;
        }
        if (left.ValueKind == JsonValueKind.Array)
        {
            if (left.GetArrayLength() == 0) return;
            if (right.GetArrayLength() == 0) { output.Add((path + "[]", "missing-items")); return; }
            // Arrays in these exports are homogeneous. Compare the union of baseline
            // item shapes against the union of candidate item shapes, independent of
            // ordering and cardinality.
            var expectedShape = UnionObjectShape(left);
            var actualShape = UnionObjectShape(right);
            if (expectedShape is not null && actualShape is not null) CollectSchemaDifferences(expectedShape.Value, actualShape.Value, path + "[]", output);
            else if (left[0].ValueKind != right[0].ValueKind) output.Add((path + "[]", "type"));
        }
    }

    private static JsonElement? UnionObjectShape(JsonElement array)
    {
        var properties = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) return null;
            foreach (var property in item.EnumerateObject()) if (!properties.ContainsKey(property.Name)) properties[property.Name] = property.Value.Clone();
        }
        return JsonSerializer.SerializeToElement(properties);
    }

    private static object CompareObject(string file, JsonElement left, JsonElement right)
    {
        var leftProperties = left.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone(), StringComparer.OrdinalIgnoreCase);
        var rightProperties = right.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone(), StringComparer.OrdinalIgnoreCase);
        var missing = leftProperties.Keys.Except(rightProperties.Keys, StringComparer.OrdinalIgnoreCase).Take(25).ToArray();
        var extra = rightProperties.Keys.Except(leftProperties.Keys, StringComparer.OrdinalIgnoreCase).Take(25).ToArray();
        var changed = leftProperties.Keys.Intersect(rightProperties.Keys, StringComparer.OrdinalIgnoreCase).Count(k => !JsonElement.DeepEquals(leftProperties[k], rightProperties[k]));
        var equal = missing.Length == 0 && extra.Length == 0 && changed == 0;
        var schemaDifferences = DatasetSchemaDifferences(left, right);
        return new { file, equal, compatible = schemaDifferences.Length == 0, baselineCount = leftProperties.Count, candidateCount = rightProperties.Count, missing, extra, changedCount = changed, schemaDifferenceCount = schemaDifferences.Length, schemaDifferences };
    }

    private static object[] DatasetSchemaDifferences(JsonElement baseline, JsonElement candidate)
    {
        var expected = new Dictionary<string, HashSet<JsonValueKind>>(StringComparer.Ordinal); var actual = new Dictionary<string, HashSet<JsonValueKind>>(StringComparer.Ordinal);
        CollectDatasetSchema(baseline, "$", expected); CollectDatasetSchema(candidate, "$", actual);
        var differences = new List<object>();
        foreach (var (path, kinds) in expected)
        {
            var required = kinds.Where(kind => kind != JsonValueKind.Null).ToHashSet();
            if (!actual.TryGetValue(path, out var candidateKinds)) { differences.Add(new { path, kind = "missing", expectedKinds = required.Select(value => value.ToString()).ToArray(), candidateKinds = Array.Empty<string>() }); continue; }
            if (required.Count > 0 && !required.Overlaps(candidateKinds.Where(kind => kind != JsonValueKind.Null))) differences.Add(new { path, kind = "type", expectedKinds = required.Select(value => value.ToString()).ToArray(), candidateKinds = candidateKinds.Select(value => value.ToString()).ToArray() });
        }
        var ordered = differences.OrderBy(value => (string)value.GetType().GetProperty("path")!.GetValue(value)!, StringComparer.Ordinal).ToArray();
        return ordered.Where((value, index) =>
        {
            var path = (string)value.GetType().GetProperty("path")!.GetValue(value)!;
            return !ordered.Take(index).Any(parent =>
            {
                var parentPath = (string)parent.GetType().GetProperty("path")!.GetValue(parent)!;
                return path.StartsWith(parentPath + ".", StringComparison.Ordinal) || path.StartsWith(parentPath + "[]", StringComparison.Ordinal);
            });
        }).ToArray();
    }

    private static void CollectDatasetSchema(JsonElement value, string path, Dictionary<string, HashSet<JsonValueKind>> output)
    {
        if (!output.TryGetValue(path, out var kinds)) output[path] = kinds = [];
        // True and False are two JsonValueKind enum members, but both represent
        // the same JSON boolean type and must not be reported as schema drift.
        kinds.Add(value.ValueKind == JsonValueKind.False ? JsonValueKind.True : value.ValueKind);
        if (value.ValueKind == JsonValueKind.Object) foreach (var property in value.EnumerateObject()) CollectDatasetSchema(property.Value, path + "." + property.Name, output);
        else if (value.ValueKind == JsonValueKind.Array) foreach (var item in value.EnumerateArray()) CollectDatasetSchema(item, path + "[]", output);
    }

    private static Dictionary<string, JsonElement> Index(JsonElement array)
    {
        var result = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase); var i = 0;
        foreach (var value in array.EnumerateArray())
        {
            var key = Identity(value) ?? $"#{i:D8}"; while (!result.TryAdd(key, value.Clone())) key += "#"; i++;
        }
        return result;
    }
    private static string? Identity(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object) return null;
        foreach (var key in new[] { "UUID", "uuid", "Reference", "reference", "ClassName", "className", "Key", "key", "Code", "code" })
            if (value.TryGetProperty(key, out var property) && property.ValueKind is JsonValueKind.String or JsonValueKind.Number) return property.ToString();
        return null;
    }
    private static string[] Keys(JsonElement value) => value.ValueKind == JsonValueKind.Object ? value.EnumerateObject().Select(p => p.Name).Order(StringComparer.OrdinalIgnoreCase).ToArray() : [];
}
