using System.Text.Json;

namespace Medi0cr3ExtractsV2;

internal sealed class NativeItemBuilder(DataCoreCatalog catalog, LocalizationCatalog localization)
{
    public async Task<Dictionary<string, object?>?> BuildAsync(DataCoreRecord record, CancellationToken token = default)
    {
        var entity = await catalog.OpenValueAsync(record, token); var attach = ItemClassifier.AttachDefinition(entity); if (attach is null) return null;
        var type = JsonQuery.Text(attach.Value, "Type"); if (string.IsNullOrWhiteSpace(type) || ExcludedTypes.Contains(type)) return null;
        var subType = JsonQuery.Text(attach.Value, "SubType"); var tagList = ItemClassifier.Tags(attach.Value);
        var className = JsonQuery.ClassPart(record.Name); var localizationNode = JsonQuery.Property(attach.Value, "Localization");
        var nameKey = localizationNode is null ? null : JsonQuery.Text(localizationNode.Value, "Name");
        var descriptionKey = localizationNode is null ? null : JsonQuery.Text(localizationNode.Value, "Description");
        var name = localization.Translate(nameKey); var description = localization.Translate(descriptionKey) ?? "";
        var entityTags = EntityTags(entity);
        var manufacturer = await ManufacturerAsync(entity, token);
        var size = Integer(attach.Value, "Size"); var grade = Integer(attach.Value, "Grade");
        var dimensions = JsonQuery.Property(attach.Value, "inventoryOccupancyDimensions");
        var std = CompactDeep(new()
        {
            ["UUID"] = record.Id, ["ClassName"] = className, ["Size"] = size ?? 0, ["Grade"] = grade ?? 0,
            ["Width"] = dimensions is null ? 0 : JsonQuery.Number(dimensions.Value, "x") ?? 0,
            ["Height"] = dimensions is null ? 0 : JsonQuery.Number(dimensions.Value, "z") ?? 0,
            ["Length"] = dimensions is null ? 0 : JsonQuery.Number(dimensions.Value, "y") ?? 0,
            ["Mass"] = FindMass(entity) ?? 0, ["Type"] = string.IsNullOrWhiteSpace(subType) || subType == "UNKNOWN" ? type : $"{type}.{subType}",
            ["Name"] = name, ["Description"] = description, ["Manufacturer"] = manufacturer ?? UnknownManufacturer,
            ["DescriptionData"] = ParseDescription(description).Data, ["DescriptionText"] = ParseDescription(description).Text,
            ["Tags"] = tagList, ["RequiredTags"] = StringList(JsonQuery.Property(attach.Value, "RequiredTags")),
            ["Ports"] = Ports(entity)
        });
        ItemComponentBuilder.AddSimpleComponents(std, entity, type, await SuitDamageResistanceAsync(entity, token), SuitProtectedBodyPartIds(entity), await AmmoParamsAsync(entity, token), AmmoParamsRecord(entity)?.Id);
        LocalizeComponentValues(std);
        var meleeWeapon = await MeleeWeaponAsync(entity, token); if (meleeWeapon is not null) std["MeleeWeapon"] = meleeWeapon;
        if (std.GetValueOrDefault("Weapon") is Dictionary<string, object?> weapon) { weapon["Attachments"] = WeaponAttachments(entity); if (meleeWeapon is not null) weapon["Knife"] = meleeWeapon; }
        var mineable = await MineableAsync(entity, token); if (mineable is not null) std["Mineable"] = mineable;
        var miningLaser = await MiningLaserAsync(entity, type, token); if (miningLaser is not null) std["MiningLaser"] = miningLaser;
        var grenade = await GrenadeAsync(entity, subType, token); if (grenade is not null) std["Grenade"] = grenade;
        await EnhanceWeaponAttachmentAsync(std, entity, type, subType, className, description, token);
        var inventoryContainer = await InventoryContainerAsync(entity, token); if (inventoryContainer is not null) std["InventoryContainer"] = inventoryContainer;
        var resourceNetwork = ResourceNetworkBuilder.Build(entity, type); if (resourceNetwork is not null) std["ResourceNetwork"] = resourceNetwork;
        var result = CompactDeep(new()
        {
            ["className"] = className, ["reference"] = record.Id, ["itemName"] = className.ToLowerInvariant(), ["type"] = type,
            ["subType"] = subType, ["size"] = size, ["grade"] = grade, ["name"] = name, ["tags"] = EmptyToNull(JsonQuery.Text(attach.Value, "Tags")),
            ["required_tags"] = EmptyToNull(JsonQuery.Text(attach.Value, "RequiredTags")), ["entity_tags"] = entityTags,
            ["entity_tag_map"] = entityTags.Select(id => new Dictionary<string, object?> { ["tag"] = id }).ToArray(),
            ["manufacturer"] = manufacturer?.GetValueOrDefault("Code"), ["classification"] = ItemClassifier.Classify(type, subType, record.RelativePath, tagList), ["event_source"] = EventSources(className, tagList), ["stdItem"] = std
        });
        if (result.GetValueOrDefault("stdItem") is Dictionary<string, object?> completedStd) ItemSchemaCompleter.Apply(completedStd);
        return result;
    }

    private void LocalizeComponentValues(Dictionary<string,object?> std)
    {
        if(std.GetValueOrDefault("Weapon") is not Dictionary<string,object?> weapon||weapon.GetValueOrDefault("Modes") is not object[] modes)return;
        foreach(var mode in modes.OfType<Dictionary<string,object?>>())if(mode.GetValueOrDefault("LocalisedName") is string key)mode["LocalisedName"]=localization.Translate(key)??key;
    }

    private async Task<Dictionary<string, object?>?> ManufacturerAsync(JsonElement entity, CancellationToken token)
    {
        // Vehicles carry their authoritative manufacturer on VehicleComponentParams.
        // A recursive name lookup used to stop at an unrelated/null property and also
        // incorrectly inherited the SC item manufacturer for vehicle variants.
        var vehicle = JsonQuery.ObjectsOfType(entity, "VehicleComponentParams").FirstOrDefault();
        JsonElement? reference = vehicle.ValueKind == JsonValueKind.Undefined ? null : JsonQuery.Property(vehicle, "manufacturer");
        if (vehicle.ValueKind != JsonValueKind.Undefined && reference is { ValueKind: JsonValueKind.Null }) return null;
        reference ??= ItemClassifier.AttachDefinition(entity) is { } attach ? JsonQuery.Property(attach, "Manufacturer") : null;
        if (reference is null || reference.Value.ValueKind == JsonValueKind.Null) return null;
        var scalarReference = reference.Value.ValueKind == JsonValueKind.String ? reference.Value.GetString() : null;
        var id = scalarReference ?? JsonQuery.Text(reference.Value, "_RecordId_");
        DataCoreRecord? record = null; if (id is not null && catalog.TryById(id, out var byId)) record = byId;
        var path = scalarReference ?? JsonQuery.Text(reference.Value, "_RecordPath_"); if (record is null && path is not null && catalog.TryByPath(path, out var byPath)) record = byPath;
        if (record is null) return null;
        var value = await catalog.OpenValueAsync(record, token); var loc = JsonQuery.Property(value, "Localization"); var rawCode = JsonQuery.Property(value, "Code")?.ToString();
        var code = rawCode is not null && ManufacturerAliases.TryGetValue(rawCode,out var canonical) ? canonical : rawCode;
        var name = rawCode is not null && ManufacturerAliases.ContainsKey(rawCode) ? rawCode : loc is null ? null : localization.Translate(JsonQuery.Text(loc.Value, "Name"));
        return CompactDeep(new() { ["Code"] = EmptyToNull(code), ["Name"] = name, ["UUID"] = record.Id });
    }

    private async Task<JsonElement?> SuitDamageResistanceAsync(JsonElement entity, CancellationToken token)
    {
        var armor = JsonQuery.ObjectsOfType(entity, "SCItemSuitArmorParams").FirstOrDefault();
        if (armor.ValueKind == JsonValueKind.Undefined) return null;
        var reference = JsonQuery.Property(armor, "damageResistance");
        if (reference is null) return null;
        var id = reference.Value.ValueKind == JsonValueKind.String ? reference.Value.GetString() : JsonQuery.Text(reference.Value, "_RecordId_");
        var path = reference.Value.ValueKind == JsonValueKind.String ? reference.Value.GetString() : JsonQuery.Text(reference.Value, "_RecordPath_");
        DataCoreRecord? record = null;
        if (!string.IsNullOrWhiteSpace(id) && catalog.TryById(id, out var byId)) record = byId;
        if (record is null && !string.IsNullOrWhiteSpace(path) && catalog.TryByPath(path, out var byPath)) record = byPath;
        return record is null ? null : await catalog.OpenValueAsync(record, token);
    }

    private string[]? SuitProtectedBodyPartIds(JsonElement entity)
    {
        var armor = JsonQuery.ObjectsOfType(entity, "SCItemSuitArmorParams").FirstOrDefault();
        if (armor.ValueKind == JsonValueKind.Undefined) return null;
        var node = JsonQuery.Property(armor, "protectedBodyParts");
        if (node is null || node.Value.ValueKind != JsonValueKind.Array) return [];
        var ids = new List<string>();
        foreach (var value in node.Value.EnumerateArray())
        {
            var id = value.ValueKind == JsonValueKind.String ? value.GetString() : JsonQuery.Text(value, "_RecordId_");
            var path = value.ValueKind == JsonValueKind.String ? value.GetString() : JsonQuery.Text(value, "_RecordPath_");
            if (!string.IsNullOrWhiteSpace(id) && Guid.TryParse(id, out _)) ids.Add(id!);
            else if (!string.IsNullOrWhiteSpace(path) && catalog.TryByPath(path, out var record)) ids.Add(record.Id);
        }
        return ids.ToArray();
    }

    private async Task<JsonElement?> AmmoParamsAsync(JsonElement entity, CancellationToken token)
    {
        var container = JsonQuery.ObjectsOfType(entity, "SAmmoContainerComponentParams").FirstOrDefault();
        JsonElement? reference = container.ValueKind == JsonValueKind.Undefined ? null : JsonQuery.Property(container, "ammoParamsRecord");
        if (reference is null)
        {
            var weapon = JsonQuery.ObjectsOfType(entity, "SCItemWeaponComponentParams").FirstOrDefault();
            if (weapon.ValueKind != JsonValueKind.Undefined) reference = JsonQuery.Property(weapon, "ammoContainerRecord");
        }
        if (reference is null) return null;
        var record = ResolveRecord(reference.Value); if (record is null) return null;
        var value = await catalog.OpenValueAsync(record, token);
        var nestedContainer = JsonQuery.ObjectsOfType(value, "SAmmoContainerComponentParams").FirstOrDefault();
        if (nestedContainer.ValueKind != JsonValueKind.Undefined && JsonQuery.Property(nestedContainer, "ammoParamsRecord") is { } nestedReference && ResolveRecord(nestedReference) is { } ammoRecord) return await catalog.OpenValueAsync(ammoRecord, token);
        return value;
    }

    private DataCoreRecord? AmmoParamsRecord(JsonElement entity)
    {
        var container = JsonQuery.ObjectsOfType(entity, "SAmmoContainerComponentParams").FirstOrDefault();
        JsonElement? reference = container.ValueKind == JsonValueKind.Undefined ? null : JsonQuery.Property(container, "ammoParamsRecord");
        if (reference is null) return null;
        return ResolveRecord(reference.Value);
    }

    private DataCoreRecord? ResolveRecord(JsonElement reference)
    {
        var id = reference.ValueKind == JsonValueKind.String ? reference.GetString() : JsonQuery.Text(reference, "_RecordId_");
        var path = reference.ValueKind == JsonValueKind.String ? reference.GetString() : JsonQuery.Text(reference, "_RecordPath_");
        if (!string.IsNullOrWhiteSpace(id) && catalog.TryById(id, out var byId)) return byId;
        return !string.IsNullOrWhiteSpace(path) && catalog.TryByPath(path, out var byPath) ? byPath : null;
    }

    private async Task<JsonElement?> ResolveValueAsync(JsonElement? reference, CancellationToken token)
    {
        if (reference is null) return null;
        var record = ResolveRecord(reference.Value);
        return record is null ? null : await catalog.OpenValueAsync(record, token);
    }

    private object[] WeaponAttachments(JsonElement entity) => JsonQuery.ObjectsOfType(entity, "SItemPortLoadoutEntryParams").Select(entry =>
    {
        var reference = JsonQuery.Property(entry, "entityClassReference"); var uuid = ResolveReference(reference);
        if (uuid is null && JsonQuery.Text(entry, "entityClassName") is { Length: > 0 } className && catalog.TryByName("EntityClassDefinition." + className, out var record)) uuid = record.Id;
        return (object)CompactDeep(new() { ["Port"] = JsonQuery.Text(entry, "itemPortName"), ["UUID"] = uuid, ["ClassName"] = JsonQuery.Text(entry, "entityClassName") });
    }).ToArray();

    private async Task<Dictionary<string, object?>?> MeleeWeaponAsync(JsonElement entity, CancellationToken token)
    {
        var component = JsonQuery.ObjectsOfType(entity, "SMeleeWeaponComponentParams").FirstOrDefault();
        if (component.ValueKind == JsonValueKind.Undefined) return null;
        var output = ScalarAttributes(component, ["helper", "audioTriggerName", "matFxTriggerName", "proceduralAnimationRecord"]);
        var reference = JsonQuery.Property(component, "meleeCombatConfig");
        var config = await ResolveValueAsync(reference, token);
        if (config is null) return output.Count == 0 ? null : output;
        var attacks = new List<object>();
        var nodes = JsonQuery.Property(config.Value, "attackCategoryParams");
        foreach (var attack in Elements(nodes))
        {
            var formatted = ScalarAttributes(attack, ["cameraShakeParams", "fullbodyAnimation"]);
            var damageNode = JsonQuery.Property(attack, "damageInfo");
            if (damageNode is not null)
            {
                var damage = Damage(damageNode.Value); formatted["Damage"] = damage;
                formatted["DamageTotal"] = damage.Values.Sum(value => Convert.ToDouble(value ?? 0, System.Globalization.CultureInfo.InvariantCulture));
            }
            attacks.Add(CompactDeep(formatted));
        }
        output["AttackConfig"] = attacks.ToArray();
        return CompactDeep(output);
    }

    private async Task<Dictionary<string, object?>?> MineableAsync(JsonElement entity, CancellationToken token)
    {
        var parameters = JsonQuery.ObjectsOfType(entity, "MineableParams").FirstOrDefault();
        if (parameters.ValueKind == JsonValueKind.Undefined) return null;
        var globalReference = JsonQuery.Property(parameters, "globalParams");
        var compositionReference = JsonQuery.Property(parameters, "composition");
        var compositionRecord = compositionReference is null ? null : ResolveRecord(compositionReference.Value);
        JsonElement? composition = compositionRecord is null ? null : await catalog.OpenValueAsync(compositionRecord, token);
        if (composition is null) return null;
        var parts = new List<object>();
        foreach (var part in Elements(JsonQuery.Property(composition.Value, "compositionArray")))
        {
            var elementReference = JsonQuery.Property(part, "mineableElement");
            var elementRecord = elementReference is null ? null : ResolveRecord(elementReference.Value);
            JsonElement? element = elementRecord is null ? null : await catalog.OpenValueAsync(elementRecord, token);
            var resourceReference = element is null ? null : JsonQuery.Property(element.Value, "resourceType");
            var resourceRecord = resourceReference is null ? null : ResolveRecord(resourceReference.Value);
            JsonElement? resource = resourceRecord is null ? null : await catalog.OpenValueAsync(resourceRecord, token);
            parts.Add(CompactDeep(new()
            {
                ["UUID"] = elementRecord?.Id,
                ["ResourceTypeReference"] = resourceRecord?.Id,
                ["ResourceTypeClassName"] = resourceRecord is null ? null : JsonQuery.ClassPart(resourceRecord.Name),
                ["ResourceTypeDisplayName"] = resource is null ? null : localization.Translate(JsonQuery.Text(resource.Value, "displayName")) ?? JsonQuery.Text(resource.Value, "displayName"),
                ["MinPercentage"] = JsonQuery.Number(part, "minPercentage"), ["MaxPercentage"] = JsonQuery.Number(part, "maxPercentage"),
                ["Probability"] = JsonQuery.Number(part, "probability"), ["QualityScale"] = JsonQuery.Number(part, "qualityScale"), ["CurveExponent"] = JsonQuery.Number(part, "curveExponent")
            }));
        }
        var globalRecord = globalReference is null ? null : ResolveRecord(globalReference.Value);
        return CompactDeep(new()
        {
            ["GlobalParamsReference"] = globalRecord?.Id,
            ["CompositionReference"] = compositionRecord!.Id,
            ["DepositName"] = localization.Translate(JsonQuery.Text(composition.Value, "depositName")) ?? JsonQuery.Text(composition.Value, "depositName"),
            ["MinimumDistinctElements"] = JsonQuery.Number(composition.Value, "minimumDistinctElements"),
            ["Composition"] = parts.ToArray(),
            ["Signature"] = RadarSignature(entity, 4)
        });
    }

    private static double? RadarSignature(JsonElement entity, int index)
    {
        var system = JsonQuery.ObjectsOfType(entity, "SSCSignatureSystemParams").FirstOrDefault(); if (system.ValueKind == JsonValueKind.Undefined) return null;
        var signatures = JsonQuery.DescendantProperty(system, "signatures"); if (signatures is not { ValueKind: JsonValueKind.Array } || signatures.Value.GetArrayLength() <= index) return null;
        var value = signatures.Value[index]; return value.ValueKind == JsonValueKind.Number ? value.GetDouble() : null;
    }

    private async Task<Dictionary<string, object?>?> MiningLaserAsync(JsonElement entity, string type, CancellationToken token)
    {
        if (!type.Equals("WeaponMining", StringComparison.OrdinalIgnoreCase)) return null;
        var laser = JsonQuery.ObjectsOfType(entity, "SEntityComponentMiningLaserParams").FirstOrDefault();
        if (laser.ValueKind == JsonValueKind.Undefined) return null;
        var output = ScalarAttributes(laser, ["globalParams"]);
        var global = await ResolveValueAsync(JsonQuery.Property(laser, "globalParams"), token);
        if (global is not null) { var globalParams = ScalarAttributes(global.Value); globalParams["Team"] = JsonQuery.Text(global.Value, "team") ?? "Unknown"; output["GlobalParams"] = globalParams; }
        JsonElement? fracture = null, extraction = null;
        var weapon = JsonQuery.ObjectsOfType(entity, "SCItemWeaponComponentParams").FirstOrDefault();
        if (weapon.ValueKind != JsonValueKind.Undefined)
            foreach (var action in Elements(JsonQuery.Property(weapon, "fireActions")))
            {
                var actionType = JsonQuery.Text(action, "_Type_");
                if (actionType == "SWeaponActionGatheringBeamParams") extraction ??= action;
                else if (actionType == "SWeaponActionFireBeamParams" && string.Equals(JsonQuery.Text(action, "hitType"), "Extraction", StringComparison.OrdinalIgnoreCase)) extraction ??= action;
                else if (actionType == "SWeaponActionFireBeamParams") fracture ??= action;
            }
        static double? DamagePerSecond(JsonElement? action)
        {
            if (action is null) return null; var info = JsonQuery.ObjectsOfType(JsonQuery.Property(action.Value, "damagePerSecond") ?? default, "DamageInfo").FirstOrDefault();
            if (info.ValueKind == JsonValueKind.Undefined) return null;
            var total = new[] { "Physical", "Energy", "Distortion", "Thermal", "Biochemical", "Stun" }.Sum(key => JsonQuery.Number(info, "Damage" + key) ?? 0);
            return total == 0 ? null : total;
        }
        var power = DamagePerSecond(fracture); var extractionRate = extraction is null ? null : JsonQuery.Text(extraction.Value, "_Type_") == "SWeaponActionGatheringBeamParams" ? JsonQuery.Number(extraction.Value, "collectionRate") : DamagePerSecond(extraction);
        var throttle = JsonQuery.Number(laser, "throttleMinimum"); var hold = global is null ? null : JsonQuery.Number(global.Value, "throttleHoldAccFactor"); var factor = throttle is null ? hold : hold is null ? throttle : Math.Min(throttle.Value, hold.Value);
        output["PowerTransfer"] = power; output["MinPowerTransfer"] = power is null || factor is null ? null : Math.Round(power.Value * factor.Value, 2);
        output["OptimalRange"] = fracture is null ? null : JsonQuery.Number(fracture.Value, "fullDamageRange"); output["MaximumRange"] = fracture is null ? null : JsonQuery.Number(fracture.Value, "zeroDamageRange");
        output["ExtractionThroughput"] = extractionRate; output["CollectionPointRadius"] = extraction is null ? fracture is null ? null : JsonQuery.Number(fracture.Value, "hitRadius") : JsonQuery.Number(extraction.Value, "beamRadius") ?? JsonQuery.Number(extraction.Value, "hitRadius");
        var ports = JsonQuery.ObjectsOfType(entity, "SItemPortDef").Count(port => (JsonQuery.Text(port, "Name") ?? JsonQuery.Text(port, "name") ?? "").Contains("module", StringComparison.OrdinalIgnoreCase)); output["ModuleSlots"] = ports;
        var modifiers = new Dictionary<string, object?>();
        void Modifier(string outputName, string propertyName) { var property = JsonQuery.DescendantProperty(laser, propertyName); var value = property is null ? null : JsonQuery.DescendantProperty(property.Value, "value"); if (value is { ValueKind: JsonValueKind.Number }) modifiers[outputName] = value.Value.GetDouble(); }
        Modifier("Instability", "laserInstability"); Modifier("OptimalChargeRate", "optimalChargeWindowRateModifier"); Modifier("OptimalChargeWindow", "optimalChargeWindowSizeModifier"); Modifier("OverchargeRate", "catastrophicChargeWindowRateModifier"); Modifier("Resistance", "resistanceModifier"); Modifier("ShatterDamage", "shatterdamageModifier"); Modifier("ClusterFactor", "clusterFactorModifier");
        var filter = JsonQuery.DescendantProperty(laser, "filterModifier"); if (filter is not null && JsonQuery.Number(filter.Value, "value") is { } filterValue) { modifiers["AllChargeRates"] = filterValue; modifiers["InertMaterials"] = -filterValue; }
        output["Modifiers"] = CompactDeep(modifiers); return CompactDeep(output);
    }

    private async Task<Dictionary<string, object?>?> GrenadeAsync(JsonElement entity, string? subType, CancellationToken token)
    {
        if (!string.Equals(subType, "Grenade", StringComparison.OrdinalIgnoreCase)) return null;
        var spawnReference = JsonQuery.DescendantProperty(entity, "entityToSpawn"); var hazard = await ResolveValueAsync(spawnReference, token); if (hazard is null) return null;
        var parameters = JsonQuery.ObjectsOfType(hazard.Value, "HazardComponentParams").FirstOrDefault(); if (parameters.ValueKind == JsonValueKind.Undefined) return null;
        var damageNode = JsonQuery.Property(parameters, "damagePerHit"); var damage = damageNode is null ? new Dictionary<string, object?>() : Damage(damageNode.Value);
        var perTick = damage.Values.Sum(value => Convert.ToDouble(value ?? 0, System.Globalization.CultureInfo.InvariantCulture));
        var primary = damage.Where(pair => Convert.ToDouble(pair.Value ?? 0, System.Globalization.CultureInfo.InvariantCulture) > 0).OrderByDescending(pair => Convert.ToDouble(pair.Value, System.Globalization.CultureInfo.InvariantCulture)).FirstOrDefault();
        var period = JsonQuery.Number(parameters, "damagePeriod"); var state = JsonQuery.ObjectsOfType(hazard.Value, "SStateAutoChange").FirstOrDefault(); var duration = state.ValueKind == JsonValueKind.Undefined ? null : JsonQuery.Number(state, "Delay") ?? JsonQuery.Number(state, "delay");
        var sphere = JsonQuery.ObjectsOfType(parameters, "SSphereHazardAreaShapeParams").FirstOrDefault();
        return CompactDeep(new() { ["AreaOfEffect"] = sphere.ValueKind == JsonValueKind.Undefined ? null : JsonQuery.Number(sphere, "radius"), ["DamageType"] = primary.Key, ["Damage"] = period > 0 && duration is not null ? Math.Round(perTick * duration.Value / period.Value) : perTick, ["DamagePerTick"] = perTick, ["DamagePeriod"] = period, ["Duration"] = duration, ["IgnoreShields"] = JsonQuery.Boolean(parameters, "ignoreShields") });
    }

    private async Task EnhanceWeaponAttachmentAsync(Dictionary<string, object?> std, JsonElement entity, string type, string? subType, string className, string description, CancellationToken token)
    {
        if (!type.Equals("WeaponAttachment", StringComparison.OrdinalIgnoreCase) || std.GetValueOrDefault("WeaponAttachment") is not Dictionary<string, object?> output) return;
        if (subType == "Utility") { var parsed = ParseDescription(description).Data; if (parsed is not null && parsed.TryGetValue("Class", out var utilityClass)) output["UtilityClass"] = utilityClass; }
        var modifier = JsonQuery.ObjectsOfType(entity, "SWeaponModifierComponentParams").FirstOrDefault();
        if (subType == "Barrel" && modifier.ValueKind != JsonValueKind.Undefined)
        {
            var stats = JsonQuery.DescendantProperty(modifier, "weaponStats"); var recoil = stats is null ? null : JsonQuery.Property(stats.Value, "recoilModifier"); var aimRecoil = recoil is null ? null : JsonQuery.Property(recoil.Value, "aimRecoilModifier"); var spread = stats is null ? null : JsonQuery.Property(stats.Value, "spreadModifier");
            var fireEffect = JsonQuery.ObjectsOfType(modifier, "SWeaponParticleEffectParams").FirstOrDefault(); var lower = (description + " " + className).ToLowerInvariant();
            var kind = lower.Contains("flash hider") || lower.Contains("flhd") ? "flashhider" : lower.Contains("compensator") || lower.Contains("_comp") ? "compensator" : lower.Contains("stabilizer") || lower.Contains("_stab") ? "stabilizer" : null;
            double? N(JsonElement? node, string name) => node is null ? null : JsonQuery.Number(node.Value, name);
            Dictionary<string, object?> barrel = new();
            if (kind == "flashhider") { var flash = fireEffect.ValueKind == JsonValueKind.Undefined ? null : JsonQuery.Number(fireEffect, "scale"); var stability = N(recoil, "fireRecoilStrengthMultiplier"); var smoothness = N(recoil, "randomnessMultiplier"); barrel = CompactDeep(new() { ["Type"] = "Flash Hider", ["MuzzleFlashScale"] = flash, ["MuzzleFlashScaleChange"] = flash is null ? null : Math.Round(flash.Value - 1, 2), ["RecoilStability"] = stability, ["RecoilStabilityChange"] = stability is null ? null : Math.Round(1 - stability.Value, 2), ["RecoilSmoothness"] = smoothness, ["RecoilSmoothnessChange"] = smoothness is null ? null : Math.Round(1 - smoothness.Value, 2) }); }
            else if (kind == "compensator") { var visual = N(aimRecoil, "randomPitchMultiplier"); var recoilValue = N(recoil, "fireRecoilStrengthMultiplier"); var audible = N(stats, "soundRadiusMultiplier"); barrel = CompactDeep(new() { ["Type"] = "Compensator", ["MuzzleFlashDelay"] = fireEffect.ValueKind == JsonValueKind.Undefined ? null : JsonQuery.Number(fireEffect, "delay"), ["VisualRecoil"] = visual, ["VisualRecoilChange"] = visual is null ? null : Math.Round(visual.Value - 1, 2), ["AimRecoil"] = recoilValue, ["AimRecoilChange"] = recoilValue is null ? null : Math.Round(recoilValue.Value - 1, 2), ["AudibleRange"] = audible, ["AudibleRangeChange"] = audible is null ? null : Math.Round(audible.Value - 1, 2) }); }
            else if (kind == "stabilizer") { var spreadValue = N(spread, "maxMultiplier"); var speed = N(stats, "projectileSpeedMultiplier"); var visual = N(aimRecoil, "randomPitchMultiplier"); var recoilValue = N(recoil, "fireRecoilStrengthMultiplier"); barrel = CompactDeep(new() { ["Type"] = "Stabilizer", ["Spread"] = spreadValue, ["SpreadChange"] = spreadValue is null ? null : Math.Round(spreadValue.Value - 1, 2), ["ProjectileSpeed"] = speed, ["ProjectileSpeedChange"] = speed is null ? null : Math.Round(speed.Value - 1, 2), ["VisualRecoil"] = visual, ["VisualRecoilChange"] = visual is null ? null : Math.Round(visual.Value - 1, 2), ["AimRecoil"] = recoilValue, ["AimRecoilChange"] = recoilValue is null ? null : Math.Round(recoilValue.Value - 1, 2) }); }
            if (barrel.Count > 0) output["Barrel"] = barrel;
        }
        var auxiliary = JsonQuery.ObjectsOfType(entity, "SAuxiliaryWeaponActionComponentParams").FirstOrDefault(); var beam = auxiliary.ValueKind == JsonValueKind.Undefined ? default : JsonQuery.ObjectsOfType(auxiliary, "SAuxiliaryWeaponActionBeamParams").FirstOrDefault();
        if (beam.ValueKind != JsonValueKind.Undefined)
        {
            var rgb = JsonQuery.ObjectsOfType(beam, "RGB").FirstOrDefault(); Dictionary<string, object?>? color = null;
            if (rgb.ValueKind != JsonValueKind.Undefined) { int C(string key) { var value = JsonQuery.Number(rgb, key) ?? JsonQuery.Number(rgb, key.ToLowerInvariant()) ?? 0; return Math.Clamp((int)Math.Round(value <= 1 ? value * 255 : value), 0, 255); } color = new() { ["R"] = C("R"), ["G"] = C("G"), ["B"] = C("B") }; }
            output["LaserPointer"] = CompactDeep(new() { ["Pausable"] = JsonQuery.Boolean(auxiliary, "pausable"), ["AlwaysOn"] = JsonQuery.Boolean(auxiliary, "alwaysOn"), ["Range"] = JsonQuery.Number(beam, "range"), ["Color"] = color, ["ColorCss"] = color is null ? null : $"rgb({color["R"]},{color["G"]},{color["B"]})" });
        }
        var lights = new List<object>();
        foreach (var entry in JsonQuery.ObjectsOfType(entity, "SItemPortLoadoutEntryParams"))
        {
            if (JsonQuery.Number(entry, "skipPart") == 1) continue; var reference = JsonQuery.Property(entry, "entityClassReference"); var record = reference is null ? null : ResolveRecord(reference.Value);
            if (record is null && JsonQuery.Text(entry, "entityClassName") is { Length: > 0 } childName && catalog.TryByName("EntityClassDefinition." + childName, out var byName)) record = byName; if (record is null) continue;
            var child = await catalog.OpenValueAsync(record, token); var light = JsonQuery.ObjectsOfType(child, "LightComponentParams").FirstOrDefault(); if (light.ValueKind == JsonValueKind.Undefined) continue;
            var state = JsonQuery.Property(light, "defaultState"); var size = JsonQuery.Property(light, "sizeParams"); lights.Add(CompactDeep(new() { ["PortName"] = JsonQuery.Text(entry, "itemPortName"), ["ClassName"] = JsonQuery.ClassPart(record.Name), ["Name"] = JsonQuery.ClassPart(record.Name), ["LightType"] = JsonQuery.Text(light, "lightType"), ["LightRadius"] = size is null ? null : JsonQuery.Number(size.Value, "lightRadius"), ["Intensity"] = state is null ? null : JsonQuery.Number(state.Value, "intensity"), ["Temperature"] = JsonQuery.Boolean(light, "useTemperature") == true && state is not null ? JsonQuery.Number(state.Value, "temperature") : null }));
        }
        if (lights.Count > 0) output["Flashlight"] = lights.ToArray();
    }

    private static Dictionary<string, object?> ScalarAttributes(JsonElement node, string[]? excluded = null)
    {
        var skip = new HashSet<string>(excluded ?? [], StringComparer.OrdinalIgnoreCase) { "_Type_", "_Pointer_" };
        var output = new Dictionary<string, object?>();
        if (node.ValueKind != JsonValueKind.Object) return output;
        foreach (var property in node.EnumerateObject())
        {
            if (skip.Contains(property.Name)) continue;
            object? value = property.Value.ValueKind switch { JsonValueKind.String => property.Value.GetString(), JsonValueKind.Number when property.Value.TryGetInt64(out var integer) => integer, JsonValueKind.Number => property.Value.GetDouble(), JsonValueKind.True => 1, JsonValueKind.False => 0, _ => null };
            if (value is not null) output[char.ToUpperInvariant(property.Name[0]) + property.Name[1..]] = value;
        }
        return output;
    }

    private static Dictionary<string, object?> Damage(JsonElement node) => new(StringComparer.Ordinal)
    {
        ["Physical"] = JsonQuery.Number(node, "DamagePhysical") ?? 0, ["Energy"] = JsonQuery.Number(node, "DamageEnergy") ?? 0,
        ["Distortion"] = JsonQuery.Number(node, "DamageDistortion") ?? 0, ["Thermal"] = JsonQuery.Number(node, "DamageThermal") ?? 0,
        ["Biochemical"] = JsonQuery.Number(node, "DamageBiochemical") ?? 0, ["Stun"] = JsonQuery.Number(node, "DamageStun") ?? 0
    };

    private static IEnumerable<JsonElement> Elements(JsonElement? node)
    {
        if (node is null) yield break;
        if (node.Value.ValueKind == JsonValueKind.Array) foreach (var child in node.Value.EnumerateArray()) yield return child;
        else if (node.Value.ValueKind == JsonValueKind.Object) foreach (var property in node.Value.EnumerateObject()) yield return property.Value;
    }

    private async Task<Dictionary<string, object?>?> InventoryContainerAsync(JsonElement entity, CancellationToken token)
    {
        var component = JsonQuery.ObjectsOfType(JsonQuery.Property(entity, "Components") ?? default, "SCItemInventoryContainerComponentParams").FirstOrDefault();
        if (component.ValueKind == JsonValueKind.Undefined) return null;
        var reference = JsonQuery.Property(component, "containerParams"); if (reference is null) return null;
        var id = reference.Value.ValueKind == JsonValueKind.String ? reference.Value.GetString() : JsonQuery.Text(reference.Value, "_RecordId_");
        var path = reference.Value.ValueKind == JsonValueKind.String ? reference.Value.GetString() : JsonQuery.Text(reference.Value, "_RecordPath_");
        DataCoreRecord? record = null; if (id is not null && catalog.TryById(id, out var byId)) record = byId; if (record is null && path is not null && catalog.TryByPath(path, out var byPath)) record = byPath; if (record is null) return null;
        var value = await catalog.OpenValueAsync(record, token); var dimensions = JsonQuery.Property(value, "interiorDimensions"); var inventoryType = JsonQuery.Property(value, "inventoryType");
        var typeName = inventoryType is null ? null : JsonQuery.Text(inventoryType.Value, "_Type_"); var open = typeName == "InventoryOpenContainerType"; var closed = typeName == "InventoryClosedContainerType";
        double? capacity = null; string? unitName = null; int? unit = null;
        if (open && dimensions is not null) { capacity = Math.Round((JsonQuery.Number(dimensions.Value, "x") ?? 0) * (JsonQuery.Number(dimensions.Value, "y") ?? 0) * (JsonQuery.Number(dimensions.Value, "z") ?? 0) / 1.953125d, 2); unitName = "SCU"; unit = 0; }
        else if (closed && inventoryType is not null)
        {
            var capacityNode = JsonQuery.Property(inventoryType.Value, "capacity");
            if (JsonQuery.DescendantProperty(capacityNode ?? default, "standardCargoUnits") is { ValueKind: JsonValueKind.Number } scu) { capacity = scu.GetDouble(); unitName = "SCU"; unit = 0; }
            else if (JsonQuery.DescendantProperty(capacityNode ?? default, "centiSCU") is { ValueKind: JsonValueKind.Number } centi) { capacity = centi.GetDouble(); unitName = "cSCU"; unit = 2; }
            else if (JsonQuery.DescendantProperty(capacityNode ?? default, "microSCU") is { ValueKind: JsonValueKind.Number } micro) { capacity = micro.GetDouble(); unitName = "\u00b5SCU"; unit = 6; }
        }
        var output = new Dictionary<string, object?> { ["SCU"] = capacity is null || unit is null ? null : Math.Round(capacity.Value * Math.Pow(10, -unit.Value), 4), ["Unit"] = unit, ["UnitName"] = unitName, ["X"] = dimensions is null ? 0 : JsonQuery.Number(dimensions.Value, "x") ?? 0, ["Y"] = dimensions is null ? 0 : JsonQuery.Number(dimensions.Value, "y") ?? 0, ["Z"] = dimensions is null ? 0 : JsonQuery.Number(dimensions.Value, "z") ?? 0, ["MinSize"] = open && inventoryType is not null ? Vector(JsonQuery.Property(inventoryType.Value, "minPermittedItemSize")) : null, ["MaxSize"] = open && inventoryType is not null ? Vector(JsonQuery.Property(inventoryType.Value, "maxPermittedItemSize")) : null, ["IsOpenContainer"] = open, ["IsExternalContainer"] = open && inventoryType is not null && JsonQuery.Boolean(inventoryType.Value, "isExternalContainer") == true, ["IsClosedContainer"] = closed, ["UUID"] = record.Id };
        return CompactDeep(output);
    }
    private static Dictionary<string, object?>? Vector(JsonElement? node) => node is null ? null : new() { ["X"] = JsonQuery.Number(node.Value, "x") ?? 0, ["Y"] = JsonQuery.Number(node.Value, "y") ?? 0, ["Z"] = JsonQuery.Number(node.Value, "z") ?? 0 };

    private static string[] EntityTags(JsonElement entity)
    {
        var node = JsonQuery.Property(entity, "tags"); if (node is null) return [];
        var ids = new List<string>();
        void AddReference(JsonElement value) { var id = value.ValueKind == JsonValueKind.String ? value.GetString() : JsonQuery.Text(value, "_RecordId_") ?? JsonQuery.Text(value, "value"); if (Guid.TryParse(id, out _)) ids.Add(id!.ToLowerInvariant()); }
        if (node.Value.ValueKind == JsonValueKind.Array) foreach (var child in node.Value.EnumerateArray()) AddReference(child);
        else if (node.Value.ValueKind == JsonValueKind.Object) foreach (var property in node.Value.EnumerateObject()) { if (property.Value.ValueKind == JsonValueKind.Array) foreach (var child in property.Value.EnumerateArray()) AddReference(child); else AddReference(property.Value); }
        return ids.ToArray();
    }
    private static string[] StringList(JsonElement? value) => value is null ? [] : value.Value.ValueKind == JsonValueKind.Array ? value.Value.EnumerateArray().Select(v => v.ToString()).Where(s => s.Length > 0).ToArray() : value.Value.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    private static int? Integer(JsonElement value, string property) { var number = JsonQuery.Number(value, property); return number is null ? null : Convert.ToInt32(number.Value); }
    private static double? FindMass(JsonElement entity)
    {
        var component = JsonQuery.ObjectsOfType(entity, "SEntityRigidPhysicsControllerParams").FirstOrDefault();
        if (component.ValueKind != JsonValueKind.Undefined)
        {
            var mass = JsonQuery.Property(component, "Mass") ?? JsonQuery.Property(component, "mass");
            if (mass is { ValueKind: JsonValueKind.Number }) return mass.Value.GetDouble();
        }
        return null;
    }
    private static double? CargoVolume(JsonElement? volume)
    {
        if (volume is null) return null; var node = volume.Value;
        var scu = JsonQuery.DescendantProperty(node, "standardCargoUnits"); if (scu is { ValueKind: JsonValueKind.Number }) return scu.Value.GetDouble();
        var centi = JsonQuery.DescendantProperty(node, "centiSCU"); if (centi is { ValueKind: JsonValueKind.Number }) return centi.Value.GetDouble() * 1e-2;
        var micro = JsonQuery.DescendantProperty(node, "microSCU"); return micro is { ValueKind: JsonValueKind.Number } ? micro.Value.GetDouble() * 1e-6 : null;
    }
    private object[] Ports(JsonElement entity)
    {
        var components = JsonQuery.Property(entity, "Components"); if (components is null) return [];
        var container = JsonQuery.ObjectsOfType(components.Value, "SItemPortContainerComponentParams").FirstOrDefault(); if (container.ValueKind == JsonValueKind.Undefined) return [];
        var node = JsonQuery.Property(container, "Ports"); if (node is null || node.Value.ValueKind != JsonValueKind.Array) return [];
        var loadout = BuildLoadoutMap(entity);
        return node.Value.EnumerateArray().Where(port => JsonQuery.Text(port, "_Type_") == "SItemPortDef").Select(port =>
        {
            var name = JsonQuery.Text(port, "Name"); var rawFlags = JsonQuery.Text(port, "Flags"); var flags = Split(rawFlags); var max = JsonQuery.Number(port, "MaxSize");
            var displayName = JsonQuery.Text(port, "DisplayName"); var translatedDisplayName = localization.Translate(displayName); var resolvedDisplayName = string.IsNullOrEmpty(translatedDisplayName) ? displayName : translatedDisplayName;
            var result = new Dictionary<string, object?> { ["PortName"] = name, ["DisplayName"] = resolvedDisplayName, ["Size"] = max, ["MinSize"] = JsonQuery.Number(port, "MinSize"), ["MaxSize"] = max, ["Flags"] = SparseTokens(rawFlags), ["Tags"] = SparseTokens(JsonQuery.Text(port, "PortTags")), ["RequiredTags"] = SparseTokens(JsonQuery.Text(port, "RequiredPortTags"), trimDollar: true), ["Types"] = PortTypes(port), ["CompatibleTypes"] = CompatibleTypes(port), ["EquippedItem"] = ResolvePortItem(port) ?? (name is not null && loadout.TryGetValue(name, out var equipped) ? equipped : null) };
            var lower = resolvedDisplayName?.ToLowerInvariant() ?? ""; if (lower.Contains("magazine")) result["Position"] = "magazine_well"; else if (lower.Contains("optic")) result["Position"] = "optics"; else if (lower.Contains("underbarrel")) result["Position"] = "underbarrel"; else if (lower.Contains("barrel")) result["Position"] = "barrel";
            result["Uneditable"] = flags.Any(value => value.Equals("$uneditable", StringComparison.OrdinalIgnoreCase) || value.Equals("uneditable", StringComparison.OrdinalIgnoreCase) || value.Equals("invisible", StringComparison.OrdinalIgnoreCase));
            return (object)CompactDeep(result);
        }).ToArray();
    }
    private static object SparseTokens(string? value, bool trimDollar = false)
    {
        if (string.IsNullOrWhiteSpace(value)) return Array.Empty<string>();
        var raw = value.Split(' '); var populated = raw.Select((token, index) => (Token: token.Trim(), Index: index)).Where(entry => entry.Token.Length > 0).ToArray();
        string CleanToken(string token) => trimDollar ? token.TrimStart('$') : token;
        if (populated.Length == raw.Length) return populated.Select(entry => CleanToken(entry.Token)).ToArray();
        return populated.ToDictionary(entry => entry.Index.ToString(System.Globalization.CultureInfo.InvariantCulture), entry => CleanToken(entry.Token));
    }
    private Dictionary<string, string> BuildLoadoutMap(JsonElement entity)
    {
        var output = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in JsonQuery.ObjectsOfType(entity, "SItemPortLoadoutEntryParams"))
        {
            var name = JsonQuery.Text(entry, "itemPortName"); if (string.IsNullOrWhiteSpace(name)) continue;
            var reference = JsonQuery.Property(entry, "entityClassReference"); var id = ResolveReference(reference);
            if (id is null) { var className = JsonQuery.Text(entry, "entityClassName"); if (!string.IsNullOrWhiteSpace(className) && catalog.TryByName("EntityClassDefinition." + className, out var record)) id = record.Id; }
            if (id is not null) output[name] = id;
        }
        return output;
    }
    private string? ResolveReference(JsonElement? item)
    {
        if (item is null || item.Value.ValueKind == JsonValueKind.Null) return null;
        var id = item.Value.ValueKind == JsonValueKind.Object ? JsonQuery.Text(item.Value, "_RecordId_") : null; if (id is not null) return id;
        var path = item.Value.ValueKind == JsonValueKind.String ? item.Value.GetString() : JsonQuery.Text(item.Value, "_RecordPath_"); return path is not null && catalog.TryByPath(path, out var record) ? record.Id : null;
    }
    private string? ResolvePortItem(JsonElement port)
    {
        var item = JsonQuery.DescendantProperty(JsonQuery.Property(port, "defaultItem") ?? default, "entityClass"); if (item is null || item.Value.ValueKind == JsonValueKind.Null) return null;
        return ResolveReference(item);
    }
    private static string[] PortTypes(JsonElement port)
    {
        var output = new List<string>(); var types = JsonQuery.Property(port, "Types"); if (types is null) return [];
        foreach (var entry in types.Value.ValueKind == JsonValueKind.Array ? types.Value.EnumerateArray() : []) { var major = JsonQuery.Text(entry, "Type"); if (string.IsNullOrEmpty(major)) continue; var subNode = JsonQuery.Property(entry, "SubTypes"); var subs = StringList(subNode); if (subs.Length == 0) output.Add(major); else output.AddRange(subs.Select(sub => $"{major}.{sub}")); }
        return output.ToArray();
    }
    private static object[] CompatibleTypes(JsonElement port)
    {
        var types = JsonQuery.Property(port, "Types"); if (types is null || types.Value.ValueKind != JsonValueKind.Array) return [];
        var output = new List<object>();
        foreach (var entry in types.Value.EnumerateArray())
        {
            var major = JsonQuery.Text(entry, "Type"); if (string.IsNullOrEmpty(major)) continue;
            var subTypes = StringList(JsonQuery.Property(entry, "SubTypes")).Distinct().ToArray();
            output.Add(CompactDeep(new Dictionary<string, object?> { ["Type"] = major, ["SubTypes"] = subTypes }));
        }
        return output.ToArray();
    }
    private static string[] Split(string? value) => string.IsNullOrWhiteSpace(value) ? [] : value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    private static (Dictionary<string, string>? Data, string Text) ParseDescription(string description)
    {
        description = description.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\\n", "\n").Replace('‘', '\'').Replace('’', '\'').Replace('“', '"').Replace('”', '"').Replace('`', '\'').Replace('´', '\'').Replace('\u00a0', ' ').Replace('–', '-').Replace('—', '-');
        description = System.Text.RegularExpressions.Regex.Replace(description, "[ \\t]+", " ").Trim();
        description = System.Text.RegularExpressions.Regex.Replace(description, @"(?im)^\s*\(PH\)\s*", "");
        var lines = description.Split('\n'); var data = new Dictionary<string, string>(); var consumed = new HashSet<int>();
        for (var index = 0; index < lines.Length; index++)
        {
            var colon = lines[index].IndexOf(':'); if (colon <= 0 || colon > 35 || string.IsNullOrWhiteSpace(lines[index][(colon + 1)..])) continue;
            var key = lines[index][..colon].Trim(); if (!System.Text.RegularExpressions.Regex.IsMatch(key, "^[A-Z0-9][A-Za-z0-9 .-]{0,33}$")) continue;
            var value = lines[index][(colon + 1)..].Trim().TrimEnd('.', ',', ';'); if (value.Length == 0) continue; data[key] = value; consumed.Add(index);
        }
        var prose = string.Join('\n', lines.Where((_, index) => !consumed.Contains(index))).Trim();
        if (System.Text.RegularExpressions.Regex.IsMatch(prose, "PLACEHOLDER|\\[PH\\]|\\{PH\\}", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) prose = "";
        return (data.Count == 0 ? null : data, prose);
    }
    private static string? EmptyToNull(string? value) => string.IsNullOrEmpty(value) ? null : value;
    private static string[] EventSources(string className, string[] tagList)
    {
        var haystack = (className + " " + string.Join(' ', tagList)).ToLowerInvariant(); var output = new List<string>();
        foreach (var (needle, label) in EventSourceRules) if (haystack.Contains(needle, StringComparison.Ordinal) && !output.Contains(label, StringComparer.Ordinal)) output.Add(label);
        return output.ToArray();
    }
    private static Dictionary<string, object?> CompactDeep(Dictionary<string, object?> value)
    {
        foreach (var key in value.Keys.ToArray())
        {
            value[key] = Clean(value[key]); if (value[key] is null || value[key] is Array array && array.Length == 0 || value[key] is System.Collections.ICollection collection && collection.Count == 0) value.Remove(key);
        }
        return value;
    }
    private static object? Clean(object? value)
    {
        if (value is Dictionary<string, object?> dictionary) return CompactDeep(dictionary);
        if (value is object[] array) return array.Select(Clean).Where(item => item is not null).ToArray();
        if (value is string[] strings) return strings;
        return value;
    }
    private static readonly HashSet<string> ExcludedTypes = new(StringComparer.OrdinalIgnoreCase) { "undefined", "airtrafficcontroller", "button", "char_body", "char_head", "char_hair_color", "char_head_eyebrow", "char_head_eyelash", "char_head_eyes", "char_head_hair", "char_lens", "char_skin_color", "cloth", "debris", "noitem_player" };
    private static readonly Dictionary<string, object?> UnknownManufacturer = new() { ["Name"] = "Unknown Manufacturer", ["Code"] = "UNKN", ["UUID"] = "00000000-0000-0000-0000-000000000000" };
    private static readonly Dictionary<string,string> ManufacturerAliases=new(StringComparer.OrdinalIgnoreCase){{"BEH","BEHR"},{"VNC","VNCL"},{"ASD","ASAD"}};
    private static readonly (string Needle, string Label)[] EventSourceRules = [("_luminalia", "Luminalia"), ("_iae", "IAE"), ("_invictus", "Invictus Launch Week"), ("_fleetweek_blue_gold", "Invictus Launch Week"), ("_bis", "Best In Show"), ("_showdown", "Best In Show"), ("_lovestruck", "Coramor"), ("stellafortuna", "Stella Fortuna"), ("alienweek", "Alien Week"), ("halloween", "Day of the Vara"), ("ghoulish", "Day of the Vara"), ("redfestival", "Red Festival"), ("lunarnewyear", "Red Festival"), ("_lunar_", "Red Festival"), ("_unity", "Foundation Festival"), ("_reward_faction", "Faction Reward"), ("_cfp", "Faction Reward"), ("_headhunters", "Faction Reward"), ("_contestedzone", "Contested Zone")];
}
