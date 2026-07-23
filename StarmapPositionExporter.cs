using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;

namespace Medi0cr3ExtractsV2;

internal static class StarmapPositionExporter
{
    private sealed record Lookup(string Name, string Type, string? ParentUuid, bool Hidden, bool QtValid);
    private sealed record Position(string uuid, string name, string type, string system, string? parent_uuid, bool hidden, bool qt_valid, double x, double y, double z);
    private sealed record Jump(Position Entity, string RawName, string System, string Uuid);

    public static async Task<(int Entities, int Connections)> ExportAsync(string assetsRoot, string starmapPath, string outputPath, DataCoreCatalog catalog)
    {
        var lookup = await LoadLookupAsync(starmapPath);
        var systemRoot = FindSystemRoot(assetsRoot) ?? throw new DirectoryNotFoundException("Extracted PU system SOC directory was not found");
        var entities = new List<Position>(); var jumps = new List<Jump>();
        foreach (var (system, package) in DiscoverSystems(systemRoot))
        {
            var document = ReadSocpak(package); if (document?.Root is null) continue;
            Extract(document.Root, [0, 0, 0], system, lookup, entities, jumps, assetsRoot, 0, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        }
        var fuel = await JumpFuelCostAsync(catalog);
        var connections = Connections(jumps, fuel);
        entities.AddRange(jumps.Select(jump => jump.Entity));
        var result = new Dictionary<string, object?> { ["entities"] = entities, ["connections"] = connections };
        await using var stream = File.Create(outputPath); await JsonSerializer.SerializeAsync(stream, result, Options); await stream.WriteAsync("\n"u8.ToArray());
        return (entities.Count, connections.Length);
    }

    private static async Task<Dictionary<string, Lookup>> LoadLookupAsync(string path)
    {
        using var document = JsonDocument.Parse(await File.ReadAllBytesAsync(path)); var result = new Dictionary<string, Lookup>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in document.RootElement.EnumerateArray())
        {
            var id = Text(item, "UUID"); if (string.IsNullOrEmpty(id)) continue;
            var typeNode = Property(item, "Type");
            result[id] = new(Text(item, "Name") ?? "", typeNode is null ? "unknown" : Text(typeNode.Value, "Name") ?? Text(typeNode.Value, "Classification") ?? "unknown",
                Text(item, "ParentUuid") ?? Text(item, "ParentUUID"), Bool(item, "HideInStarmap") ?? false,
                typeNode is not null && (Bool(typeNode.Value, "ValidQuantumTravelDestination") ?? false));
        }
        return result;
    }

    private static void Extract(XElement node, double[] parent, string system, IReadOnlyDictionary<string, Lookup> lookup, List<Position> entities, List<Jump> jumps, string assetsRoot, int depth, HashSet<string> chain)
    {
        var container = node.DescendantsAndSelf().FirstOrDefault(element => element.Name.LocalName == "ChildObjectContainers"); if (container is null) return;
        foreach (var child in container.Elements().Where(element => element.Name.LocalName == "Child"))
        {
            var relative = Vector(child.Attribute("pos")?.Value); var world = new[] { parent[0] + relative[0], parent[1] + relative[1], parent[2] + relative[2] };
            var uuid = child.Attribute("starMapRecord")?.Value ?? ""; var entityName = child.Attribute("entityName")?.Value ?? ""; var external = child.Attribute("name")?.Value ?? "";
            if (depth < 3 && child.Attribute("external")?.Value == "1" && external.Length > 0)
            {
                var package = ResolveExternal(assetsRoot, external);
                if (package is not null && chain.Add(package)) { var document = ReadSocpak(package); if (document?.Root is not null) Extract(document.Root, world, system, lookup, entities, jumps, assetsRoot, depth + 1, chain); chain.Remove(package); }
            }
            if (uuid.Length == 0 && (entityName.StartsWith("SD_", StringComparison.OrdinalIgnoreCase) || entityName.StartsWith("ab_", StringComparison.OrdinalIgnoreCase))) { Extract(child, world, system, lookup, entities, jumps, assetsRoot, depth, chain); continue; }
            if (entityName.Contains("jumppoint", StringComparison.OrdinalIgnoreCase)) jumps.Add(new(Build(uuid, entityName, system, lookup, world), entityName, system, uuid));
            else if (uuid.Length > 0) entities.Add(Build(uuid, entityName, system, lookup, world));
            Extract(child, world, system, lookup, entities, jumps, assetsRoot, depth, chain);
        }
    }

    private static Position Build(string uuid, string entityName, string system, IReadOnlyDictionary<string, Lookup> lookup, double[] world)
    {
        lookup.TryGetValue(uuid, out var value);
        return new(uuid, value?.Name ?? FallbackName(entityName), value?.Type ?? "unknown", system, value?.ParentUuid, value?.Hidden ?? false, value?.QtValid ?? true, world[0], world[1], world[2]);
    }

    private static object[] Connections(IEnumerable<Jump> jumps, double fuel)
    {
        var pairs = new Dictionary<string, Jump>(StringComparer.OrdinalIgnoreCase);
        foreach (var jump in jumps) { var match = System.Text.RegularExpressions.Regex.Match(jump.RawName, @"jumppoint[_ ](\w+)_(\w+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase); if (match.Success) pairs[$"{match.Groups[1].Value}_{match.Groups[2].Value}".ToLowerInvariant()] = jump; }
        var matched = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var output = new List<object>();
        foreach (var (key, entry) in pairs)
        {
            if (matched.Contains(key)) continue; var parts = key.Split('_'); if (parts.Length != 2) continue; var reverse = parts[1] + "_" + parts[0]; if (!pairs.TryGetValue(reverse, out var exit) || matched.Contains(reverse)) continue;
            output.Add(new { entry_uuid = entry.Uuid, exit_uuid = exit.Uuid, entry_system = entry.System, exit_system = exit.System, fuel_cost = fuel }); matched.Add(key); matched.Add(reverse);
        }
        return output.ToArray();
    }

    private static async Task<double> JumpFuelCostAsync(DataCoreCatalog catalog)
    {
        foreach (var type in new[] { "JumpPointParams", "SJumpPointParams", "JumpPointConfiguration" }) foreach (var record in catalog.OfType(type))
        {
            var value = await catalog.OpenValueAsync(record); var required = JsonQuery.DescendantProperty(value, "requiredFuel"); if (required is { ValueKind: JsonValueKind.Number }) return required.Value.GetDouble() / 1e6;
        }
        foreach (var record in catalog.OfType("EntityClassDefinition").Where(record => record.IsRoot && record.RelativePath.Contains("/entities/jumppoints/", StringComparison.OrdinalIgnoreCase)))
        {
            var value = await catalog.OpenValueAsync(record); var required = JsonQuery.DescendantProperty(value, "requiredFuel"); if (required is { ValueKind: JsonValueKind.Number }) return required.Value.GetDouble() / 1e6;
        }
        return 0;
    }

    private static IEnumerable<(string System, string Path)> DiscoverSystems(string root)
    {
        foreach (var directory in Directory.EnumerateDirectories(root).Order(StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(directory); var expected = Path.Combine(directory, name + "system.socpak");
            var path = File.Exists(expected) ? expected : Directory.EnumerateFiles(directory, "*system.socpak").FirstOrDefault(); if (path is not null) yield return (name.ToLowerInvariant(), path);
        }
    }
    private static XDocument? ReadSocpak(string path)
    {
        try { using var zip = ZipFile.OpenRead(path); var expected = Path.GetFileNameWithoutExtension(path) + ".xml"; var entry = zip.Entries.FirstOrDefault(value => value.Name.Equals(expected, StringComparison.OrdinalIgnoreCase)) ?? zip.Entries.FirstOrDefault(value => value.Name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && !value.Name.Contains("metadata", StringComparison.OrdinalIgnoreCase) && !value.Name.Contains("_editor", StringComparison.OrdinalIgnoreCase)); if (entry is null) return null; using var stream = entry.Open(); return XDocument.Load(stream, LoadOptions.None); } catch { return null; }
    }
    private static string? ResolveExternal(string root, string name)
    {
        var normalized = name.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar); var direct = Path.Combine(root, normalized); if (File.Exists(direct)) return direct;
        if (normalized.StartsWith("Data" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) { direct = Path.Combine(root, normalized[(5)..]); if (File.Exists(direct)) return direct; }
        direct = Path.Combine(root, "Data", normalized); return File.Exists(direct) ? direct : null;
    }
    private static string? FindSystemRoot(string root) => Directory.EnumerateDirectories(root, "system", SearchOption.AllDirectories).FirstOrDefault(path => path.Replace('\\', '/').EndsWith("/ObjectContainers/PU/system", StringComparison.OrdinalIgnoreCase));
    private static double[] Vector(string? value) { var parts = (value ?? "").Split(','); return [Number(parts.ElementAtOrDefault(0)), Number(parts.ElementAtOrDefault(1)), Number(parts.ElementAtOrDefault(2))]; }
    private static double Number(string? value) => double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var result) ? result : 0;
    private static string FallbackName(string value) { var match = System.Text.RegularExpressions.Regex.Match(value, @"jumppoint[_ ](\w+)_(\w+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase); return match.Success ? $"{Cap(match.Groups[1].Value)} - {Cap(match.Groups[2].Value)} Jump Point" : value; }
    private static string Cap(string value) => value.Length == 0 ? value : char.ToUpperInvariant(value[0]) + value[1..].ToLowerInvariant();
    private static JsonElement? Property(JsonElement value, string name) => value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var result) ? result : null;
    private static string? Text(JsonElement value, string name) => Property(value, name) is { ValueKind: JsonValueKind.String } result ? result.GetString() : null;
    private static bool? Bool(JsonElement value, string name) => Property(value, name)?.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null };
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
}
