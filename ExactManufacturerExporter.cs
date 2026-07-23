using System.Collections.Concurrent;
using System.Text.Json;

namespace Medi0cr3ExtractsV2;

internal static class ExactManufacturerExporter
{
    internal sealed record Manufacturer(object? Code, string Name, string Reference, string? Description);
    private sealed record Candidate(string Code, Manufacturer Value, int Priority);

    public static async Task<int> ExportAsync(DataCoreCatalog catalog, LocalizationCatalog localization, string output, HardwareBudget hardware)
    {
        var candidates = new ConcurrentBag<Candidate>();
        await Parallel.ForEachAsync(catalog.OfType("SCItemManufacturer").Where(record => record.IsRoot), hardware.Parallel(), async (record, token) =>
        {
            using var document = await catalog.OpenAsync(record, token);
            if (!document.RootElement.TryGetProperty("_RecordValue_", out var value)) return;
            var rawCode = Convert.ToString(Scalar(value, "Code")) ?? "";
            if (rawCode.Length == 0) return;
            var code = Aliases.TryGetValue(rawCode, out var canonical) ? canonical : rawCode;
            object serializedCode = long.TryParse(code, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var numericCode) ? numericCode : code;
            string? nameKey = null, descriptionKey = null;
            if (value.TryGetProperty("Localization", out var loc))
            {
                nameKey = Text(loc, "Name"); descriptionKey = Text(loc, "Description");
            }
            var name = Aliases.ContainsKey(rawCode) ? rawCode : localization.Translate(nameKey) ?? ClassPart(record.Name);
            // Canonical records use SCItemManufacturer.<code>.json.  Files such as
            // MISC_ENV.json are alternate definitions in the same directory and must
            // not win merely because they happen to share the canonical record's code.
            var primary = Path.GetFileName(record.RelativePath).StartsWith("scitemmanufacturer.", StringComparison.OrdinalIgnoreCase);
            var description = localization.Translate(descriptionKey);
            var depth = record.RelativePath.Count(character => character is '/' or '\\');
            candidates.Add(new(code, new Manufacturer(serializedCode, name, record.Id, string.IsNullOrEmpty(description) ? null : description), (primary ? 1000 : 100) - depth));
        });
        var results = candidates.GroupBy(x => x.Code, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(x => x.Priority).ThenBy(x => x.Value.Reference, StringComparer.OrdinalIgnoreCase).First().Value).ToArray();
        var sorted = results.OrderBy(x => Convert.ToString(x.Code), StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase);
        await File.WriteAllTextAsync(Path.Combine(output, "manufacturers.json"), JsonSerializer.Serialize(sorted, JsonOptions));
        return results.Length;
    }

    private static object? Scalar(JsonElement node, string property)
    {
        if (!node.TryGetProperty(property, out var value)) return null;
        return value.ValueKind switch { JsonValueKind.String => value.GetString(), JsonValueKind.Number when value.TryGetInt64(out var number) => number, JsonValueKind.Number => value.GetDouble(), _ => null };
    }
    private static string? Text(JsonElement node, string property) => node.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static string ClassPart(string value) { var i = value.IndexOf('.'); return i >= 0 ? value[(i + 1)..] : value; }
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase) { ["BEH"] = "BEHR", ["VNC"] = "VNCL", ["ASD"] = "ASAD" };
}
