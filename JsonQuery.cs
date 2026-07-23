using System.Text.Json;

namespace Medi0cr3ExtractsV2;

internal static class JsonQuery
{
    public static string? Text(JsonElement node, string property) => Property(node, property) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;
    public static double? Number(JsonElement node, string property) => Property(node, property) is { ValueKind: JsonValueKind.Number } value ? value.GetDouble() : null;
    public static bool? Boolean(JsonElement node, string property) => Property(node, property) is { } value ? value.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null } : null;
    public static JsonElement? Property(JsonElement node, string property)
    {
        if (node.ValueKind != JsonValueKind.Object) return null;
        foreach (var value in node.EnumerateObject()) if (value.Name.Equals(property, StringComparison.OrdinalIgnoreCase)) return value.Value.Clone();
        return null;
    }
    public static JsonElement? DescendantProperty(JsonElement node, string property)
    {
        var direct = Property(node, property); if (direct is not null) return direct;
        if (node.ValueKind == JsonValueKind.Object) foreach (var value in node.EnumerateObject()) { var found = DescendantProperty(value.Value, property); if (found is not null) return found; }
        else if (node.ValueKind == JsonValueKind.Array) foreach (var value in node.EnumerateArray()) { var found = DescendantProperty(value, property); if (found is not null) return found; }
        return null;
    }
    public static IEnumerable<JsonElement> ObjectsOfType(JsonElement node, string type)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            if (Text(node, "_Type_")?.Equals(type, StringComparison.OrdinalIgnoreCase) == true) yield return node;
            foreach (var value in node.EnumerateObject()) foreach (var found in ObjectsOfType(value.Value, type)) yield return found;
        }
        else if (node.ValueKind == JsonValueKind.Array) foreach (var value in node.EnumerateArray()) foreach (var found in ObjectsOfType(value, type)) yield return found;
    }
    public static string ClassPart(string value) { var i = value.IndexOf('.'); return i >= 0 ? value[(i + 1)..] : value; }
}
