using System.Text.Json;

namespace Medi0cr3ExtractsV2;

internal static class CompatibilityValidator
{
    public static void Validate(string output)
    {
        var arrays = new[]
        {
            "ships.json", "items.json", "fps-items.json", "ship-items.json", "blueprints.json", "contracts.json",
            "starmap.json", "trade_locations.json", "manufacturers.json", "factions.json", "tags.json",
            "resources/commodities.json", "resources/commodity_trade_locations.json",
            "resources/resources.json", "resources/locations.json"
        };
        foreach (var relative in arrays)
        {
            var path = Path.Combine(output, relative.Replace('/', Path.DirectorySeparatorChar));
            using var document = JsonDocument.Parse(File.ReadAllBytes(path));
            if (document.RootElement.ValueKind != JsonValueKind.Array) throw new InvalidDataException($"{relative} must contain a JSON array");
            if (relative != "tags.json" && document.RootElement.GetArrayLength() == 0) throw new InvalidDataException($"{relative} is empty");
        }

        ValidateObject(Path.Combine(output, "labels.json"), "labels.json");
        ValidateObject(Path.Combine(output, "starmap_positions.json"), "starmap_positions.json");
        ValidateResources(output);
        foreach (var directory in new[] { "ships", "items", "blueprints", "contracts", "factions" })
        {
            var path = Path.Combine(output, directory);
            if (!Directory.Exists(path) || !Directory.EnumerateFiles(path, "*.json").Any()) throw new InvalidDataException($"{directory} individual-record directory is empty");
        }
    }

    private static void ValidateObject(string path, string name)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.EnumerateObject().Any()) throw new InvalidDataException($"{name} must contain a non-empty JSON object");
    }

    private static void ValidateResources(string output)
    {
        using var resources = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(output, "resources", "resources.json")));
        var ids = resources.RootElement.EnumerateArray().Select(resource =>
        {
            if (!resource.TryGetProperty("UUID", out var uuid) || uuid.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(uuid.GetString()))
                throw new InvalidDataException("resources/resources.json contains a resource without UUID");
            if (!resource.TryGetProperty("Kind", out var kind) || kind.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(kind.GetString()))
                throw new InvalidDataException($"Resource {uuid.GetString()} has no Kind");
            return uuid.GetString()!;
        }).ToHashSet(StringComparer.OrdinalIgnoreCase);

        using var locations = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(output, "resources", "locations.json")));
        foreach (var location in locations.RootElement.EnumerateArray())
        {
            if (!location.TryGetProperty("Provider", out var provider) || !provider.TryGetProperty("UUID", out _) || !provider.TryGetProperty("Name", out _))
                throw new InvalidDataException("resources/locations.json contains a location without provider identity");
            if (!location.TryGetProperty("Groups", out var groups) || groups.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("resources/locations.json contains a provider without Groups");
            foreach (var group in groups.EnumerateArray())
            {
                if (!group.TryGetProperty("Deposits", out var deposits) || deposits.ValueKind != JsonValueKind.Array) continue;
                foreach (var deposit in deposits.EnumerateArray())
                {
                    if (!deposit.TryGetProperty("ResourceUUID", out var uuid) || uuid.ValueKind != JsonValueKind.String || !ids.Contains(uuid.GetString()!))
                        throw new InvalidDataException($"Resource location deposit does not resolve to resources.json: {uuid}");
                }
            }
        }
    }
}
