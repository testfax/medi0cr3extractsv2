using System.Text.Json;

namespace Medi0cr3ExtractsV2;

internal static class ExactFactionExporter
{
    public static async Task<int> ExportAsync(DataCoreCatalog catalog, LocalizationCatalog localization, string output, CancellationToken token = default)
    {
        var directory = Path.Combine(output, "factions"); if (Directory.Exists(directory)) Directory.Delete(directory, true); Directory.CreateDirectory(directory);
        var linked = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var results = new List<(string Name, Dictionary<string, object?> Value)>();
        foreach (var record in catalog.OfType("Faction"))
        {
            var value = await catalog.OpenValueAsync(record, token); var rep = await ResolveAsync(value, "factionReputationRef", catalog, token);
            var repId = rep is null ? null : JsonQuery.Text(rep.Value, "_RecordId_"); if (repId is not null) linked.Add(repId);
            results.Add((JsonQuery.ClassPart(record.Name), await BuildFactionAsync(record, value, rep, catalog, localization, token)));
        }
        foreach (var record in catalog.OfType("FactionReputation"))
        {
            if (linked.Contains(record.Id)) continue;
            var value = await catalog.OpenValueAsync(record, token);
            results.Add((JsonQuery.ClassPart(record.Name), await BuildOrphanAsync(record, value, catalog, localization, token)));
        }
        foreach (var result in results) await File.WriteAllTextAsync(Path.Combine(directory, Safe(result.Name) + ".json"), JsonSerializer.Serialize(result.Value, JsonOptions), token);
        await File.WriteAllTextAsync(Path.Combine(output, "factions.json"), JsonSerializer.Serialize(results.Select(result => result.Value), JsonOptions), token);
        return results.Count;
    }

    private static async Task<Dictionary<string, object?>> BuildFactionAsync(DataCoreRecord record, JsonElement value, JsonElement? reputation, DataCoreCatalog catalog, LocalizationCatalog loc, CancellationToken token)
    {
        var name = loc.Translate(JsonQuery.Text(value, "name"));
        name ??= reputation is null ? null : loc.Translate(JsonQuery.Text(reputation.Value, "displayName"));
        return Compact(new()
        {
            ["UUID"] = record.Id, ["Name"] = name, ["Description"] = loc.Translate(JsonQuery.Text(value, "description")),
            ["DefaultReaction"] = JsonQuery.Text(value, "defaultReaction"), ["FactionType"] = JsonQuery.Text(value, "factionType"),
            ["AbleToArrest"] = JsonQuery.Boolean(value, "ableToArrest") ?? false, ["PolicesLawfulTrespass"] = JsonQuery.Boolean(value, "policesLawfulTrespass") ?? false,
            ["PolicesCriminality"] = JsonQuery.Boolean(value, "policesCriminality") ?? false, ["NoLegalRights"] = JsonQuery.Boolean(value, "noLegalRights") ?? false,
            ["Reputation"] = reputation is null ? null : await BuildReputationAsync(reputation.Value, catalog, loc, token)
        });
    }

    private static async Task<Dictionary<string, object?>> BuildOrphanAsync(DataCoreRecord record, JsonElement value, DataCoreCatalog catalog, LocalizationCatalog loc, CancellationToken token)
    {
        var properties = BuildProperties(value, loc); var lawful = properties.TryGetValue("lawful", out var flag) && flag is bool b ? b : (bool?)null;
        var type = lawful is not null ? (lawful.Value ? "Lawful" : "Unlawful") : record.Name.Contains("_Unlawful_", StringComparison.OrdinalIgnoreCase) ? "Unlawful" : record.Name.Contains("_Lawful_", StringComparison.OrdinalIgnoreCase) ? "Lawful" : null;
        return Compact(new()
        {
            ["UUID"] = record.Id, ["Name"] = loc.Translate(JsonQuery.Text(value, "displayName")), ["Description"] = properties.GetValueOrDefault("description"),
            ["DefaultReaction"] = "Neutral", ["FactionType"] = type, ["AbleToArrest"] = false, ["PolicesLawfulTrespass"] = false,
            ["PolicesCriminality"] = false, ["NoLegalRights"] = lawful == false, ["Reputation"] = await BuildReputationAsync(value, catalog, loc, token)
        });
    }

    private static async Task<Dictionary<string, object?>> BuildReputationAsync(JsonElement value, DataCoreCatalog catalog, LocalizationCatalog loc, CancellationToken token)
    {
        var context = await ResolveAsync(value, "reputationContextPropertiesUI", catalog, token);
        var hostilityScope = await ResolvePathAsync(value, "hostilityParams", "scope", catalog, token); var hostilityStanding = await ResolvePathAsync(value, "hostilityParams", "standing", catalog, token);
        var alliedScope = await ResolvePathAsync(value, "alliedParams", "scope", catalog, token); var alliedStanding = await ResolvePathAsync(value, "alliedParams", "standing", catalog, token);
        return Compact(new()
        {
            ["UUID"] = JsonQuery.Text(value, "_RecordId_"), ["DisplayName"] = loc.Translate(JsonQuery.Text(value, "displayName")),
            ["IsNpc"] = JsonQuery.Boolean(value, "isNPC") ?? false, ["HideInDelphiApp"] = JsonQuery.Boolean(value, "hideInDelpihApp") ?? false,
            ["Context"] = context is null ? null : await BuildContextAsync(context.Value, alliedScope is null ? null : JsonQuery.Text(alliedScope.Value, "_RecordId_"), catalog, loc, token),
            ["Hostility"] = await BuildEdgeAsync(value, "hostilityParams", hostilityScope, hostilityStanding, catalog, loc, token),
            ["Allied"] = await BuildEdgeAsync(value, "alliedParams", alliedScope, alliedStanding, catalog, loc, token), ["Properties"] = BuildProperties(value, loc)
        });
    }

    private static async Task<Dictionary<string, object?>?> BuildContextAsync(JsonElement context, string? alliedScopeId, DataCoreCatalog catalog, LocalizationCatalog loc, CancellationToken token)
    {
        var scopes = new List<JsonElement>(); var primary = await ResolvePathAsync(context, "primaryScopeContext", "scope", catalog, token); if (primary is not null) scopes.Add(primary.Value);
        var list = JsonQuery.DescendantProperty(context, "scopeContextList");
        if (list is not null) foreach (var entry in JsonQuery.ObjectsOfType(list.Value, "SReputationScopeContextUI")) { var scope = await ResolveAsync(entry, "scope", catalog, token); if (scope is not null && scopes.All(s => JsonQuery.Text(s, "_RecordId_") != JsonQuery.Text(scope.Value, "_RecordId_"))) scopes.Add(scope.Value); }
        if (scopes.Count == 0 && alliedScopeId is not null && catalog.TryById(alliedScopeId, out var record)) scopes.Add(await catalog.OpenValueAsync(record, token));
        return Compact(new() { ["UUID"] = JsonQuery.Text(context, "_RecordId_"), ["SortOrderScope"] = JsonQuery.Text(context, "sortOrderScope"), ["PrimaryScope"] = scopes.Count == 0 ? null : await BuildScopeAsync(scopes[0], catalog, loc, token), ["AdditionalScopes"] = await Task.WhenAll(scopes.Skip(1).Select(s => BuildScopeAsync(s, catalog, loc, token))) });
    }

    private static async Task<Dictionary<string, object?>> BuildScopeAsync(JsonElement scope, DataCoreCatalog catalog, LocalizationCatalog loc, CancellationToken token)
    {
        var standings = new List<Dictionary<string, object?>>(); var map = JsonQuery.Property(scope, "standingMap");
        if (map is not null)
        {
            var list = JsonQuery.Property(map.Value, "standings");
            if (list is not null && list.Value.ValueKind == JsonValueKind.Array) foreach (var entry in list.Value.EnumerateArray()) { var standing = await ResolveElementAsync(entry, catalog, token); if (standing is not null) standings.Add(BuildStanding(standing.Value, loc)); }
        }
        return Compact(new() { ["UUID"] = JsonQuery.Text(scope, "_RecordId_"), ["ScopeName"] = JsonQuery.Text(scope, "scopeName"), ["DisplayName"] = loc.Translate(JsonQuery.Text(scope, "displayName")), ["Description"] = loc.Translate(JsonQuery.Text(scope, "description")), ["ReputationCeiling"] = map is null ? null : JsonQuery.Number(map.Value, "reputationCeiling"), ["InitialReputation"] = map is null ? null : JsonQuery.Number(map.Value, "initialReputation"), ["Standings"] = standings });
    }

    private static Dictionary<string, object?> BuildStanding(JsonElement standing, LocalizationCatalog loc) => Compact(new()
    {
        ["UUID"] = JsonQuery.Text(standing, "_RecordId_"), ["Name"] = JsonQuery.Text(standing, "name"), ["DisplayName"] = loc.Translate(JsonQuery.Text(standing, "displayName")),
        ["Description"] = JsonQuery.Text(standing, "description") == "desc" ? null : loc.Translate(JsonQuery.Text(standing, "description")), ["PerkDescription"] = loc.Translate(JsonQuery.Text(standing, "perkDescription")),
        ["MinReputation"] = JsonQuery.Number(standing, "minReputation"), ["DriftReputation"] = JsonQuery.Number(standing, "driftReputation"), ["DriftTimeHours"] = JsonQuery.Number(standing, "driftTimeHours"), ["Gated"] = JsonQuery.Boolean(standing, "gated") ?? false
    });

    private static async Task<Dictionary<string, object?>?> BuildEdgeAsync(JsonElement reputation, string section, JsonElement? scope, JsonElement? standing, DataCoreCatalog catalog, LocalizationCatalog loc, CancellationToken token)
    {
        var node = JsonQuery.Property(reputation, section); if (node is null) return null;
        return Compact(new() { ["ScopeUUID"] = ReferenceId(JsonQuery.Property(node.Value, "scope")), ["StandingUUID"] = ReferenceId(JsonQuery.Property(node.Value, "standing")), ["Scope"] = scope is null ? null : await BuildScopeAsync(scope.Value, catalog, loc, token), ["Standing"] = standing is null ? null : BuildStanding(standing.Value, loc), ["MarkerDescription"] = loc.Translate(JsonQuery.Text(JsonQuery.Property(node.Value, "markerParams") ?? default, "description")) });
    }

    private static Dictionary<string, object?> BuildProperties(JsonElement reputation, LocalizationCatalog loc)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var property in JsonQuery.ObjectsOfType(reputation, "SReputationContextBBPropertyParams"))
        {
            var name = JsonQuery.Text(property, "name"); if (name is null || !name.StartsWith("entity", StringComparison.Ordinal) || name.Length == 6) continue;
            var key = char.ToLowerInvariant(name[6]) + name[7..]; object? value = null;
            var dynamic = JsonQuery.Property(property, "dynamicProperty");
            if (dynamic is not null) { var text = JsonQuery.DescendantProperty(dynamic.Value, "value"); if (text is { ValueKind: JsonValueKind.String }) value = loc.Translate(text.Value.GetString()) ?? text.Value.GetString(); else if (text is { ValueKind: JsonValueKind.True }) value = true; else if (text is { ValueKind: JsonValueKind.False }) value = false; }
            if (value is not null) result[key] = value;
        }
        return result;
    }

    private static async Task<JsonElement?> ResolvePathAsync(JsonElement root, string section, string property, DataCoreCatalog catalog, CancellationToken token) { var node = JsonQuery.Property(root, section); return node is null ? null : await ResolveAsync(node.Value, property, catalog, token); }
    private static async Task<JsonElement?> ResolveAsync(JsonElement root, string property, DataCoreCatalog catalog, CancellationToken token) { var element = JsonQuery.Property(root, property); return element is null ? null : await ResolveElementAsync(element.Value, catalog, token); }
    private static async Task<JsonElement?> ResolveElementAsync(JsonElement element, DataCoreCatalog catalog, CancellationToken token)
    {
        if (element.ValueKind == JsonValueKind.Object && JsonQuery.Text(element, "_Type_") is not null && JsonQuery.Text(element, "_RecordId_") is not null) return element.Clone();
        var id = ReferenceId(element); if (id is not null && catalog.TryById(id, out var byId)) return await catalog.OpenValueAsync(byId, token);
        var path = element.ValueKind == JsonValueKind.String ? element.GetString() : JsonQuery.Text(element, "_RecordPath_"); if (path is not null && catalog.TryByPath(path, out var byPath)) return await catalog.OpenValueAsync(byPath, token);
        return null;
    }
    private static string? ReferenceId(JsonElement? element) => element is null ? null : element.Value.ValueKind == JsonValueKind.String && Guid.TryParse(element.Value.GetString(), out _) ? element.Value.GetString() : JsonQuery.Text(element.Value, "_RecordId_") ?? JsonQuery.Text(element.Value, "value");
    private static Dictionary<string, object?> Compact(Dictionary<string, object?> value) { foreach (var key in value.Where(p => p.Value is null).Select(p => p.Key).ToArray()) value.Remove(key); return value; }
    private static string Safe(string value) => string.Concat(value.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : char.ToLowerInvariant(c)));
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
}
