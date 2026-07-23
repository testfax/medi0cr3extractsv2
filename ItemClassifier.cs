using System.Text.Json;

namespace Medi0cr3ExtractsV2;

internal static class ItemClassifier
{
    public static string? Classify(string? type, string? subType, string path, IReadOnlyCollection<string> tags)
    {
        type ??= ""; subType ??= "";
        bool Is(string t, string? s = null) => type.Equals(t, StringComparison.OrdinalIgnoreCase) && (s is null || subType.Equals(s, StringComparison.OrdinalIgnoreCase));
        string Ship() => Clean($"Ship.{type}.{subType}"); string Fps(string category) => Clean(category);

        if (Is("WeaponDefensive", "CountermeasureLauncher")) return Ship();
        if (Is("WeaponGun")) return Clean($"Ship.Weapon.{subType}");
        if (Is("WeaponMining")) return Clean($"Ship.Mining.{subType}");
        if (Is("WeaponAttachment", "Barrel") && path.Contains("ships/weapons", StringComparison.OrdinalIgnoreCase)) return Ship();
        if (Is("WeaponAttachment", "FiringMechanism") || Is("WeaponAttachment", "PowerArray") || Is("WeaponAttachment", "Ventilation")) return Ship();
        if (Is("MissileLauncher") || Is("Missile") || Is("Turret")) return Ship();
        if (ShipTypes.Contains(type)) return type.Equals("SelfDestruct", StringComparison.OrdinalIgnoreCase) || type.Equals("CargoGrid", StringComparison.OrdinalIgnoreCase) || type.Equals("LifeSupportGenerator", StringComparison.OrdinalIgnoreCase) ? $"Ship.{type}" : Ship();
        if (type.StartsWith("Flair_", StringComparison.OrdinalIgnoreCase)) return Clean($"Ship.Flair.{type}.{subType}");
        if (Is("Container", "Cargo")) return Ship();
        if (Is("DockingCollar", "UNDEFINED") && path.Contains("fuel_nozzle_", StringComparison.OrdinalIgnoreCase)) return "Ship.FuelNozzle";
        if (Is("SalvageModifier")) return "Ship.Salvage.Modifier";
        if (Is("SalvageHead")) return "Ship.Salvage.Head";
        if (Is("TractorBeam")) return "Ship.Beam.Tractor";
        if (Is("TowingBeam")) return "Ship.Beam.Towing";
        if (Is("Bomb")) return "Ship.Bomb";
        if (Is("BombLauncher")) return "Ship.BombRack";
        if (Is("ExternalFuelTank")) return "Ship.FuelTank";
        if (Is("JumpDrive")) return "Ship.JumpDrive";
        if (Is("GroundVehicleMissileLauncher")) return "Ship.MissileLauncher";

        if (Is("WeaponPersonal")) return Fps($"FPS.Weapon.{subType}");
        // DataCore commonly stores the FPS_Barrel tag as a UUID. Anything not
        // located below ships/weapons follows the FPS barrel branch, matching the
        // upstream path-aware classifier even when the tag label is unresolved.
        if (Is("WeaponAttachment", "Barrel")) return "FPS.WeaponAttachment.BarrelAttachment";
        if (Is("WeaponAttachment") && FpsWeaponAttachments.Contains(subType)) return Fps($"FPS.{type}.{subType}");
        if (Is("Light", "Weapon")) return "FPS.WeaponAttachment.Light";
        if (Is("Grenade")) return "FPS.Weapon.Grenade";
        if (Is("FPS_Deployable")) return "FPS.Deployable";
        if (Armor.TryGetValue(type, out var armor)) return armor;
        if (Is("Suit", "ThrusterPack")) return "FPS.Jetpack";
        if (Clothing.TryGetValue(type, out var clothing)) return clothing;
        if (Is("FPS_Consumable", "Medical") || Is("FPS_Consumable", "MedPack")) return "FPS.Consumable.Medical";
        if (Is("FPS_Consumable", "Hacking")) return "FPS.Consumable.Hacking";
        if (Is("Food") || Is("Drink") || Is("Bottle")) return $"FPS.Consumable.Food.{type}";
        if (Is("Char_Accessory_Eyes")) return "FPS.Accessory.Eyes";
        if (Is("MobiGlas")) return "FPS.MobiGlas";
        if (Is("Gadget", "Gadget") && tags.Contains("mining_gadget", StringComparer.Ordinal)) return "Mining.Gadget";
        if (Is("MiningModifier")) return "Mining.Module";
        return null;
    }

    public static JsonElement? AttachDefinition(JsonElement entity)
    {
        var components = JsonQuery.Property(entity, "Components"); if (components is null) return null;
        var attachable = JsonQuery.Property(components.Value, "SAttachableComponentParams") ?? JsonQuery.DescendantProperty(components.Value, "SAttachableComponentParams");
        if (attachable is null) { var typed = JsonQuery.ObjectsOfType(components.Value, "SAttachableComponentParams").FirstOrDefault(); if (typed.ValueKind != JsonValueKind.Undefined) attachable = typed; }
        return attachable is null ? null : JsonQuery.Property(attachable.Value, "AttachDef") ?? JsonQuery.DescendantProperty(attachable.Value, "AttachDef");
    }
    public static string[] Tags(JsonElement attach)
    {
        var value = JsonQuery.Property(attach, "Tags");
        if (value is null) return [];
        if (value.Value.ValueKind == JsonValueKind.Array) return value.Value.EnumerateArray().Select(v => v.ToString()).Where(v => v.Length > 0).ToArray();
        return value.Value.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
    private static string Clean(string value) => value.EndsWith(".UNDEFINED", StringComparison.Ordinal) ? value[..^10] : value.TrimEnd('.');
    private static readonly HashSet<string> ShipTypes = new(StringComparer.OrdinalIgnoreCase) { "Armor", "Cooler", "EMP", "FlightController", "PowerPlant", "QuantumDrive", "QuantumInterdictionGenerator", "Radar", "Scanner", "Ping", "Transponder", "Shield", "Paints", "WeaponRegenPool", "ManneuverThruster", "MainThruster", "SelfDestruct", "FuelIntake", "FuelTank", "QuantumFuelTank", "CargoGrid", "LifeSupportGenerator" };
    private static readonly HashSet<string> FpsWeaponAttachments = new(StringComparer.OrdinalIgnoreCase) { "IronSight", "Magazine", "Utility", "BottomAttachment", "Missile" };
    private static readonly Dictionary<string, string> Armor = new(StringComparer.OrdinalIgnoreCase) { ["Char_Armor_Arms"] = "FPS.Armor.Arms", ["Char_Armor_Helmet"] = "FPS.Armor.Helmet", ["Char_Armor_Legs"] = "FPS.Armor.Legs", ["Char_Armor_Torso"] = "FPS.Armor.Torso", ["Char_Armor_Undersuit"] = "FPS.Armor.Undersuit", ["Char_Armor_Backpack"] = "FPS.Armor.Backpack" };
    private static readonly Dictionary<string, string> Clothing = new(StringComparer.OrdinalIgnoreCase) { ["Char_Clothing_Torso_0"] = "FPS.Clothing.Torso", ["Char_Clothing_Torso_1"] = "FPS.Clothing.Torso", ["Char_Clothing_Torso_2"] = "FPS.Clothing.Torso", ["Char_Clothing_Backpack"] = "FPS.Clothing.Backpack", ["Char_Clothing_Hat"] = "FPS.Clothing.Hat", ["Char_Clothing_Legs"] = "FPS.Clothing.Legs", ["Char_Clothing_Feet"] = "FPS.Clothing.Shoes", ["Char_Clothing_Hands"] = "FPS.Clothing.Gloves" };
}
