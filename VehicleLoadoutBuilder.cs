using System.Text.Json;

namespace Medi0cr3ExtractsV2;

internal sealed record InstalledVehicleItem(JsonElement Entity, string ClassName, string PortName);
internal sealed class VehicleLoadoutBuilder(DataCoreCatalog catalog, LocalizationCatalog localization)
{
    private static readonly string[] SystemKeys = [
        "Shields", "QuantumDrives", "JumpDrives", "FlightControllers", "Thrusters",
        "QuantumFuelTanks", "HydrogenFuelTanks", "FuelIntakes", "Coolers", "PowerPlants",
        "Armors", "Weapons", "WeaponMounts", "MissileRacks", "Missiles", "MannedTurrets",
        "RemoteTurrets", "PdcTurrets", "Radars", "LifeSupport", "CounterMeasures", "Paints",
        "Mining", "Salvage", "TractorBeams", "Emps", "Qeds", "Modules", "DockedVehicles",
        "AiModules", "CargoGrids", "WeaponLockers"
    ];

    public async Task<(object[] Loadout, Dictionary<string, object?> Systems, JsonElement[] Installed, InstalledVehicleItem[] InstalledWithPorts)> BuildAsync(JsonElement entity, CancellationToken token)
    {
        installedEntities.Clear();
        installedMetadata.Clear();
        var entries = RootEntries(entity);
        var loadout = new List<object>();
        for (var i = 0; i < entries.Length; i++)
            loadout.Add(await BuildEntryAsync(entries[i], $"loadout.{i}", null, $"loadout.{i}", [], 0, token));

        var buckets = BuildSystems(loadout);
        return ([.. loadout], buckets, installedEntities.ToArray(), installedMetadata.ToArray());
    }

    public static Dictionary<string, object?> BuildSystems(IEnumerable<object> loadout)
    {
        var buckets = SystemKeys.ToDictionary(key => key, key => new Dictionary<string, object?>
        {
            ["Ports"] = new List<object>()
        }, StringComparer.Ordinal);
        foreach (var item in Flatten(loadout.OfType<Dictionary<string, object?>>()))
        {
            var combinedType = Convert.ToString(item.GetValueOrDefault("Type")) ?? ""; var typeParts = combinedType.Split('.', 2); var subType = typeParts.Length > 1 ? typeParts[1] : Convert.ToString(item.GetValueOrDefault("SubType"));
            var system = Classify(typeParts[0], subType, Convert.ToString(item.GetValueOrDefault("ClassName")));
            if (system is null) continue;
            var systemPort = new Dictionary<string, object?>
            {
                ["PortId"] = item.GetValueOrDefault("PortId"), ["HardpointName"] = item.GetValueOrDefault("HardpointName"),
                ["Type"] = typeParts[0],
                ["UUID"] = item.GetValueOrDefault("UUID"), ["ClassName"] = item.GetValueOrDefault("ClassName"),
                ["RootPortId"] = item.GetValueOrDefault("RootPortId"),
                ["Path"] = item.GetValueOrDefault("Path")
            };
            if (!string.IsNullOrWhiteSpace(subType) && !subType.Equals("UNDEFINED", StringComparison.OrdinalIgnoreCase)) systemPort["SubType"] = subType;
            if (item.GetValueOrDefault("ParentPortId") is { } parent) systemPort["ParentPortId"] = parent;
            ((List<object>)buckets[system]["Ports"]!).Add(systemPort);
        }
        return buckets.ToDictionary(pair => pair.Key, pair => (object?)pair.Value);
    }

    private async Task<Dictionary<string, object?>> BuildEntryAsync(JsonElement entry, string portId, string? parentId, string rootId, string[] parentPath, int depth, CancellationToken token)
    {
        var hardpoint = JsonQuery.Text(entry, "itemPortName") ?? "";
        var className = JsonQuery.Text(entry, "entityClassName");
        var reference = JsonQuery.Property(entry, "entityClassReference");
        if (string.IsNullOrWhiteSpace(className) && reference is { ValueKind: JsonValueKind.Object }) className = JsonQuery.Text(reference.Value, "_RecordName_") is { } n ? JsonQuery.ClassPart(n) : null;
        if (string.IsNullOrWhiteSpace(className) && reference is { ValueKind: JsonValueKind.String } && catalog.TryByPath(reference.Value.GetString()!, out var referencedRecord)) className = JsonQuery.ClassPart(referencedRecord.Name);
        var path = parentPath.Append(hardpoint).ToArray();
        var result = new Dictionary<string, object?>
        {
            ["HardpointName"] = hardpoint, ["ClassName"] = Empty(className), ["Editable"] = 0,
            ["EditableChildren"] = 0, ["CompatibleTypes"] = Array.Empty<object>(), ["MaxSize"] = 0,
            ["MinSize"] = 0, ["PortId"] = portId, ["ParentPortId"] = parentId, ["RootPortId"] = rootId, ["Path"] = path
        };

        JsonElement? installed = null;
        if (!string.IsNullOrWhiteSpace(className) && catalog.TryEntityClass(className, out var record))
        {
            installed = await catalog.OpenValueAsync(record, token);
            installedEntities.Add(installed.Value.Clone());
            installedMetadata.Add(new(installed.Value.Clone(), className, hardpoint));
            result["UUID"] = record.Id;
            var attach = ItemClassifier.AttachDefinition(installed.Value);
            if (attach is not null)
            {
                var type = JsonQuery.Text(attach.Value, "Type"); var subType = JsonQuery.Text(attach.Value, "SubType");
                result["Type"] = string.IsNullOrWhiteSpace(subType)||subType.Equals("UNKNOWN",StringComparison.OrdinalIgnoreCase)?Empty(type):$"{type}.{subType}"; result["SubType"] = Empty(subType);
                result["Grade"] = JsonQuery.Number(attach.Value, "Grade") ?? 1;
                var itemSize = JsonQuery.Number(attach.Value, "Size") ?? 0; result["MinSize"] = itemSize; result["MaxSize"] = itemSize;
                var required=(JsonQuery.Text(attach.Value, "RequiredTags") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Cast<object>().ToArray();if(required.Length>0)result["RequiredTags"]=required;
                var loc = JsonQuery.DescendantProperty(attach.Value, "Localization");
                var name = loc is null ? null : localization.Translate(JsonQuery.Text(loc.Value, "Name"));
                result["Name"] = name ?? "<= PLACEHOLDER =>";
                result["ManufacturerName"] = await ManufacturerNameAsync(installed.Value, token) ?? "Unknown Manufacturer";
            }
            var componentData = new Dictionary<string, object?>(); ItemComponentBuilder.AddSimpleComponents(componentData, installed.Value, (Convert.ToString(result.GetValueOrDefault("Type")) ?? "").Split('.', 2)[0]);
            if (componentData.GetValueOrDefault("Seat") is Dictionary<string, object?> seat) { if (seat.GetValueOrDefault("SeatType") is { } seatType) result["SeatType"] = seatType; if (Convert.ToBoolean(seat.GetValueOrDefault("HasEjection") ?? false)) result["HasEjection"] = true; }
            if(componentData.GetValueOrDefault("Weapon") is Dictionary<string,object?> weapon&&weapon.GetValueOrDefault("Damage") is Dictionary<string,object?> damage){result["AlphaTotal"]=damage.GetValueOrDefault("AlphaTotal")??0d;result["DpsTotal"]=damage.GetValueOrDefault("DpsTotal")??0d;result["SustainedDpsTotal"]=damage.GetValueOrDefault("Sustained")??0d;var pilot=JsonQuery.DescendantProperty(installed.Value,"isPilotSlaveable");if(pilot is {ValueKind:JsonValueKind.True})result["IsPilotSlaveable"]=true;}
            var turret=JsonQuery.ObjectsOfType(installed.Value,"SCItemTurretParams").FirstOrDefault();if(turret.ValueKind!=JsonValueKind.Undefined&&JsonQuery.Property(turret,"remoteTurret") is {ValueKind:JsonValueKind.Object})result["IsPilotSlaveable"]=true;
        }

        if (depth < 8)
        {
            var nested = NestedEntries(entry);
            if (nested.Length == 0 && installed is not null) nested = RootEntries(installed.Value);
            var definitions = installed is null ? new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase) : PortDefinitions(installed.Value);
            if (nested.Length > 0 || definitions.Count > 0)
            {
                var children = new List<object>();
                for (var i = 0; i < nested.Length; i++) { var child = await BuildEntryAsync(nested[i], $"{portId}.loadout.{i}", portId, rootId, path, depth + 1, token); if (definitions.TryGetValue(Convert.ToString(child.GetValueOrDefault("HardpointName")) ?? "", out var definition)) ApplyPortDefinition(child, definition); children.Add(child); }
                var present = children.OfType<Dictionary<string, object?>>().Select(child => Convert.ToString(child.GetValueOrDefault("HardpointName")) ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var definition in definitions.Where(pair => !present.Contains(pair.Key)))
                {
                    var child = new Dictionary<string, object?>
                    {
                        ["HardpointName"] = definition.Key, ["Editable"] = false, ["EditableChildren"] = false,
                        ["CompatibleTypes"] = Array.Empty<object>(), ["MinSize"] = 0, ["MaxSize"] = 0,
                        ["PortId"] = $"{portId}.loadout.{children.Count}", ["ParentPortId"] = portId,
                        ["RootPortId"] = rootId, ["Path"] = path.Append(definition.Key).ToArray()
                    };
                    ApplyPortDefinition(child, definition.Value); children.Add(child);
                }
                result["Loadout"] = children.ToArray();
                var childWeapons=Flatten(children.OfType<Dictionary<string,object?>>()).Where(value=>ClassifyWeapon(value)).Select(value=>(object)new Dictionary<string,object?>{{"UUID",value.GetValueOrDefault("UUID")},{"ClassName",value.GetValueOrDefault("ClassName")},{"Name",value.GetValueOrDefault("Name")},{"Dps",value.GetValueOrDefault("DpsTotal")??0d},{"SustainedDps",value.GetValueOrDefault("SustainedDpsTotal")??0d},{"Alpha",value.GetValueOrDefault("AlphaTotal")??0d},{"IsPilotSlaveable",value.GetValueOrDefault("IsPilotSlaveable")??false}}).ToArray();
                if(childWeapons.Length>0)
                {
                    result["Weapons"]=childWeapons;
                    var rows=childWeapons.OfType<Dictionary<string,object?>>().ToArray();
                    result["DpsTotal"]=Math.Round(rows.Sum(value=>Convert.ToDouble(value.GetValueOrDefault("Dps")??0d)),1);
                    result["SustainedDpsTotal"]=Math.Round(rows.Sum(value=>Convert.ToDouble(value.GetValueOrDefault("SustainedDps")??0d)),1);
                    result["AlphaTotal"]=Math.Round(rows.Sum(value=>Convert.ToDouble(value.GetValueOrDefault("Alpha")??0d)),1);
                }
            }
        }
        foreach (var key in result.Where(pair => pair.Value is null).Select(pair => pair.Key).ToArray()) result.Remove(key);
        return result;
    }

    private static JsonElement[] RootEntries(JsonElement entity)
    {
        var component = JsonQuery.ObjectsOfType(entity, "SEntityComponentDefaultLoadoutParams").FirstOrDefault();
        if (component.ValueKind == JsonValueKind.Undefined) return [];
        var loadout = JsonQuery.Property(component, "loadout");
        return loadout is null ? [] : Entries(loadout.Value);
    }
    private static JsonElement[] NestedEntries(JsonElement entry) => JsonQuery.Property(entry, "loadout") is { } loadout ? Entries(loadout) : [];
    private static Dictionary<string, JsonElement> PortDefinitions(JsonElement entity)
    {
        var component = JsonQuery.ObjectsOfType(entity, "SItemPortContainerComponentParams").FirstOrDefault(); if (component.ValueKind == JsonValueKind.Undefined) return new(StringComparer.OrdinalIgnoreCase);
        var ports = JsonQuery.Property(component, "Ports"); if (ports is not { ValueKind: JsonValueKind.Array }) return new(StringComparer.OrdinalIgnoreCase);
        return ports.Value.EnumerateArray().Where(port => !string.IsNullOrWhiteSpace(JsonQuery.Text(port, "Name"))).GroupBy(port => JsonQuery.Text(port, "Name")!, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.First().Clone(), StringComparer.OrdinalIgnoreCase);
    }
    private static void ApplyPortDefinition(Dictionary<string, object?> entry, JsonElement port)
    {
        var flags = (JsonQuery.Text(port, "Flags") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries); var editable = !flags.Any(value => value.Equals("uneditable", StringComparison.OrdinalIgnoreCase) || value.Equals("invisible", StringComparison.OrdinalIgnoreCase)); entry["Editable"] = editable; entry["EditableChildren"] = editable;
        entry["MinSize"] = JsonQuery.Number(port, "MinSize") ?? 0; entry["MaxSize"] = JsonQuery.Number(port, "MaxSize") ?? 0;
        var required=(JsonQuery.Text(port, "RequiredPortTags") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(value => (object)value.TrimStart('$')).ToArray();if(required.Length>0)entry["RequiredTags"]=required;var tags=(JsonQuery.Text(port, "PortTags") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Cast<object>().ToArray();if(tags.Length>0)entry["PortTags"]=tags;
        var types = JsonQuery.Property(port, "Types"); entry["CompatibleTypes"] = types is { ValueKind: JsonValueKind.Array } ? types.Value.EnumerateArray().Select(value => {var row=new Dictionary<string,object?>{{"Type",JsonQuery.Text(value,"Type")}};if(JsonQuery.Property(value,"SubTypes") is {ValueKind:JsonValueKind.Array} subs){var list=subs.EnumerateArray().Select(sub=>(object)sub.ToString()).ToArray();if(list.Length>0)row["SubTypes"]=list;}return(object)row;}).ToArray() : Array.Empty<object>();
    }
    private static JsonElement[] Entries(JsonElement loadout) => JsonQuery.Property(loadout, "Entries") is { ValueKind: JsonValueKind.Array } entries ? entries.EnumerateArray().Select(value => value.Clone()).ToArray() : [];
    private static IEnumerable<Dictionary<string, object?>> Flatten(IEnumerable<Dictionary<string, object?>> values)
    {
        foreach (var value in values) { yield return value; if (value.GetValueOrDefault("Loadout") is object[] nested) foreach (var child in Flatten(nested.OfType<Dictionary<string, object?>>())) yield return child; }
    }
    private static string? Classify(string? type, string? subType, string? className)
    {
        if (string.IsNullOrEmpty(type)) return null;
        type=type.Split('.',2)[0];
        if (Direct.TryGetValue(type, out var direct)) return direct;
        if (type.Contains("Thruster", StringComparison.OrdinalIgnoreCase)) return "Thrusters";
        if (type.Equals("TurretBase", StringComparison.OrdinalIgnoreCase)) return subType switch { "MannedTurret" => "MannedTurrets", "RemoteTurret" => "RemoteTurrets", "PdcTurret" => "PdcTurrets", _ => "WeaponMounts" };
        if (type.Contains("Mount", StringComparison.OrdinalIgnoreCase) || className?.Contains("Gimbal", StringComparison.OrdinalIgnoreCase) == true) return "WeaponMounts";
        if (type.Contains("Mining", StringComparison.OrdinalIgnoreCase)) return "Mining";
        if (type.Contains("Salvage", StringComparison.OrdinalIgnoreCase)) return "Salvage";
        if (type.Contains("Tractor", StringComparison.OrdinalIgnoreCase)) return "TractorBeams";
        if (type.StartsWith("EMP", StringComparison.OrdinalIgnoreCase)) return "Emps";
        if (type.Contains("QED", StringComparison.OrdinalIgnoreCase) || type.Contains("Interdiction", StringComparison.OrdinalIgnoreCase)) return "Qeds";
        if (type.Contains("CargoGrid", StringComparison.OrdinalIgnoreCase)) return "CargoGrids";
        if (type.Contains("WeaponLocker", StringComparison.OrdinalIgnoreCase) || type.Contains("WeaponRack", StringComparison.OrdinalIgnoreCase)) return "WeaponLockers";
        if (type.Contains("AiModule", StringComparison.OrdinalIgnoreCase) || type.Contains("AiBlade", StringComparison.OrdinalIgnoreCase)) return "Modules";
        if (type.Contains("Module", StringComparison.OrdinalIgnoreCase)) return "Modules";
        if (type.Contains("Dock", StringComparison.OrdinalIgnoreCase) || subType?.Contains("Dock", StringComparison.OrdinalIgnoreCase) == true) return "DockedVehicles";
        return null;
    }
    private static string? Empty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
    private static bool ClassifyWeapon(Dictionary<string,object?> value)=>(Convert.ToString(value.GetValueOrDefault("Type"))??"").StartsWith("WeaponGun",StringComparison.OrdinalIgnoreCase);
    private async Task<string?> ManufacturerNameAsync(JsonElement entity,CancellationToken token)
    {
        var attach=ItemClassifier.AttachDefinition(entity);var reference=attach is null?null:JsonQuery.Property(attach.Value,"Manufacturer");if(reference is null||reference.Value.ValueKind==JsonValueKind.Null)return null;var id=reference.Value.ValueKind==JsonValueKind.String?reference.Value.GetString():JsonQuery.Text(reference.Value,"_RecordId_");DataCoreRecord? record=null;if(!string.IsNullOrWhiteSpace(id)&&Guid.TryParse(id,out _))catalog.TryById(id,out record!);if(record is null&&!string.IsNullOrWhiteSpace(id))catalog.TryByPath(id,out record!);if(record is null)return null;var value=await catalog.OpenValueAsync(record,token);var loc=JsonQuery.Property(value,"Localization");return loc is null?null:localization.Translate(JsonQuery.Text(loc.Value,"Name"));
    }
    private readonly List<JsonElement> installedEntities = [];
    private readonly List<InstalledVehicleItem> installedMetadata = [];
    private static readonly Dictionary<string, string> Direct = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Shield"]="Shields", ["QuantumDrive"]="QuantumDrives", ["JumpDrive"]="JumpDrives", ["FlightController"]="FlightControllers",
        ["QuantumFuelTank"]="QuantumFuelTanks", ["FuelTank"]="HydrogenFuelTanks", ["FuelIntake"]="FuelIntakes", ["Cooler"]="Coolers",
        ["PowerPlant"]="PowerPlants", ["Armor"]="Armors", ["Radar"]="Radars", ["LifeSupportGenerator"]="LifeSupport",
        ["WeaponGun"]="Weapons", ["Missile"]="Missiles", ["MissileLauncher"]="MissileRacks", ["WeaponDefensive"]="CounterMeasures",
        ["Paint"]="Paints", ["Paints"]="Paints"
    };
}
