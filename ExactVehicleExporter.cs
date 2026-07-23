using System.Collections.Concurrent;
using System.Text.Json;
using System.Xml.Linq;

namespace Medi0cr3ExtractsV2;

internal static class ExactVehicleExporter
{
    public static async Task<int> ExportAsync(DataCoreCatalog catalog, LocalizationCatalog localization, string assetsRoot, string outputRoot, HardwareBudget hardware)
    {
        var records = catalog.OfType("EntityClassDefinition").Where(record => record.IsRoot).ToArray();
        var results = new ConcurrentBag<Dictionary<string, object?>>(); var done = 0;
        using var timer = new Timer(_ => Console.Write($"\r[Vehicles] {Volatile.Read(ref done):N0}/{records.Length:N0} entity definitions   "), null, 250, 500);
        await Parallel.ForEachAsync(records, hardware.Parallel(), async (record, token) =>
        {
            try { var value = await BuildAsync(catalog, localization, assetsRoot, record, token); if (value is not null) results.Add(value); }
            catch (JsonException) { } catch (InvalidDataException) { }
            finally { Interlocked.Increment(ref done); }
        });
        timer.Change(Timeout.Infinite, Timeout.Infinite); Console.WriteLine($"\r[Vehicles] {records.Length:N0}/{records.Length:N0} entity definitions");
        var vehicles = results.OrderBy(value => Convert.ToString(value["ClassName"]), StringComparer.OrdinalIgnoreCase).ToArray();
        await using (var stream = File.Create(Path.Combine(outputRoot, "ships.json"))) { await JsonSerializer.SerializeAsync(stream, vehicles, Options); await stream.WriteAsync("\n"u8.ToArray()); }
        var directory = Path.Combine(outputRoot, "ships"); if (Directory.Exists(directory)) Directory.Delete(directory, true); Directory.CreateDirectory(directory);
        await Parallel.ForEachAsync(vehicles, hardware.Parallel(), async (vehicle, token) =>
        {
            var name = Convert.ToString(vehicle["ClassName"])!.ToLowerInvariant(); await using var stream = File.Create(Path.Combine(directory, name + ".json")); await JsonSerializer.SerializeAsync(stream, vehicle, Options, token); await stream.WriteAsync("\n"u8.ToArray(), token);
        });
        return vehicles.Length;
    }

    private static async Task<Dictionary<string, object?>?> BuildAsync(DataCoreCatalog catalog, LocalizationCatalog localization, string assetsRoot, DataCoreRecord record, CancellationToken token)
    {
        var entity = await catalog.OpenValueAsync(record, token); var components = JsonQuery.Property(entity, "Components"); if (components is null) return null;
        var vehicleParams = JsonQuery.Property(components.Value, "VehicleComponentParams");
        if (vehicleParams is null) { var typed = JsonQuery.ObjectsOfType(components.Value, "VehicleComponentParams").FirstOrDefault(); if (typed.ValueKind != JsonValueKind.Undefined) vehicleParams = typed; }
        var attach = ItemClassifier.AttachDefinition(entity);
        var subtype = attach is null ? null : JsonQuery.Text(attach.Value, "SubType");
        var insurance = JsonQuery.ObjectsOfType(entity, "SEntityInsuranceProperties").FirstOrDefault();
        JsonElement? insuranceNode = insurance.ValueKind == JsonValueKind.Undefined ? null : insurance;
        var actorPhysics = JsonQuery.ObjectsOfType(entity, "SEntityActorPhysicsControllerParams").FirstOrDefault();
        var actorRecord = record.RelativePath.Replace('\\', '/').Contains("/actor/actors/", StringComparison.OrdinalIgnoreCase);
        var powerSuit = actorRecord && actorPhysics.ValueKind != JsonValueKind.Undefined && ((insuranceNode is not null && JsonQuery.DescendantProperty(insuranceNode.Value, "shipInsuranceParams") is not null) || JsonQuery.ClassPart(record.Name).Equals("PowerSuit", StringComparison.OrdinalIgnoreCase));
        var looksVehicle = record.RelativePath.Contains("/entities/spaceships/", StringComparison.OrdinalIgnoreCase) || record.RelativePath.Contains("/entities/groundvehicles/", StringComparison.OrdinalIgnoreCase) || powerSuit;
        if (!looksVehicle) return null;
        var fileParts = Path.GetFileNameWithoutExtension(record.RelativePath).Split('_', StringSplitOptions.RemoveEmptyEntries);
        if (fileParts.Any(part => part.Equals("dummy", StringComparison.OrdinalIgnoreCase) || part.Equals("featuretest", StringComparison.OrdinalIgnoreCase) || part.Equals("template", StringComparison.OrdinalIgnoreCase))) return null;
        var vehicleDefinition = vehicleParams is null ? null : JsonQuery.Text(vehicleParams.Value, "vehicleDefinition");
        var attachType = attach is null ? null : JsonQuery.Text(attach.Value, "Type");
        if (string.IsNullOrWhiteSpace(vehicleDefinition) && !string.Equals(attachType, "NOITEM_Vehicle", StringComparison.OrdinalIgnoreCase) && !powerSuit) return null;
        var displayParams = insuranceNode is null ? null : JsonQuery.DescendantProperty(insuranceNode.Value, "displayParams");
        var parameters = vehicleParams ?? attach ?? displayParams; if (parameters is null) return null;
        var className = JsonQuery.ClassPart(record.Name); var nameKey = JsonQuery.Text(parameters.Value, "vehicleName") ?? JsonQuery.Text(parameters.Value, "name") ?? (attach is null ? null : LocalizationText(attach.Value, "Name"));
        var descriptionKey = JsonQuery.Text(parameters.Value, "vehicleDescription") ?? (attach is null ? null : LocalizationText(attach.Value, "Description"));
        var careerKey = JsonQuery.Text(parameters.Value, "vehicleCareer") ?? JsonQuery.Text(parameters.Value, "career"); var roleKey = JsonQuery.Text(parameters.Value, "vehicleRole") ?? JsonQuery.Text(parameters.Value, "role");
        var dimensions = Dimensions(parameters.Value); var movement = JsonQuery.Text(parameters.Value, "movementClass");
        var ground = string.Equals(subtype, "Vehicle_GroundVehicle", StringComparison.OrdinalIgnoreCase) || string.Equals(movement, "ArcadeWheeled", StringComparison.OrdinalIgnoreCase) || (careerKey?.Contains("ground", StringComparison.OrdinalIgnoreCase) ?? false);
        var gravlev = JsonQuery.Boolean(parameters.Value, "isGravlevVehicle") ?? (JsonQuery.Number(parameters.Value, "isGravlevVehicle") > 0);
        var manufacturer = await ManufacturerAsync(catalog, localization, entity, insuranceNode, token);
        var description = localization.Translate(descriptionKey) ?? descriptionKey;
        var descriptionParts = ParseDescription(description);
        JsonElement? physics = powerSuit ? actorPhysics : null;
        var vehicleXml = LoadVehicleXml(assetsRoot, vehicleDefinition); var xmlMass = VehicleMass(vehicleXml); var parts = VehicleParts(vehicleXml); var health = VehicleHealth(vehicleXml);
        var derived = await new VehicleLoadoutBuilder(catalog, localization).BuildAsync(entity, token);
        var loadout = NormalizeLoadout(derived.Loadout, vehicleXml);
        var systems = VehicleLoadoutBuilder.BuildSystems(loadout);
        var normalizedClasses = LoadoutClassNames(loadout);
        var metricInstalled = derived.InstalledWithPorts.Where(item => normalizedClasses.Contains(item.ClassName)).Select(item => item.Entity).ToArray();
        var metrics = VehicleMetricsBuilder.Build(metricInstalled, xmlMass ?? FindMass(entity));
        var allMetrics = VehicleMetricsBuilder.Build(derived.Installed, xmlMass ?? FindMass(entity));
        if (metrics.GetValueOrDefault("Propulsion") is Dictionary<string, object?> propulsion && allMetrics.GetValueOrDefault("Propulsion") is Dictionary<string, object?> allPropulsion && allPropulsion.GetValueOrDefault("Thrusters") is object[] allThrusters)
        {
            var capacity = propulsion.GetValueOrDefault("ThrustCapacity") as Dictionary<string, object?> ?? new Dictionary<string, object?>();
            propulsion["Thrusters"] = allThrusters.OfType<Dictionary<string, object?>>().Select(row =>
            {
                var copy = new Dictionary<string, object?>(row); var type = Convert.ToString(copy.GetValueOrDefault("Type")) ?? ""; var key = type == "Maneuver" ? "Maneuvering" : type;
                var thrust = Convert.ToDouble(capacity.GetValueOrDefault(key) ?? 0d); copy["Capacity"] = Math.Round(thrust / 1_000_000d, 2); copy["G"] = Math.Round(thrust / Math.Max(1d, xmlMass ?? FindMass(entity)) / 9.80665d, 2); return (object)copy;
            }).ToArray();
        }
        var shipServices = await ShipServicesAsync(catalog, entity, token);
        var containerValues = new List<Dictionary<string, object?>>();
        if (await ContainerDataAsync(catalog, entity, true, token) is { } vehicleContainer) containerValues.Add(vehicleContainer);
        foreach (var installedItem in derived.InstalledWithPorts) if (await ContainerDataAsync(catalog, installedItem.Entity, false, token, installedItem.ClassName, installedItem.PortName) is { } installedContainer) containerValues.Add(installedContainer);
        var containers = containerValues.ToArray();
        var cargoGrids = containers.Where(value => Convert.ToBoolean(value.GetValueOrDefault("IsCargoGrid") ?? false)).Select(CleanContainer).Cast<object>().ToArray();
        var inventoryContainers = containers.Where(value => !Convert.ToBoolean(value.GetValueOrDefault("IsCargoGrid") ?? false) && !Convert.ToString(value.GetValueOrDefault("Class"))!.Contains("TempItemCarryingCapacity", StringComparison.OrdinalIgnoreCase)).Select(CleanContainer).Cast<object>().ToArray();
        var output = Compact(new()
        {
            ["UUID"] = record.Id, ["ClassName"] = className, ["Name"] = (localization.Translate(nameKey) ?? nameKey ?? className).Trim(), ["NameKey"] = Key(nameKey),
            ["Description"] = description, ["DescriptionKey"] = Key(descriptionKey), ["DescriptionData"] = descriptionParts.Data, ["DescriptionText"] = descriptionParts.Text,
            ["Career"] = localization.Translate(careerKey) ?? careerKey ?? JsonQuery.DescendantProperty(insuranceNode ?? entity, "career")?.ToString(), ["CareerKey"] = Key(careerKey),
            ["Role"] = localization.Translate(roleKey) ?? roleKey ?? JsonQuery.DescendantProperty(insuranceNode ?? entity, "role")?.ToString(), ["RoleKey"] = Key(roleKey), ["Manufacturer"] = manufacturer,
            ["Size"] = attach is null ? 0 : JsonQuery.Number(attach.Value, "Size") ?? 0, ["Length"] = dimensions[0], ["Width"] = dimensions[1], ["Height"] = dimensions[2], ["Crew"] = Convert.ToInt32(JsonQuery.Number(parameters.Value, "crewSize") ?? 1),
            ["Insurance"] = Insurance(entity), ["IsVehicle"] = ground || gravlev, ["IsGravlev"] = gravlev, ["IsSpaceship"] = !(ground || gravlev), ["IsPowerSuit"] = physics is not null,
            ["PenetrationMultiplier"] = new Dictionary<string, object?> { ["Fuse"] = JsonQuery.Number(parameters.Value, "fusePenetrationDamageMultiplier"), ["Components"] = JsonQuery.Number(parameters.Value, "componentPenetrationDamageMultiplier") },
            ["PortTags"] = StringList(JsonQuery.DescendantProperty(entity, "portTags")), ["Parts"] = parts, ["Mass"] = xmlMass ?? FindMass(entity), ["MassLoadout"] = 0d, ["MassTotal"] = xmlMass ?? FindMass(entity),
            ["Seats"] = CountText(entity, "Seat"), ["Loadout"] = loadout, ["CargoGrids"] = cargoGrids, ["InventoryContainers"] = inventoryContainers, ["Systems"] = systems,
            ["Seating"] = new Dictionary<string, object?> { ["CrewStations"] = CountText(entity, "Seat"), ["Seats"] = Array.Empty<object>() },
            ["Emission"] = new Dictionary<string, object?> { ["EmShields"] = 0d, ["EmQuantum"] = 0d, ["EmGroupsShields"] = new Dictionary<string, object?>(), ["EmGroupsQuantum"] = new Dictionary<string, object?>(), ["EmSegmentGroupsShields"] = new Dictionary<string, object?>(), ["EmSegmentGroupsQuantum"] = new Dictionary<string, object?>(), ["EmPerSegment"] = 0d },
            ["Cooling"] = new Dictionary<string, object?> { ["GenerationSegments"] = 0d, ["UsedSegmentsShields"] = 0d, ["UsedSegmentsShieldsGrouped"] = new Dictionary<string, object?> { ["PowerPlant"] = 0d }, ["UsedSegmentsShieldsPct"] = 0d, ["UsedSegmentsQuantum"] = 0d, ["UsedSegmentsQuantumGrouped"] = new Dictionary<string, object?> { ["PowerPlant"] = 0d }, ["UsedSegmentsQuantumPct"] = 0d },
            ["Power"] = new Dictionary<string, object?> { ["UsedSegmentsShields"] = 0d, ["UsedSegmentsQuantum"] = 0d, ["UsedSegmentsGrouped"] = new Dictionary<string, object?>(), ["MaxSegments"] = new Dictionary<string, object?>() },
            ["PowerPools"] = PowerPools(entity), ["ShieldsTotal"] = Array.Empty<object>(), ["ShieldHp"] = 0d,
            ["Distortion"] = new Dictionary<string, object?> { ["Pool"] = 0d }, ["Ammo"] = Array.Empty<object>(), ["SuitStorage"] = Array.Empty<object>(),
            ["Cargo"] = cargoGrids.OfType<Dictionary<string, object?>>().Sum(value => Convert.ToDouble(value.GetValueOrDefault("SCU") ?? 0d)), ["CargoSizeLimits"] = Array.Empty<object>(),
            ["Propulsion"] = new Dictionary<string, object?> { ["FuelCapacity"] = 0d, ["FuelIntakeRate"] = 0d, ["FuelUsage"] = new Dictionary<string, object?> { ["Main"] = 0d, ["Retro"] = 0d, ["Vtol"] = 0d, ["Maneuvering"] = 0d }, ["ThrustCapacity"] = new Dictionary<string, object?> { ["Main"] = 0d, ["Retro"] = 0d, ["Vtol"] = 0d, ["Maneuvering"] = 0d } },
            ["QuantumTravel"] = Array.Empty<object>(), ["Health"] = health, ["DamageBeforeDestruction"] = VehicleDestructionParts(vehicleXml), ["DamageBeforeDetach"] = VehicleDetachParts(vehicleXml),
            ["WeaponStorage"] = new Dictionary<string, object?> { ["Lockers"] = 0, ["SlotsTotal"] = 0, ["SlotsRifle"] = 0, ["SlotsPistol"] = 0, ["ByLocker"] = Array.Empty<object>() }, ["ShipServices"] = shipServices
        });
        var stowage = inventoryContainers.OfType<Dictionary<string, object?>>().Where(value => Convert.ToBoolean(value.GetValueOrDefault("IsClosedContainer") ?? false)).Sum(value => Convert.ToDouble(value.GetValueOrDefault("SCU") ?? 0d)); if (stowage > 0) output["Stowage"] = stowage;
        foreach (var (key, value) in metrics) if (value is not null) output[key] = value;
        if (output.GetValueOrDefault("Armor") is Dictionary<string, object?> armorOutput && SystemPorts(systems, "Armors").OfType<Dictionary<string, object?>>().FirstOrDefault()?.GetValueOrDefault("UUID") is { } armorUuid) armorOutput["UUID"] = armorUuid;
        var oreCapacity = metricInstalled.Sum(ResourceContainerCapacity); if (oreCapacity > 0) output["OreCapacity"] = oreCapacity;
        if ((ground || gravlev) && GroundDriveCharacteristics(vehicleXml) is { } drive) output["DriveCharacteristics"] = drive;
        AddOptionalVehicleData(output, entity, vehicleXml, metricInstalled, systems);
        if (await EngineeringBoostAsync(catalog, entity, token) is { } engineeringBoost) output["EngineeringBoost"] = engineeringBoost;
        output["Seating"] = AnalyzeSeating(loadout, SocpakSeatingReader.ReadBeds(assetsRoot, entity));
        output["Seats"] = ((Dictionary<string, object?>)output["Seating"]!).GetValueOrDefault("CrewStations") ?? 0;
        if (BuildWeaponry(loadout) is { } weaponry) output["Weaponry"] = weaponry;
        RemoveLoadoutAnalysisFields(loadout);
        var storage = AnalyzeStorage(loadout); output["WeaponStorage"] = storage.Weapon; output["SuitStorage"] = Convert.ToInt32(storage.Suit.GetValueOrDefault("Lockers") ?? 0) > 0 ? storage.Suit : Array.Empty<object>();
        if (BuildRelayNetwork(entity, loadout) is { } relayNetwork) output["RelayNetwork"] = relayNetwork;
        var analyzedManned = AnalyzeTurrets(loadout, "MannedTurret"); if (analyzedManned.Length > 0) output["MannedTurrets"] = analyzedManned;
        var analyzedRemote = AnalyzeTurrets(loadout, "RemoteTurret"); if (analyzedRemote.Length > 0) output["RemoteTurrets"] = analyzedRemote;
        var analyzedPdc = AnalyzeTurrets(loadout, "PdcTurret"); if (analyzedPdc.Length > 0) output["PdcTurrets"] = analyzedPdc;
        ((Dictionary<string, object?>)systems["Coolers"]!)["Summary"] = output["Cooling"];
        var powerSummary = new Dictionary<string, object?>((Dictionary<string, object?>)output["Power"]!);
        powerSummary["PowerPools"] = output["PowerPools"];
        ((Dictionary<string, object?>)systems["PowerPlants"]!)["Summary"] = powerSummary;
        ((Dictionary<string, object?>)systems["Thrusters"]!)["Summary"] = output["Propulsion"];
        ((Dictionary<string, object?>)systems["Shields"]!)["Summary"] = output["ShieldsTotal"];
        ((Dictionary<string, object?>)systems["QuantumDrives"]!)["Summary"] = output["QuantumTravel"];
        ((Dictionary<string, object?>)systems["FlightControllers"]!)["Summary"] = output.GetValueOrDefault("FlightCharacteristics");
        ((Dictionary<string, object?>)systems["FuelIntakes"]!)["Summary"] = new Dictionary<string, object?> { ["FuelPushRate"] = ((Dictionary<string, object?>)output["Propulsion"]!).GetValueOrDefault("FuelIntakeRate") };
        ((Dictionary<string, object?>)systems["HydrogenFuelTanks"]!)["Summary"] = new Dictionary<string, object?> { ["Capacity"] = ((Dictionary<string, object?>)output["Propulsion"]!).GetValueOrDefault("FuelCapacity") };
        ((Dictionary<string, object?>)systems["QuantumFuelTanks"]!)["Summary"] = new Dictionary<string, object?> { ["Capacity"] = output.GetValueOrDefault("QuantumFuelCapacity") };
        ((Dictionary<string, object?>)systems["MissileRacks"]!)["Summary"] = output.GetValueOrDefault("Ammo");
        ((Dictionary<string, object?>)systems["Missiles"]!)["Summary"] = output.GetValueOrDefault("Ammo");
        ((Dictionary<string, object?>)systems["Weapons"]!)["Summary"] = output.GetValueOrDefault("Weaponry");
        if (powerSuit && physics is not null)
        {
            output["IsSpaceship"] = false; output["IsVehicle"] = true;
            output["Physics"] = ActorPhysics(physics.Value);
            if (await StanceSpeedAsync(catalog, entity, token) is { } stance) output["StanceSpeed"] = stance;
        }
        VehicleSchemaCompleter.Apply(output);
        return output;
    }

    private static async Task<Dictionary<string, object?>?> ContainerDataAsync(DataCoreCatalog catalog, JsonElement item, bool isVehicle, CancellationToken token, string? itemClass = null, string? portName = null)
    {
        var component = JsonQuery.ObjectsOfType(item, "SCItemInventoryContainerComponentParams").FirstOrDefault();
        if (component.ValueKind == JsonValueKind.Undefined) return null;
        var container = JsonQuery.Property(component, "inventoryContainer") ?? component; string? resolvedId = null; string? resolvedName = null;
        var containerReference = JsonQuery.Text(component, "containerParams");
        if (!string.IsNullOrWhiteSpace(containerReference) && catalog.TryByPath(containerReference, out var containerRecord)) { container = await catalog.OpenValueAsync(containerRecord, token); resolvedId = containerRecord.Id; resolvedName = JsonQuery.ClassPart(containerRecord.Name); }
        var dimensions = JsonQuery.DescendantProperty(container, "interiorDimensions");
        var x = dimensions is null ? 0 : JsonQuery.Number(dimensions.Value, "x") ?? 0; var y = dimensions is null ? 0 : JsonQuery.Number(dimensions.Value, "y") ?? 0; var z = dimensions is null ? 0 : JsonQuery.Number(dimensions.Value, "z") ?? 0;
        var standard = JsonQuery.DescendantProperty(container, "standardCargoUnits"); var centi = JsonQuery.DescendantProperty(container, "centiSCU"); var micro = JsonQuery.DescendantProperty(container, "microSCU");
        var capacity = standard is { ValueKind: JsonValueKind.Number } ? standard.Value.GetDouble() : centi is { ValueKind: JsonValueKind.Number } ? centi.Value.GetDouble() : micro is { ValueKind: JsonValueKind.Number } ? micro.Value.GetDouble() : x * y * z / 1.953125;
        var capacityName = standard is not null ? "SCU" : centi is not null ? "cSCU" : micro is not null ? "µSCU" : "SCU";
        var attach = ItemClassifier.AttachDefinition(item); var type = attach is null ? null : JsonQuery.Text(attach.Value, "Type");
        var open = JsonQuery.ObjectsOfType(container, "InventoryOpenContainerType").FirstOrDefault(); var closed = JsonQuery.ObjectsOfType(container, "InventoryClosedContainerType").FirstOrDefault();
        if (x <= 0 && y <= 0 && z <= 0 && capacity <= 0 && open.ValueKind == JsonValueKind.Undefined && closed.ValueKind == JsonValueKind.Undefined) return null;
        var name = JsonQuery.Text(item, "_RecordName_");
        static Dictionary<string, object?>? Vector(JsonElement node, string property) { var value = JsonQuery.DescendantProperty(node, property); return value is null ? null : new() { ["X"] = JsonQuery.Number(value.Value, "x"), ["Y"] = JsonQuery.Number(value.Value, "y"), ["Z"] = JsonQuery.Number(value.Value, "z") }; }
        return new() { ["UUID"] = resolvedId ?? JsonQuery.Text(item, "_RecordId_") ?? JsonQuery.Text(container, "_RecordId_") ?? "00000000-0000-0000-0000-000000000000", ["Class"] = resolvedName ?? (name is null ? null : JsonQuery.ClassPart(name)), ["SCU"] = x > 0 && y > 0 && z > 0 ? x * y * z / 1.953125 : capacity, ["Capacity"] = capacity, ["CapacityName"] = capacityName, ["X"] = x, ["Y"] = y, ["Z"] = z, ["MinSize"] = open.ValueKind == JsonValueKind.Undefined ? null : Vector(open, "minPermittedItemSize"), ["MaxSize"] = open.ValueKind == JsonValueKind.Undefined ? null : Vector(open, "maxPermittedItemSize"), ["IsOpenContainer"] = open.ValueKind != JsonValueKind.Undefined, ["IsExternalContainer"] = open.ValueKind != JsonValueKind.Undefined && (JsonQuery.Boolean(open, "isExternalContainer") ?? false), ["IsClosedContainer"] = closed.ValueKind != JsonValueKind.Undefined, ["IsCargoGrid"] = string.Equals(type, "CargoGrid", StringComparison.OrdinalIgnoreCase), ["Source"] = isVehicle ? "vehicle" : "loadout", ["ItemClass"] = itemClass, ["PortName"] = portName };
    }
    private static async Task<Dictionary<string,object?>?> ShipServicesAsync(DataCoreCatalog catalog, JsonElement entity, CancellationToken token)
    {
        var component=JsonQuery.ObjectsOfType(entity,"ShipServicesProviderParams").FirstOrDefault();if(component.ValueKind==JsonValueKind.Undefined)return null;object[] services=[];var reference=JsonQuery.Text(component,"servicesClass");
        if(!string.IsNullOrWhiteSpace(reference)&&catalog.TryByPath(reference,out var record)){var value=await catalog.OpenValueAsync(record,token);var service=JsonQuery.Property(value,"service");if(service is {ValueKind:JsonValueKind.Array})services=service.Value.EnumerateArray().Select(node=>{var raw=JsonQuery.Text(node,"_Type_")??"";var name=raw switch{"RepairShipServiceDef" or "RepairService"=>"Repair","RestockShipServiceDef" or "RestockService"=>"Restock","RefuelShipServiceDefQuantum" or "QuantumRefuelService"=>"RefuelQuantum","RefuelShipServiceDefHydrogen" or "HydrogenRefuelService"=>"RefuelHydrogen",_=>raw};return(object)new Dictionary<string,object?>{{"Name",name},{"DelayTime",JsonQuery.Number(node,"serviceDelayTime")??0d},{"CommodityToHitPoints",JsonQuery.Number(node,"commodityToHitPoints")},{"CommodityToDegradationLifetime",JsonQuery.Number(node,"commodityToDegradationLifetime")},{"InstantRefuel",JsonQuery.Boolean(node,"instantRefuel")},{"RefuelUnitPerSecond",JsonQuery.Number(node,"refuelUnitPerSecond")}};}).ToArray();}
        return new(){{"RepairAvailable",JsonQuery.Boolean(component,"repairAvailable")??false},{"UseZoneServicing",JsonQuery.Boolean(component,"useZoneServicing")??false},{"AllowHostile",JsonQuery.Boolean(component,"allowHostile")??false},{"RequireBeingLanded",JsonQuery.Boolean(component,"usingRequireBeingLanded")??false},{"Services",services}};
    }
    private static async Task<Dictionary<string, object?>?> EngineeringBoostAsync(DataCoreCatalog catalog, JsonElement entity, CancellationToken token)
    {
        JsonElement? reference = null;
        foreach (var port in JsonQuery.ObjectsOfType(entity, "SItemPortDef"))
        {
            if (!string.Equals(JsonQuery.Text(port, "Name"), "engineeringBuff", StringComparison.Ordinal)) continue;
            var defaultItem = JsonQuery.Property(port, "defaultItem"); reference = defaultItem is null ? null : JsonQuery.Property(defaultItem.Value, "entityClass"); break;
        }
        var id = Reference(reference); if (string.IsNullOrWhiteSpace(id)) return null; DataCoreRecord? record = null;
        if (Guid.TryParse(id, out _)) catalog.TryById(id, out record!); else catalog.TryByPath(id, out record!); if (record is null) return null;
        var item = await catalog.OpenValueAsync(record, token); var regen = JsonQuery.DescendantProperty(item, "regenModifier"); if (regen is null) return null;
        var power = JsonQuery.Number(regen.Value, "powerRatioMultiplier") ?? 1; var ammo = JsonQuery.Number(regen.Value, "maxAmmoLoadMultiplier") ?? 1; var rate = JsonQuery.Number(regen.Value, "maxRegenPerSecMultiplier") ?? 1;
        if (power == 1 && ammo == 1 && rate == 1) return null;
        return new() { ["UUID"] = record.Id, ["PowerRatio"] = power, ["MaxAmmoLoad"] = ammo, ["MaxRegenPerSec"] = rate };
    }
    private static Dictionary<string, object?> CleanContainer(Dictionary<string, object?> source) => source.Where(pair => pair.Key != "IsCargoGrid" && pair.Value is not null).ToDictionary(pair => pair.Key, pair => pair.Value);
    private static HashSet<string> LoadoutClassNames(IEnumerable<object> entries)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Visit(IEnumerable<object> values)
        {
            foreach (var entry in values.OfType<Dictionary<string, object?>>())
            {
                var className = Convert.ToString(entry.GetValueOrDefault("ClassName")); if (!string.IsNullOrWhiteSpace(className)) result.Add(className);
                if (entry.GetValueOrDefault("Loadout") is object[] children) Visit(children);
            }
        }
        Visit(entries); return result;
    }
    private static object[] NormalizeLoadout(object[] loadout, XDocument? document)
    {
        if (document is null) return loadout;
        var portParts = document.Descendants("Part").Where(part => string.Equals(part.Attribute("class")?.Value, "ItemPort", StringComparison.OrdinalIgnoreCase) && part.Element("ItemPort") is not null).ToArray();
        var existing = loadout.OfType<Dictionary<string, object?>>().GroupBy(entry => Convert.ToString(entry.GetValueOrDefault("HardpointName")) ?? "", StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        var ordered = new List<object>();
        foreach (var part in portParts)
        {
            var name = part.Attribute("name")?.Value ?? ""; var port = part.Element("ItemPort")!;
            var types = port.Element("Types")?.Elements("Type").Select(type => { var major = type.Attribute("type")?.Value ?? ""; var subs = (type.Attribute("subtypes")?.Value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries); var row = new Dictionary<string, object?> { ["Type"] = major }; if (subs.Length > 0) row["SubTypes"] = subs; return row; }).Where(value => !string.IsNullOrWhiteSpace(Convert.ToString(value["Type"]))).Cast<object>().ToArray() ?? [];
            var suppressedPort = types.OfType<Dictionary<string, object?>>().Any(value => { var type = Convert.ToString(value.GetValueOrDefault("Type")) ?? ""; return type.Contains("Thruster", StringComparison.OrdinalIgnoreCase) || type.Equals("SeatAccess", StringComparison.OrdinalIgnoreCase); });
            var entry = existing.TryGetValue(name, out var installed) && !suppressedPort ? installed : new Dictionary<string, object?> { ["HardpointName"] = name };
            existing.Remove(name);
            var flags = (port.Attribute("flags")?.Value ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries); var editable = flags.Any(value => value.Equals("editable", StringComparison.OrdinalIgnoreCase)) && !flags.Any(value => value.Equals("uneditable", StringComparison.OrdinalIgnoreCase));
            entry["Editable"] = editable; entry["EditableChildren"] = false;
            if (types.Length > 0 || !entry.ContainsKey("CompatibleTypes")) entry["CompatibleTypes"] = types;
            if (int.TryParse(port.Attribute("minSize")?.Value, out var min)) entry["MinSize"] = min; else entry["MinSize"] = 0;
            if (int.TryParse(port.Attribute("maxSize")?.Value, out var max)) entry["MaxSize"] = max; else entry["MaxSize"] = 0;
            var required = (port.Attribute("requiredPortTags")?.Value ?? port.Attribute("requiredTags")?.Value ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(value => value.TrimStart('$')).Cast<object>().ToArray(); if (required.Length > 0) entry["RequiredTags"] = required; else entry.Remove("RequiredTags");
            var tags = (port.Attribute("portTags")?.Value ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Cast<object>().ToArray(); if (tags.Length > 0) entry["PortTags"] = tags; else entry.Remove("PortTags");
            ordered.Add(entry);
        }
        ordered.AddRange(loadout.OfType<Dictionary<string, object?>>().Where(entry => existing.ContainsKey(Convert.ToString(entry.GetValueOrDefault("HardpointName")) ?? "")));
        void Reindex(IEnumerable<object> entries, string? parent, string? root, string[] path)
        {
            var index = 0;
            foreach (var entry in entries.OfType<Dictionary<string, object?>>())
            {
                var id = parent is null ? $"loadout.{index}" : $"{parent}.loadout.{index}"; var rootId = root ?? id; var name = Convert.ToString(entry.GetValueOrDefault("HardpointName")) ?? "";
                entry["PortId"] = id; if (parent is null) entry.Remove("ParentPortId"); else entry["ParentPortId"] = parent; entry["RootPortId"] = rootId; entry["Path"] = path.Append(name).ToArray(); entry.Remove("SubType");
                if (entry.GetValueOrDefault("Loadout") is object[] children)
                {
                    Reindex(children, id, rootId, path.Append(name).ToArray());
                    entry["EditableChildren"] = children.OfType<Dictionary<string, object?>>().Any(child => Convert.ToBoolean(child.GetValueOrDefault("Editable") ?? false));
                }
                else entry["EditableChildren"] = Convert.ToBoolean(entry.GetValueOrDefault("Editable") ?? false);
                index++;
            }
        }
        Reindex(ordered, null, null, []);
        return ordered.ToArray();
    }
    private static object[] AnalyzeTurrets(object[] loadout, string subtype)
    {
        IEnumerable<Dictionary<string, object?>> Flatten(IEnumerable<object> entries) { foreach (var entry in entries.OfType<Dictionary<string, object?>>()) { yield return entry; if (entry.GetValueOrDefault("Loadout") is object[] children) foreach (var child in Flatten(children)) yield return child; } }
        var result = new List<object>();
        foreach (var turret in Flatten(loadout).Where(value => { var combined=Convert.ToString(value.GetValueOrDefault("Type"))??"";var sub=combined.Contains('.')?combined.Split('.',2)[1]:Convert.ToString(value.GetValueOrDefault("SubType"))??"";var identity=$"{value.GetValueOrDefault("HardpointName")} {value.GetValueOrDefault("ClassName")}";return string.Equals(sub,subtype,StringComparison.OrdinalIgnoreCase)||(subtype=="PdcTurret"&&(sub.Contains("PDC",StringComparison.OrdinalIgnoreCase)||identity.Contains("pdc",StringComparison.OrdinalIgnoreCase)))||(subtype=="RemoteTurret"&&identity.Contains("remote",StringComparison.OrdinalIgnoreCase));}))
        {
            var children = turret.GetValueOrDefault("Loadout") as object[] ?? []; var mounts = children.OfType<Dictionary<string, object?>>().ToArray(); var weapons = Flatten(children).Where(value => MajorType(value).Equals("WeaponGun", StringComparison.OrdinalIgnoreCase)).ToArray();
            object[] Values(string key) => mounts.Select(value => value.GetValueOrDefault(key)).Where(value => value is not null).Distinct().ToArray()!;
            var weaponRows = weapons.Select(value => (object)new Dictionary<string, object?> { ["UUID"] = value.GetValueOrDefault("UUID"), ["ClassName"] = value.GetValueOrDefault("ClassName"), ["Name"] = value.GetValueOrDefault("Name"), ["Dps"] = value.GetValueOrDefault("DpsTotal") ?? 0d, ["SustainedDps"] = value.GetValueOrDefault("SustainedDpsTotal") ?? 0d, ["Alpha"] = value.GetValueOrDefault("AlphaTotal") ?? 0d, ["IsPilotSlaveable"] = value.GetValueOrDefault("IsPilotSlaveable") ?? false }).ToArray();
            result.Add(new Dictionary<string, object?> { ["PartName"] = turret.GetValueOrDefault("HardpointName"), ["HardpointName"] = turret.GetValueOrDefault("HardpointName"), ["DisplayName"] = turret.GetValueOrDefault("Name"), ["Size"] = turret.GetValueOrDefault("MaxSize") ?? 0, ["TurretClassName"] = turret.GetValueOrDefault("ClassName"), ["TurretType"] = $"TurretBase.{subtype}", ["MountCount"] = mounts.Length, ["Mounts"] = mounts.Cast<object>().ToArray(), ["WeaponSizes"] = Values("MaxSize"), ["PayloadSizes"] = Values("MaxSize"), ["PayloadTypes"] = Values("Type"), ["Gimballed"] = subtype == "RemoteTurret", ["Turret"] = true, ["Fixed"] = Array.Empty<object>(), ["DpsTotal"] = 0d, ["SustainedDpsTotal"] = 0d, ["AlphaTotal"] = 0d, ["Weapons"] = weaponRows, ["IsPilotSlaveable"] = subtype == "RemoteTurret" });
        }
        return result.ToArray();
    }
    private static Dictionary<string, object?> AnalyzeSeating(object[] loadout, object[] socpakBeds)
    {
        IEnumerable<Dictionary<string, object?>> Flatten(IEnumerable<object> entries) { foreach (var entry in entries.OfType<Dictionary<string, object?>>()) { yield return entry; if (entry.GetValueOrDefault("Loadout") is object[] children) foreach (var child in Flatten(children)) yield return child; } }
        var seats = new List<object>(); var beds = new List<object>(); var jump = 0; var escape = 0; var eject = 0;
        foreach (var item in Flatten(loadout))
        {
            var type = MajorType(item); var cls = Convert.ToString(item.GetValueOrDefault("ClassName")) ?? ""; var port = Convert.ToString(item.GetValueOrDefault("HardpointName")) ?? "";
            if (type.Equals("Usable", StringComparison.OrdinalIgnoreCase) && (cls.Contains("jump", StringComparison.OrdinalIgnoreCase) || cls.Contains("drop", StringComparison.OrdinalIgnoreCase) || cls.Contains("passenger", StringComparison.OrdinalIgnoreCase))) { jump++; continue; }
            if (type.Equals("Bed", StringComparison.OrdinalIgnoreCase) || cls.StartsWith("Bed_", StringComparison.OrdinalIgnoreCase) || cls.Contains("Med_Bed",StringComparison.OrdinalIgnoreCase) || cls.Contains("MedBed",StringComparison.OrdinalIgnoreCase)) { var medical = cls.Contains("medical", StringComparison.OrdinalIgnoreCase) || cls.Contains("med_bed", StringComparison.OrdinalIgnoreCase) || cls.Contains("medbed", StringComparison.OrdinalIgnoreCase); var tier = System.Text.RegularExpressions.Regex.Match(cls, "(?:_t|_tier_*)([123])(?:_|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase); var bed = new Dictionary<string, object?> { ["HardpointName"] = port, ["ClassName"] = cls, ["BedType"] = medical ? "Medical" : cls.Contains("bunk", StringComparison.OrdinalIgnoreCase) ? "Bunk" : "Single", ["IsMedical"] = medical }; if (medical) bed["MedicalTier"] = tier.Success ? "T" + tier.Groups[1].Value : "Unknown"; beds.Add(bed); continue; }
            if (!type.Equals("Seat", StringComparison.OrdinalIgnoreCase) && !type.Equals("TurretBase", StringComparison.OrdinalIgnoreCase)) continue;
            if (port.Contains("escape_pod", StringComparison.OrdinalIgnoreCase)) { escape++; continue; }
            var hasEjection = Convert.ToBoolean(item.GetValueOrDefault("HasEjection") ?? cls.Contains("eject", StringComparison.OrdinalIgnoreCase)); if (hasEjection) eject++;
            var seatEntry = new Dictionary<string, object?> { ["HardpointName"] = port.ToLowerInvariant(), ["ClassName"] = cls, ["Role"] = "Unknown" }; if (hasEjection) seatEntry["HasEjection"] = true; if (item.GetValueOrDefault("SeatType") is { } seatType) seatEntry["SeatType"] = seatType; seats.Add(seatEntry);
        }
        if (beds.Count == 0) beds.AddRange(socpakBeds);
        var medicalGroups = beds.OfType<Dictionary<string, object?>>().Where(value => Convert.ToBoolean(value["IsMedical"])).GroupBy(value => Convert.ToString(value["MedicalTier"]) ?? "Unknown").OrderBy(group=>group.Key).Select(group => (object)new Dictionary<string, object?> { ["Tier"] = group.Key, ["Count"] = group.Count() }).ToArray();
        var result = new Dictionary<string, object?> { ["CrewStations"] = seats.Count, ["Seats"] = seats.ToArray() };
        if (eject > 0) result["EjectionSeats"] = eject; if (escape > 0) result["EscapePods"] = escape; if (jump > 0) result["JumpSeats"] = jump;
        if (beds.Count > 0) { result["TotalBeds"] = beds.Count; result["Beds"] = beds.ToArray(); } if (medicalGroups.Length > 0) result["MedicalBeds"] = medicalGroups;
        return result;
    }
    private static string MajorType(Dictionary<string,object?> item)=>(Convert.ToString(item.GetValueOrDefault("Type"))??"").Split('.',2)[0];
    private static Dictionary<string, object?>? BuildWeaponry(IEnumerable<object> loadout)
    {
        var rows = new List<Dictionary<string, object?>>(); void Walk(IEnumerable<object> entries) { foreach (var entry in entries.OfType<Dictionary<string, object?>>()) { if (MajorType(entry).Equals("WeaponGun", StringComparison.OrdinalIgnoreCase)) rows.Add(entry); if (entry.GetValueOrDefault("Loadout") is object[] children) Walk(children); } } Walk(loadout); if (rows.Count == 0) return null;
        var weapons = rows.Select(value => (object)new Dictionary<string, object?> { ["UUID"] = value.GetValueOrDefault("UUID"), ["ClassName"] = value.GetValueOrDefault("ClassName"), ["Name"] = value.GetValueOrDefault("Name"), ["Dps"] = value.GetValueOrDefault("DpsTotal") ?? 0d, ["SustainedDps"] = value.GetValueOrDefault("SustainedDpsTotal") ?? 0d, ["Alpha"] = value.GetValueOrDefault("AlphaTotal") ?? 0d }).ToArray();
        var dps = Math.Round(rows.Sum(value => Convert.ToDouble(value.GetValueOrDefault("DpsTotal") ?? 0d)), 1); var sustained = Math.Round(rows.Sum(value => Convert.ToDouble(value.GetValueOrDefault("SustainedDpsTotal") ?? 0d)), 1); var alpha = Math.Round(rows.Sum(value => Convert.ToDouble(value.GetValueOrDefault("AlphaTotal") ?? 0d)), 1);
        return new() { ["FixedWeapons"] = new Dictionary<string, object?> { ["DpsTotal"] = dps, ["SustainedDpsTotal"] = sustained, ["AlphaTotal"] = alpha, ["Weapons"] = weapons }, ["PilotDps"] = dps, ["PilotAlpha"] = alpha, ["PilotSustainedDps"] = sustained };
    }
    private static void RemoveLoadoutAnalysisFields(IEnumerable<object> entries)
    {
        foreach (var entry in entries.OfType<Dictionary<string, object?>>())
        {
            foreach (var key in new[] { "SeatType", "HasEjection" }) entry.Remove(key);
            var type = Convert.ToString(entry.GetValueOrDefault("Type")) ?? "";
            if (type.StartsWith("Weapon", StringComparison.OrdinalIgnoreCase) || type.StartsWith("TractorBeam", StringComparison.OrdinalIgnoreCase) || type.StartsWith("TowingBeam", StringComparison.OrdinalIgnoreCase) || type.StartsWith("SalvageHead", StringComparison.OrdinalIgnoreCase))
                foreach (var key in new[] { "AlphaTotal", "DpsTotal", "SustainedDpsTotal", "IsPilotSlaveable" }) entry.Remove(key);
            if (entry.GetValueOrDefault("Loadout") is object[] children) RemoveLoadoutAnalysisFields(children);
        }
    }
    private static (Dictionary<string,object?> Weapon,Dictionary<string,object?> Suit) AnalyzeStorage(object[] loadout)
    {
        IEnumerable<Dictionary<string, object?>> Flatten(IEnumerable<object> entries) { foreach (var entry in entries.OfType<Dictionary<string, object?>>()) { yield return entry; if (entry.GetValueOrDefault("Loadout") is object[] children) foreach (var child in Flatten(children)) yield return child; } }
        var weaponRows=new List<object>();var suitRows=new List<object>();var weaponSlots=0;var rifle=0;var pistol=0;var suitSlots=0;
        foreach(var item in Flatten(loadout)){var cls=Convert.ToString(item.GetValueOrDefault("ClassName"))??"";var children=item.GetValueOrDefault("Loadout") as object[]??[];var types=children.OfType<Dictionary<string,object?>>().SelectMany(child=>child.GetValueOrDefault("CompatibleTypes") as object[]??[]).OfType<Dictionary<string,object?>>().Select(value=>Convert.ToString(value.GetValueOrDefault("Type"))??"").ToArray();var weapon=types.Count(type=>type.StartsWith("WeaponPersonal",StringComparison.OrdinalIgnoreCase));var suits=types.Count(type=>type.StartsWith("Char_Armor",StringComparison.OrdinalIgnoreCase)||type.StartsWith("Suit",StringComparison.OrdinalIgnoreCase));if(weapon>0||cls.Contains("weapon_locker",StringComparison.OrdinalIgnoreCase)||cls.Contains("weapon_rack",StringComparison.OrdinalIgnoreCase)){weaponSlots+=weapon;var max=Convert.ToDouble(item.GetValueOrDefault("MaxSize")??0);if(max<=2)pistol+=weapon;else rifle+=weapon;weaponRows.Add(new Dictionary<string,object?>{{"Name",item.GetValueOrDefault("Name")},{"ClassName",cls},{"Port",item.GetValueOrDefault("HardpointName")},{"SlotsTotal",weapon},{"SlotsRifle",max>2?weapon:0},{"SlotsPistol",max<=2?weapon:0}});}if(suits>0||cls.Contains("locker_suit",StringComparison.OrdinalIgnoreCase)||cls.Contains("suit_locker",StringComparison.OrdinalIgnoreCase)){suitSlots+=suits;suitRows.Add(new Dictionary<string,object?>{{"Name",item.GetValueOrDefault("Name")},{"ClassName",cls},{"Port",item.GetValueOrDefault("HardpointName")},{"SlotsTotal",suits}});}}
        return (new(){{"Lockers",weaponRows.Count},{"SlotsTotal",weaponSlots},{"SlotsRifle",rifle},{"SlotsPistol",pistol},{"ByLocker",weaponRows.ToArray()}},new(){{"Lockers",suitRows.Count},{"SlotsTotal",suitSlots},{"ByLocker",suitRows.ToArray()}});
    }
    private static Dictionary<string,object?>? BuildRelayNetwork(JsonElement entity, object[] loadout)
    {
        var raw=JsonQuery.ObjectsOfType(entity,"SInternalHardpointLink").Select(value=>(From:JsonQuery.Text(value,"port1"),To:JsonQuery.Text(value,"port2"))).Where(value=>!string.IsNullOrWhiteSpace(value.From)&&!string.IsNullOrWhiteSpace(value.To)).ToArray();if(raw.Length==0)return null;
        IEnumerable<Dictionary<string,object?>> Flatten(IEnumerable<object> entries){foreach(var entry in entries.OfType<Dictionary<string,object?>>()){yield return entry;if(entry.GetValueOrDefault("Loadout") is object[] children)foreach(var child in Flatten(children))yield return child;}}
        var byPort=Flatten(loadout).Where(value=>!string.IsNullOrWhiteSpace(Convert.ToString(value.GetValueOrDefault("HardpointName")))).GroupBy(value=>Convert.ToString(value["HardpointName"])!,StringComparer.OrdinalIgnoreCase).ToDictionary(group=>group.Key,group=>group.First(),StringComparer.OrdinalIgnoreCase);var relayNames=raw.SelectMany(value=>new[]{value.From!,value.To!}).Where(value=>value.StartsWith("hardpoint_relay",StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();var total=0;
        var relays=relayNames.Select(name=>{byPort.TryGetValue(name,out var entry);var cls=Convert.ToString(entry?.GetValueOrDefault("ClassName"));var match=System.Text.RegularExpressions.Regex.Match(cls??"","RELAY_(\\d+)slot",System.Text.RegularExpressions.RegexOptions.IgnoreCase);var fuses=match.Success?int.Parse(match.Groups[1].Value):0;total+=fuses;var connected=raw.Where(value=>string.Equals(value.From,name,StringComparison.OrdinalIgnoreCase)).Select(value=>{byPort.TryGetValue(value.To!,out var item);return(object)new Dictionary<string,object?>{{"HardpointName",value.To},{"ItemName",item?.GetValueOrDefault("Name")},{"ClassName",item?.GetValueOrDefault("ClassName")},{"Type",item?.GetValueOrDefault("Type")},{"UUID",item?.GetValueOrDefault("UUID")}};}).ToArray();return(object)new Dictionary<string,object?>{{"HardpointName",name},{"ClassName",cls},{"FuseSlots",fuses},{"Room",""},{"ConnectedHardpoints",connected}};}).ToArray();var links=raw.Select(value=>(object)new Dictionary<string,object?>{{"From",value.From},{"To",value.To}}).ToArray();return new(){{"Relays",relays},{"Links",links},{"TotalFuses",total}};
    }

    private static async Task<Dictionary<string, object?>> ManufacturerAsync(DataCoreCatalog catalog, LocalizationCatalog localization, JsonElement entity, JsonElement? insurance, CancellationToken token)
    {
        JsonElement? reference = null;
        foreach (var component in JsonQuery.ObjectsOfType(entity, "VehicleComponentParams")) { var candidate = JsonQuery.Property(component, "manufacturer"); if (candidate is { ValueKind: JsonValueKind.String } && !string.IsNullOrWhiteSpace(candidate.Value.GetString())) { reference = candidate; break; } }
        if (reference is null && ItemClassifier.AttachDefinition(entity) is { } attach) reference = JsonQuery.Property(attach, "Manufacturer");
        if (reference is null && insurance is not null) reference = JsonQuery.Property(insurance.Value, "manufacturer");
        var id = Reference(reference); DataCoreRecord? record = null;
        if (id is not null && Guid.TryParse(id, out _)) catalog.TryById(id, out record!); else if (id is not null) catalog.TryByPath(id, out record!); if (record is null) return []; id = record.Id;
        var value = await catalog.OpenValueAsync(record, token); var loc = JsonQuery.DescendantProperty(value, "Localization");
        return Compact(new() { ["UUID"] = id, ["Code"] = JsonQuery.DescendantProperty(value, "Code")?.ToString(), ["Name"] = loc is null ? null : localization.Translate(JsonQuery.Text(loc.Value, "Name")) });
    }
    private static Dictionary<string, object?> Insurance(JsonElement entity)
    {
        var ship = JsonQuery.DescendantProperty(entity, "shipInsuranceParams"); return new()
        {
            ["ExpeditedCost"] = ship is null ? 0 : JsonQuery.Number(ship.Value, "baseExpeditingFee") ?? 0, ["ExpeditedClaimTime"] = ship is null ? 0 : JsonQuery.Number(ship.Value, "mandatoryWaitTimeMinutes") ?? 0,
            ["StandardClaimTime"] = ship is null ? 0 : JsonQuery.Number(ship.Value, "baseWaitTimeMinutes") ?? 0, ["LoadoutCooldownMultiplier"] = 200
        };
    }
    private static XDocument? LoadVehicleXml(string assetsRoot, string? relative)
    {
        if (string.IsNullOrWhiteSpace(relative)) return null; var path = Path.Combine(assetsRoot, "Data", relative.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(path)) return null; try { return XDocument.Load(path, LoadOptions.None); } catch { return null; }
    }
    private static double? VehicleMass(XDocument? document)
    {
        var rootPart = document?.Root?.Element("Parts")?.Elements("Part").FirstOrDefault(); return double.TryParse(rootPart?.Attribute("mass")?.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) ? Math.Round(value) : null;
    }
    private static object[] VehicleParts(XDocument? document)
    {
        var roots = document?.Root?.Element("Parts")?.Elements("Part") ?? []; return roots.Select(BuildPart).Cast<object>().ToArray();
    }
    private static double VehicleHealth(XDocument? document) => document?.Descendants("Part").Sum(part => double.TryParse(part.Attribute("damageMax")?.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : 0) ?? 0;
    private static void AddOptionalVehicleData(Dictionary<string, object?> output, JsonElement entity, XDocument? vehicleXml, JsonElement[] installed, Dictionary<string, object?> systems)
    {
        var signature = JsonQuery.ObjectsOfType(entity, "SSCSignatureSystemParams").FirstOrDefault();
        var crossSection = signature.ValueKind == JsonValueKind.Undefined ? null : JsonQuery.DescendantProperty(signature, "crossSection");
        if (crossSection is not null) output["CrossSection"] = new Dictionary<string, object?> { ["X"] = JsonQuery.Number(crossSection.Value, "x"), ["Y"] = JsonQuery.Number(crossSection.Value, "y"), ["Z"] = JsonQuery.Number(crossSection.Value, "z") };
        int Count(string key) => systems.TryGetValue(key, out var bucket) && bucket is Dictionary<string, object?> map && map.GetValueOrDefault("Ports") is List<object> ports ? ports.Count : 0;
        var manned = SystemPorts(systems, "MannedTurrets"); var remote = SystemPorts(systems, "RemoteTurrets"); var pdc = SystemPorts(systems, "PdcTurrets");
        if (manned.Length > 0) output["MannedTurrets"] = manned; if (remote.Length > 0) output["RemoteTurrets"] = remote; if (pdc.Length > 0) output["PdcTurrets"] = pdc;
        var weaponCrew = Count("MannedTurrets") + Count("RemoteTurrets"); if (weaponCrew > 0) output["WeaponCrew"] = weaponCrew;
        foreach (var item in installed)
        {
            var shieldController = JsonQuery.ObjectsOfType(item, "SCItemShieldEmitterParams").FirstOrDefault(); if (shieldController.ValueKind != JsonValueKind.Undefined && !output.ContainsKey("ShieldController")) { var shield = ScalarObject(shieldController); foreach (var key in new[] { "_Type_", "ShieldMeshDeprecated", "ShieldEffectType" }) shield.Remove(key); output["ShieldController"] = shield; }
            var boost = JsonQuery.DescendantProperty(item, "engineeringBoost"); if (boost is not null && !output.ContainsKey("EngineeringBoost")) output["EngineeringBoost"] = ScalarObject(boost.Value);
        }
        var relay = JsonQuery.DescendantProperty(entity, "relayNetwork"); if (relay is not null) output["RelayNetwork"] = StructuredObject(relay.Value);
        var services = JsonQuery.DescendantProperty(entity, "shipServices"); if (services is not null) output["ShipServices"] = StructuredObject(services.Value);
    }
    private static object[] SystemPorts(Dictionary<string, object?> systems, string key) => systems.TryGetValue(key, out var bucket) && bucket is Dictionary<string, object?> map && map.GetValueOrDefault("Ports") is List<object> ports ? ports.ToArray() : [];
    private static object[] VehicleDestructionParts(XDocument? document) => (document?.Descendants("Part") ?? []).Select(part =>
    {
        var hp = ParseNumber(part.Attribute("damageMax"));
        var behavior = part.Element("DamageBehaviors")?.Elements().FirstOrDefault(value => string.Equals(value.Element("Group")?.Attribute("name")?.Value, "Destroy", StringComparison.OrdinalIgnoreCase));
        if (behavior is null || hp <= 0) return null;
        var ratio = ParseNumber(behavior.Attribute("damageRatioMin"), 1d);
        return (object?)new Dictionary<string, object?> { ["Name"] = part.Attribute("name")?.Value, ["HP"] = hp, ["DestructionDamage"] = hp * ratio };
    }).Where(value => value is not null).Cast<object>().ToArray();
    private static object[] VehicleDetachParts(XDocument? document) => (document?.Descendants("Part") ?? []).Select(part =>
    {
        var hp = ParseNumber(part.Attribute("damageMax")); var ratio = ParseNumber(part.Attribute("detachRatio"));
        if (hp <= 0 || ratio <= 0) return null;
        return (object?)new Dictionary<string, object?> { ["Name"] = part.Attribute("name")?.Value, ["HP"] = hp, ["DetachDamage"] = hp * ratio };
    }).Where(value => value is not null).Cast<object>().ToArray();
    private static double ParseNumber(XAttribute? attribute, double fallback = 0d) => double.TryParse(attribute?.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : fallback;
    private static Dictionary<string, object?> BuildPart(XElement part)
    {
        static double Number(XAttribute? value) => double.TryParse(value?.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number) ? number : 0;
        return new() { ["Name"] = part.Attribute("name")?.Value, ["DisplayName"] = part.Attribute("name")?.Value, ["DamageMax"] = Number(part.Attribute("damageMax")), ["Children"] = (part.Element("Parts")?.Elements("Part") ?? []).Select(BuildPart).Cast<object>().ToArray() };
    }
    private static double[] Dimensions(JsonElement parameters)
    {
        var box = JsonQuery.Property(parameters, "maxBoundingBoxSize"); double[] values = box is null ? [0, 0, 0] : [JsonQuery.Number(box.Value, "x") ?? 0, JsonQuery.Number(box.Value, "y") ?? 0, JsonQuery.Number(box.Value, "z") ?? 0];
        if (values.All(value => value == 0)) { var min = JsonQuery.Property(parameters, "inventoryOccupancyLocalBoundsMin"); var max = JsonQuery.Property(parameters, "inventoryOccupancyLocalBoundsMax"); if (min is not null && max is not null) values = [Math.Abs((JsonQuery.Number(max.Value, "x") ?? 0) - (JsonQuery.Number(min.Value, "x") ?? 0)), Math.Abs((JsonQuery.Number(max.Value, "y") ?? 0) - (JsonQuery.Number(min.Value, "y") ?? 0)), Math.Abs((JsonQuery.Number(max.Value, "z") ?? 0) - (JsonQuery.Number(min.Value, "z") ?? 0))]; }
        Array.Sort(values); Array.Reverse(values); return values;
    }
    private static (Dictionary<string, string>? Data, string? Text) ParseDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description)) return (null, description); var data = new Dictionary<string, string>(); var lines = description.Replace("\r", "").Split('\n'); var index = 0;
        for (; index < lines.Length; index++) { var line = lines[index]; var colon = line.IndexOf(':'); if (colon <= 0) break; data[line[..colon].Trim()] = line[(colon + 1)..].Trim(); }
        return (data.Count == 0 ? null : data, string.Join('\n', lines.Skip(index)).Trim());
    }
    private static Dictionary<string, object?> ScalarObject(JsonElement node) { var output = new Dictionary<string, object?>(); if (node.ValueKind != JsonValueKind.Object) return output; foreach (var property in node.EnumerateObject()) if (property.Value.ValueKind is JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False) output[Pascal(property.Name)] = JsonSerializer.Deserialize<object>(property.Value.GetRawText()); return output; }
    private static Dictionary<string, object?> StructuredObject(JsonElement node) { var output = new Dictionary<string, object?>(); if (node.ValueKind != JsonValueKind.Object) return output; foreach (var property in node.EnumerateObject()) { if (property.Name == "_Type_") continue; output[Pascal(property.Name)] = StructuredValue(property.Value); } return output; }
    private static object? StructuredValue(JsonElement value) => value.ValueKind switch { JsonValueKind.Object => StructuredObject(value), JsonValueKind.Array => value.EnumerateArray().Select(StructuredValue).ToArray(), JsonValueKind.String => value.GetString(), JsonValueKind.Number => value.TryGetInt64(out var integer) ? integer : value.GetDouble(), JsonValueKind.True => true, JsonValueKind.False => false, _ => null };
    private static int CountText(JsonElement node, string text) => node.GetRawText().Split(text, StringSplitOptions.None).Length - 1;
    private static double FindMass(JsonElement entity) => JsonQuery.DescendantProperty(entity, "mass") is { ValueKind: JsonValueKind.Number } mass ? mass.GetDouble() : 0;
    private static string[] StringList(JsonElement? node) => node is null ? [] : node.Value.ValueKind == JsonValueKind.Array ? node.Value.EnumerateArray().Select(value => value.ToString()).Where(value => value.Length > 0).ToArray() : node.Value.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    private static string? LocalizationText(JsonElement attach, string property) => JsonQuery.DescendantProperty(attach, "Localization") is { } loc ? JsonQuery.Text(loc, property) : null;
    private static string? Reference(JsonElement? node) { if (node is null) return null; if (node.Value.ValueKind == JsonValueKind.String) return node.Value.GetString(); return JsonQuery.Text(node.Value, "_RecordId_"); }
    private static string? Key(string? value) => value?.TrimStart('@');
    private static double ResourceContainerCapacity(JsonElement entity)
    {
        var attach = ItemClassifier.AttachDefinition(entity);
        if (attach is null || !string.Equals(JsonQuery.Text(attach.Value, "Type"), "Container", StringComparison.OrdinalIgnoreCase) || !string.Equals(JsonQuery.Text(attach.Value, "SubType"), "Cargo", StringComparison.OrdinalIgnoreCase)) return 0;
        var container = JsonQuery.ObjectsOfType(entity, "ResourceContainer").FirstOrDefault();
        if (container.ValueKind == JsonValueKind.Undefined) return 0;
        return JsonQuery.DescendantProperty(container, "standardCargoUnits") is { ValueKind: JsonValueKind.Number } value ? value.GetDouble() : 0;
    }
    private static Dictionary<string, object?>? GroundDriveCharacteristics(XDocument? document)
    {
        if (document is null) return null; var movement = document.Descendants("MovementParams").FirstOrDefault(); if (movement is null) return null;
        var physical = movement.Element("PhysicalWheeled"); var arcade = movement.Element("ArcadeWheeled"); var tracked = movement.Element("TrackWheeled"); if (physical is null && arcade is null && tracked is null) return null;
        var wheels = document.Descendants("SubPartWheel").ToArray(); var isTracked = tracked is not null || document.Descendants("Part").Any(value => (value.Attribute("class")?.Value ?? "").Contains("Tread", StringComparison.OrdinalIgnoreCase));
        var result = new Dictionary<string, object?> { ["Type"] = physical is not null ? "PhysicalWheeled" : arcade is not null ? "ArcadeWheeled" : "TrackWheeled", ["IsTracked"] = isTracked };
        if (wheels.Length > 0)
        {
            double Avg(string name) => wheels.Average(value => ParseNumber(value.Attribute(name))); int CountFlag(string name) => wheels.Count(value => ParseNumber(value.Attribute(name)) == 1); var driving = CountFlag("driving"); var steering = CountFlag("canSteer");
            var driveType = driving == 0 ? "Unknown" : driving == wheels.Length ? "AWD" : wheels.Where(value => ParseNumber(value.Attribute("driving")) == 1).All(value => ParseNumber(value.Attribute("canSteer")) == 1) ? "FWD" : wheels.Where(value => ParseNumber(value.Attribute("driving")) == 1).All(value => ParseNumber(value.Attribute("canSteer")) == 0) ? "RWD" : "4WD";
            var rim = Avg("rimRadius"); var friction = Avg("maxFriction"); var stiffness = Avg("stiffness");
            result["Wheels"] = new Dictionary<string, object?> { ["Count"] = wheels.Length, ["DrivingCount"] = driving, ["SteeringCount"] = steering, ["RimRadiusMeters"] = rim, ["DriveType"] = driveType, ["Friction"] = new Dictionary<string, object?> { ["MaxAverage"] = friction, ["MinAverage"] = Avg("minFriction") }, ["Suspension"] = new Dictionary<string, object?> { ["StiffnessAverage"] = stiffness, ["DampingAverage"] = Avg("damping"), ["LengthMeters"] = Avg("suspLength"), ["MaxExtensionMeters"] = Avg("lenMax") } };
            result["Agility"] = new Dictionary<string, object?> { ["HandlingScore"] = Math.Min((double)steering / wheels.Length, 1), ["GripScore"] = Math.Min(friction / 8, 1), ["AccelerationScore"] = driving > 0 ? Math.Min((double)driving / wheels.Length, 1) : Math.Min(Avg("torqueScale") / 3, 1), ["SuspensionCompliance"] = Math.Min(stiffness / 2_300_000, 1) };
            if (physical is not null)
            {
                var physics = physical.Element("PhysicsParams"); if (physics is not null) { var wheelMax = ParseNumber(physics.Attribute("wWheelsMax")) * rim; var gears = physics.Element("Gears"); var reverse = ParseNumber(gears?.Attribute("reverse")); var first = ParseNumber(gears?.Attribute("first")); var reverseSpeed = first > 0 ? wheelMax * reverse / (first + reverse) : 0; result["Speed"] = new Dictionary<string, object?> { ["ReverseSpeedMs"] = reverseSpeed, ["ReverseSpeedKph"] = reverseSpeed * 3.6, ["WheelMaxSpeedMs"] = wheelMax, ["WheelMaxSpeedKph"] = wheelMax * 3.6 }; var engine = physics.Element("Engine"); var forwardNames = new[] { "first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth" }; result["Engine"] = new Dictionary<string, object?> { ["BrakeTorque"] = ParseNumber(physics.Attribute("brakeTorque")), ["RPMMax"] = ParseNumber(engine?.Attribute("RPMmax")), ["RPMIdle"] = ParseNumber(engine?.Attribute("RPMidle")), ["TorqueScale"] = ParseNumber(engine?.Attribute("torqueScale")), ["Gears"] = new Dictionary<string, object?> { ["ForwardCount"] = forwardNames.Count(name => gears?.Attribute(name) is not null), ["ReverseRatio"] = reverse, ["FirstRatio"] = first } }; }
            }
        }
        var movementType = physical ?? arcade ?? tracked; var power = movementType?.Descendants("Power").FirstOrDefault(); if (power is not null) { var top = ParseNumber(power.Attribute("topSpeed")); var reverse = ParseNumber(power.Attribute("reverseSpeed")); result["Speed"] = new Dictionary<string, object?> { ["TopSpeedMs"] = top, ["TopSpeedKph"] = top * 3.6, ["ReverseSpeedMs"] = reverse, ["ReverseSpeedKph"] = reverse * 3.6 }; }
        if (tracked is not null) { var speed = ParseNumber(tracked.Attribute("maxSpeed")); result["Speed"] = new Dictionary<string, object?> { ["TrackMaxSpeedMs"] = speed, ["TrackMaxSpeedKph"] = speed * 3.6 }; }
        return result;
    }
    private static Dictionary<string, object?> ActorPhysics(JsonElement value)
    {
        double N(string name) => JsonQuery.Number(value, name) ?? 0;
        return new() { ["Mass"] = N("Mass"), ["Inertia"] = N("inertia"), ["InertiaAccel"] = N("inertiaAccel"), ["AirResistance"] = N("airResistance"), ["AirControl"] = N("airControl"), ["MaxVelGround"] = N("maxVelGround"), ["MinSlideAngle"] = N("minSlideAngle"), ["MaxClimbAngle"] = N("maxClimbAngle"), ["MinFallAngle"] = N("minFallAngle"), ["MinColSpeedForExternalForceEvent"] = N("minColSpeedForExternalForceEvent"), ["MinSpeedForChargeCollisionDamage"] = N("minSpeedForChargeCollisionDamage"), ["ChargeAttackDamage"] = N("chargeAttackDamage") };
    }
    private static async Task<Dictionary<string, object?>?> StanceSpeedAsync(DataCoreCatalog catalog, JsonElement entity, CancellationToken token)
    {
        var actor = JsonQuery.ObjectsOfType(entity, "SActorComponentParams").FirstOrDefault(); if (actor.ValueKind == JsonValueKind.Undefined) return null;
        var configRef = JsonQuery.Text(actor, "stancesDataRecord"); if (string.IsNullOrWhiteSpace(configRef) || !catalog.TryByPath(configRef, out var configRecord)) return null;
        var config = await catalog.OpenValueAsync(configRecord, token); var refs = JsonQuery.Property(config, "stanceSpeeds");
        var speedNode = refs?.ValueKind == JsonValueKind.Array ? refs.Value.EnumerateArray().FirstOrDefault(value => value.ValueKind == JsonValueKind.String) : default;
        var speedRef = speedNode.ValueKind == JsonValueKind.String ? speedNode.GetString() : null;
        if (string.IsNullOrWhiteSpace(speedRef) || !catalog.TryByPath(speedRef, out var speedRecord)) return null;
        var speedDoc = await catalog.OpenValueAsync(speedRecord, token); var speeds = JsonQuery.DescendantProperty(speedDoc, "speeds"); if (speeds is null) return null;
        double N(string name) => JsonQuery.Number(speeds.Value, name) ?? 0; var walk = N("defaultSpeed"); var sprint = N("sprintSpeed");
        return new() { ["WalkSpeedMs"] = walk, ["WalkSpeedKph"] = walk * 3.6, ["SprintSpeedMs"] = sprint, ["SprintSpeedKph"] = sprint * 3.6, ["Acceleration"] = N("defaultLinearAcceleration"), ["RotationSpeed"] = N("defaultRotationSpeed") };
    }
    private static Dictionary<string, object?> PowerPools(JsonElement entity)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        var pools = JsonQuery.DescendantProperty(entity, "resourceNetworkPowerPools");
        var values = pools is null ? null : JsonQuery.Property(pools.Value, "itemPools");
        if (values?.ValueKind != JsonValueKind.Array) return result;
        foreach (var pool in values.Value.EnumerateArray())
        {
            if (pool.ValueKind != JsonValueKind.Object) continue;
            var itemType = JsonQuery.Text(pool, "itemType"); if (string.IsNullOrWhiteSpace(itemType)) continue;
            var size = JsonQuery.Number(pool, "poolSize") ?? JsonQuery.Number(pool, "maxItemCount");
            result[itemType] = new Dictionary<string, object?> { ["ItemType"] = itemType, ["Size"] = size };
        }
        return result;
    }
    private static string Pascal(string value) => value.Length == 0 ? value : char.ToUpperInvariant(value[0]) + value[1..];
    private static Dictionary<string, object?> Compact(Dictionary<string, object?> value) { foreach (var key in value.Where(pair => pair.Value is null).Select(pair => pair.Key).ToArray()) value.Remove(key); return value; }
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
}
