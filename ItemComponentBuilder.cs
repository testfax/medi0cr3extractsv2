using System.Text.Json;

namespace Medi0cr3ExtractsV2;

internal static class ItemComponentBuilder
{
    public static void AddSimpleComponents(Dictionary<string, object?> std, JsonElement entity, string type, JsonElement? suitDamageResistance = null, string[]? protectedBodyPartIds = null, JsonElement? ammoParams = null, string? ammoRecordId = null)
    {
        Add(std, "Cooler", Attributes(Component(entity, "SCItemCoolerParams")));
        Add(std, "HeatConnection", Attributes(Component(entity, "EntityComponentHeatConnection")));
        Add(std, "PowerConnection", Attributes(Component(entity, "EntityComponentPowerConnection"), ["MisfireItemTypeLocID", "WarningDisplayTime", "WarningDelayTime"]));
        Add(std, "Emp", Attributes(Component(entity, "SCItemEMPParams"), ["chargingTag", "chargedTag", "startChargingTrigger", "stopChargingTrigger", "startChargedTrigger", "stopChargedTrigger", "startUnleashTrigger", "stopUnleashTrigger", "idleState", "chargingState", "chargedState", "releasingState"]));
        Add(std, "JumpDrive", Attributes(Component(entity, "SCItemJumpDriveParams"), ["idleState", "transitingState", "flightTuning", "tunnelForces"]));
        Add(std, "QuantumDrive", QuantumDrive(entity));
        Add(std, "ShieldController", Attributes(Component(entity, "SCItemShieldEmitterParams"), ["capacitorAssignmentInputOutputRegen", "capacitorAssignmentInputOutputRegenNavMode", "capacitorAssignmentInputOutputResistance", "regenerateEffectTag", "shieldMeshDeprecated", "shieldEffectType"]));
        Add(std, "WeaponRegenPool", Attributes(Component(entity, "SCItemWeaponRegenPoolComponentParams"), ["capacitorAssignmentInputOutputRegen", "capacitorAssignmentInputOutputRegenNavMode", "capacitorAssignmentInputOutputAmmoLoad"]));
        Add(std, "SelfDestruct", Attributes(Component(entity, "SSCItemSelfDestructComponentParams"), ["engageSelfDestructInteraction", "disengageSelfDestructInteraction", "_Type_", "__type", "__polymorphicType"]));
        Add(std, "CargoGrid", CargoGrid(Component(entity, "SCItemCargoGridParams")));
        Add(std, "Distortion", Distortion(Component(entity, "SDistortionParams")));
        Add(std, "FuelIntake", type.Equals("FuelIntake", StringComparison.OrdinalIgnoreCase) ? FuelIntake(Component(entity, "SCItemFuelIntakeParams")) : null);
        Add(std, "FuelTank", type.Equals("FuelTank", StringComparison.OrdinalIgnoreCase) ? FuelTank(entity) : null);
        Add(std, "QuantumFuelTank", type.Equals("QuantumFuelTank", StringComparison.OrdinalIgnoreCase) ? FuelTank(entity) : null);
        Add(std, "Helmet", Helmet(Component(entity, "SCItemSuitHelmetParams")));
        Add(std, "TemperatureResistance", TemperatureResistance(entity));
        Add(std, "RadiationResistance", RadiationResistance(entity));
        Add(std, "PowerPlant", type.Equals("PowerPlant", StringComparison.OrdinalIgnoreCase) ? PowerPlant(entity) : null);
        Add(std, "InventoryOccupancy", InventoryOccupancy(entity));
        Add(std, "ResourceContainer", ResourceContainer(entity));
        Add(std, "Temperature", Temperature(entity));
        Add(std, "Thruster", Thruster(entity));
        Add(std, "Seat", Seat(entity));
        Add(std, "FlightController", FlightController(entity));
        Add(std, "MissileRack", MissileRack(entity, type));
        var ammunition = Ammunition(entity, ammoParams, ammoRecordId);
        Add(std, "Ammunition", ammunition);
        Add(std, "Weapon", Weapon(entity, type, ammunition));
        Add(std, "WeaponDefensive", WeaponDefensive(entity, type, ammoParams));
        Add(std, "WeaponModifier", WeaponModifier(entity));
        Add(std, "WeaponAttachment", type.Equals("WeaponAttachment", StringComparison.OrdinalIgnoreCase) ? WeaponAttachment(entity) : null);
        Add(std, "Turret", Turret(entity));
        Add(std, "Radar", Radar(entity));
        Add(std, "QuantumInterdictionGenerator", QuantumInterdictionGenerator(entity));
        Add(std, "TractorBeam", TractorBeam(entity));
        Add(std, "SalvageModifier", SalvageModifier(entity));
        Add(std, "Missile", Missile(entity, "SCItemMissileParams"));
        Add(std, "Bomb", Missile(entity, "SCItemBombParams"));
        Add(std, "Grenade", Explosive(entity, "SHealthComponentParams"));
        Add(std, "SensorMine", SensorMine(entity));
        Add(std, "HackingChip", HackingChip(entity, type));
        Add(std, "MeleeWeapon", Attributes(Component(entity, "SMeleeWeaponComponentParams"), ["helper", "audioTriggerName", "matFxTriggerName", "proceduralAnimationRecord"]));
        Add(std, "MiningLaser", type.Equals("WeaponMining", StringComparison.OrdinalIgnoreCase) ? MiningLaser(entity) : null);
        Add(std, "MiningModule", type.Equals("MiningModifier", StringComparison.OrdinalIgnoreCase) || type.Equals("Gadget", StringComparison.OrdinalIgnoreCase) ? MiningModule(entity) : null);
        var consumable = Consumable(entity); Add(std, type.Equals("FPS_Consumable", StringComparison.OrdinalIgnoreCase) && (ItemClassifier.AttachDefinition(entity) is { } consumableAttach) && new[] { "medical", "medpack" }.Contains((JsonQuery.Text(consumableAttach, "SubType") ?? "").ToLowerInvariant()) ? "Medical" : "Food", consumable);
        Add(std, "Ifcs", Ifcs(entity));
        Add(std, "Emission", Emission(entity));
        Add(std, "Armor", type.Equals("Armor", StringComparison.OrdinalIgnoreCase) ? Armor(entity) : null);
        Add(std, "Shield", Shield(entity));
        Add(std, "Durability", Durability(entity));
        Add(std, "GForceResistance", GForceResistance(entity));
        Add(std, "SuitArmor", SuitArmor(entity, suitDamageResistance, protectedBodyPartIds));
        Add(std, "DimensionOverrides", DimensionOverrides(entity));
        Add(std, "Interactions", Interactions(entity));
    }

    private static JsonElement? Component(JsonElement entity, string name)
    {
        var components = JsonQuery.Property(entity, "Components");
        if (components is null) return null;
        var direct = JsonQuery.Property(components.Value, name);
        if (direct is not null) return direct;
        var typed = JsonQuery.ObjectsOfType(components.Value, name).FirstOrDefault();
        return typed.ValueKind == JsonValueKind.Undefined ? null : typed;
    }
    private static Dictionary<string, object?>? Attributes(JsonElement? node, string[]? excluded = null)
    {
        if (node is null || node.Value.ValueKind != JsonValueKind.Object) return null;
        var skip = new HashSet<string>(excluded ?? [], StringComparer.OrdinalIgnoreCase) { "_Type_", "_RecordId_", "_RecordName_" };
        var result = new Dictionary<string, object?>();
        foreach (var property in node.Value.EnumerateObject())
        {
            if (skip.Contains(property.Name) || property.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array or JsonValueKind.Null) continue;
            result[Pascal(property.Name)] = Scalar(property.Value);
        }
        return result.Count == 0 ? null : result;
    }
    private static Dictionary<string, object?>? CargoGrid(JsonElement? node)
    {
        if (node is null) return null; var dimensions = JsonQuery.Property(node.Value, "dimensions"); if (dimensions is null) return Attributes(node);
        var x = JsonQuery.Number(dimensions.Value, "x") ?? 0; var y = JsonQuery.Number(dimensions.Value, "y") ?? 0; var z = JsonQuery.Number(dimensions.Value, "z") ?? 0;
        var result = Attributes(node) ?? []; result["Width"] = x; result["Height"] = z; result["Depth"] = y; result["Capacity"] = x * y * z / 1.953125; return result;
    }
    private static Dictionary<string, object?>? Distortion(JsonElement? node)
    {
        var result = Attributes(node); if (result is null) return null;
        var maximum = Convert.ToDouble(result.GetValueOrDefault("Maximum") ?? 0); var decay = Math.Max(1, Convert.ToDouble(result.GetValueOrDefault("DecayRate") ?? 1)); var delay = Convert.ToDouble(result.GetValueOrDefault("DecayDelay") ?? 0);
        result["ShutdownTime"] = Math.Round(maximum / decay + delay, 2); return result;
    }
    private static Dictionary<string, object?>? FuelIntake(JsonElement? node)
    {
        if (node is null) return null; var result = new Dictionary<string, object?>(); var push = JsonQuery.Number(node.Value, "fuelPushRate"); var min = JsonQuery.Number(node.Value, "minimumRate"); if (push is not null) result["FuelPushRate"] = push; if (min is not null) result["MinimumRate"] = min; return result.Count == 0 ? null : result;
    }
    private static Dictionary<string, object?>? Ammunition(JsonElement entity, JsonElement? ammoParams, string? ammoRecordId)
    {
        var node = Component(entity, "SAmmoContainerComponentParams");
        if (node is null && ammoParams is null) return null;
        var ammo = ammoParams ?? node;
        var output = new Dictionary<string, object?>
        {
            ["UUID"] = ammoRecordId,
            ["Type"] = ammo is null ? "AmmoParams" : JsonQuery.Text(ammo.Value, "_Type_") ?? "AmmoParams",
            ["InitialCapacity"] = node is null ? null : JsonQuery.Number(node.Value, "initialAmmoCount"),
            ["Capacity"] = node is null ? null : JsonQuery.Number(node.Value, "maxAmmoCount") ?? JsonQuery.Number(node.Value, "maxRestockCount")
        };
        foreach (var name in new[] { "Speed", "Lifetime", "Size", "Pierceability", "Mass", "ImpulseScale", "BulletType" })
        {
            var value = ammo is null ? null : JsonQuery.DescendantProperty(ammo.Value, char.ToLowerInvariant(name[0]) + name[1..]);
            if (value is { ValueKind: JsonValueKind.Number }) output[name] = value.Value.GetDouble();
        }
        if (output.GetValueOrDefault("Speed") is double speed && output.GetValueOrDefault("Lifetime") is double lifetime) output["Range"] = speed * lifetime;
        if (ammo is not null)
        {
            var physics = JsonQuery.ObjectsOfType(ammo.Value, "SEntityParticlePhysicsControllerParams").FirstOrDefault();
            if (physics.ValueKind != JsonValueKind.Undefined)
            {
                output["Pierceability"] = JsonQuery.Number(physics, "pierceability"); output["Mass"] = JsonQuery.Number(physics, "Mass") ?? JsonQuery.Number(physics, "mass");
                output["PhysicalDimensions"] = new Dictionary<string, object?> { ["Radius"] = JsonQuery.Number(physics, "radius"), ["Thickness"] = JsonQuery.Number(physics, "thickness"), ["Length"] = JsonQuery.Number(physics, "length") };
                output["FlightPhysics"] = new Dictionary<string, object?> { ["AirResistance"] = JsonQuery.Number(physics, "airResistance"), ["DisableGravity"] = JsonQuery.Boolean(physics, "disableGravity") };
            }
            var projectile = JsonQuery.ObjectsOfType(ammo.Value, "TachyonProjectileParams").FirstOrDefault();
            if (projectile.ValueKind == JsonValueKind.Undefined) projectile = JsonQuery.ObjectsOfType(ammo.Value, "BulletProjectileParams").FirstOrDefault();
            if (projectile.ValueKind != JsonValueKind.Undefined)
            {
                output["ImpactDamage"] = AmmoDamage(JsonQuery.DescendantProperty(projectile, "damage"));
                var impulse = JsonQuery.ObjectsOfType(projectile, "BulletImpulseFalloffParams").FirstOrDefault();
                if (impulse.ValueKind != JsonValueKind.Undefined) output["BulletImpulseFalloff"] = new Dictionary<string, object?> { ["MinDistance"] = JsonQuery.Number(impulse, "minDistance"), ["DropFalloff"] = JsonQuery.Number(impulse, "dropFalloff"), ["MaxFalloff"] = JsonQuery.Number(impulse, "maxFalloff") };
                var electron = JsonQuery.ObjectsOfType(projectile, "BulletElectronParams").FirstOrDefault();
                if (electron.ValueKind != JsonValueKind.Undefined) output["BulletElectron"] = new Dictionary<string, object?> { ["JumpRange"] = JsonQuery.Number(electron, "jumpRange"), ["MaximumJumps"] = JsonQuery.Number(electron, "maximumJumps"), ["ResidualChargeMultiplier"] = JsonQuery.Number(electron, "residualChargeMultiplier") };
                var penetration = JsonQuery.Property(projectile, "penetrationParams");
                output["Penetration"] = penetration is null ? null : new Dictionary<string, object?> { ["BasePenetrationDistance"] = JsonQuery.Number(penetration.Value, "basePenetrationDistance"), ["NearRadius"] = JsonQuery.Number(penetration.Value, "nearRadius"), ["FarRadius"] = JsonQuery.Number(penetration.Value, "farRadius"), ["Angle"] = JsonQuery.Number(penetration.Value, "angle") };
                var pierce = JsonQuery.Property(projectile, "pierceabilityParams");
                if (pierce is not null) foreach (var property in new[] { "damageFalloffLevel1", "damageFalloffLevel2", "damageFalloffLevel3", "maxPenetrationThickness" }) if (JsonQuery.Number(pierce.Value, property) is { } value) output[Pascal(property)] = value;
                var drop = JsonQuery.Property(projectile, "damageDropParams");
                if (drop is not null)
                {
                    output["DamageDropMinDistance"] = AmmoDamage(JsonQuery.Property(drop.Value, "damageDropMinDistance"));
                    output["DamageDropPerMeter"] = AmmoDamage(JsonQuery.Property(drop.Value, "damageDropPerMeter"));
                    output["DamageDropMinDamage"] = AmmoDamage(JsonQuery.Property(drop.Value, "damageDropMinDamage"));
                }
                var detonation = JsonQuery.ObjectsOfType(projectile, "ProjectileDetonationParams").FirstOrDefault();
                var explosion = detonation.ValueKind == JsonValueKind.Undefined ? null : JsonQuery.Property(detonation, "explosionParams");
                if (explosion is not null)
                {
                    output["DetonationDamage"] = AmmoDamage(JsonQuery.Property(explosion.Value, "damage"));
                    output["ExplosionRadius"] = new Dictionary<string, object?> { ["Minimum"] = JsonQuery.Number(explosion.Value, "minRadius"), ["Maximum"] = JsonQuery.Number(explosion.Value, "maxRadius") };
                }
                if (JsonQuery.Text(projectile, "_Type_") == "TachyonProjectileParams") { output["ProjectileType"] = "Tachyon"; output["FullDamageRange"] = JsonQuery.Number(projectile, "fullDamageRange"); output["ZeroDamageRange"] = JsonQuery.Number(projectile, "zeroDamageRange"); }
            }
            var micro = JsonQuery.DescendantProperty(JsonQuery.Property(ammo.Value, "conversionRate") ?? default, "microSCU");
            var centi = JsonQuery.DescendantProperty(JsonQuery.Property(ammo.Value, "conversionRate") ?? default, "centiSCU");
            if (micro is { ValueKind: JsonValueKind.Number }) output["ConversionRateMicroScu"] = micro.Value.GetDouble(); else if (centi is { ValueKind: JsonValueKind.Number }) output["ConversionRateMicroScu"] = centi.Value.GetDouble() * 100;
        }
        return output;
    }
    private static Dictionary<string, object?>? AmmoDamage(JsonElement? root)
    {
        if (root is null) return null; var damage = JsonQuery.ObjectsOfType(root.Value, "DamageInfo").FirstOrDefault(); if (damage.ValueKind == JsonValueKind.Undefined) return null;
        return ResistanceKeys.ToDictionary(key => key, key => (object?)JsonQuery.Number(damage, "Damage" + key));
    }
    private static Dictionary<string, object?>? Weapon(JsonElement entity, string type, Dictionary<string, object?>? ammunition)
    {
        var node = Component(entity, "SCItemWeaponComponentParams");
        if (node is null) return null;
        var attach = ItemClassifier.AttachDefinition(entity);
        var output = new Dictionary<string, object?>
        {
            ["Size"] = attach is null ? null : JsonQuery.Number(attach.Value, "Size"),
            ["WeaponType"] = attach is null ? type : JsonQuery.Text(attach.Value, "Type"),
            ["WeaponClass"] = attach is null ? null : JsonQuery.Text(attach.Value, "SubType"),
            ["Modes"] = Array.Empty<object>()
        };
        var magazine = Component(entity, "SAmmoContainerComponentParams");
        if (magazine is not null) output["Magazine"] = new Dictionary<string, object?> { ["UUID"] = JsonQuery.Text(magazine.Value, "ammoParamsRecord"), ["Type"] = attach is null ? null : JsonQuery.Text(attach.Value, "SubType"), ["InitialAmmoCount"] = JsonQuery.Number(magazine.Value, "initialAmmoCount"), ["MaxAmmoCount"] = JsonQuery.Number(magazine.Value, "maxAmmoCount"), ["MaxRestockCount"] = JsonQuery.Number(magazine.Value, "maxRestockCount") };
        var regen = JsonQuery.ObjectsOfType(node.Value, "SWeaponRegenConsumerParams").FirstOrDefault();
        if (regen.ValueKind != JsonValueKind.Undefined) output["Consumption"] = new Dictionary<string, object?> { ["InitialRegenPerSec"] = JsonQuery.Number(regen, "initialRegenPerSec"), ["RequestedRegenPerSec"] = JsonQuery.Number(regen, "requestedRegenPerSec"), ["RequestedAmmoLoad"] = JsonQuery.Number(regen, "requestedAmmoLoad"), ["Cooldown"] = JsonQuery.Number(regen, "regenerationCooldown"), ["CostPerBullet"] = JsonQuery.Number(regen, "regenerationCostPerBullet") };
        output["Attachments"] = JsonQuery.ObjectsOfType(entity, "SItemPortLoadoutEntryParams").Select(entry =>
        {
            var reference = JsonQuery.Property(entry, "entityClassReference");
            var uuid = reference is null ? null : JsonQuery.Text(reference.Value, "_RecordId_");
            return (object)new Dictionary<string, object?> { ["Port"] = JsonQuery.Text(entry, "itemPortName"), ["UUID"] = uuid, ["PortName"] = JsonQuery.Text(entry, "itemPortName"), ["ClassName"] = JsonQuery.Text(entry, "entityClassName") };
        }).ToArray();
        var melee = Component(entity, "SMeleeWeaponComponentParams"); if (melee is not null) output["Knife"] = Attributes(melee);
        var modes = new List<object>();
        var actions = JsonQuery.Property(node.Value, "fireActions");
        if (actions is { ValueKind: JsonValueKind.Array }) foreach (var action in actions.Value.EnumerateArray())
        {
            var actionType = JsonQuery.Text(action, "_Type_");
            var launcherRoot = JsonQuery.Property(action, "launchParams"); var launcherValue = launcherRoot is null ? default : JsonQuery.ObjectsOfType(launcherRoot.Value, "SProjectileLauncher").FirstOrDefault();
            if (launcherValue.ValueKind == JsonValueKind.Undefined) launcherValue = JsonQuery.ObjectsOfType(action, "SProjectileLauncher").FirstOrDefault();
            JsonElement? launcher = launcherValue.ValueKind == JsonValueKind.Undefined ? launcherRoot : launcherValue;
            var spread = launcher is null ? null : JsonQuery.Property(launcher.Value, "spreadParams");
            var nestedFire = actionType is "SWeaponActionFireChargedParams" or "SWeaponActionSequenceParams" ? JsonQuery.ObjectsOfType(action, "SWeaponActionFireSingleParams").FirstOrDefault() : default;
            if (nestedFire.ValueKind == JsonValueKind.Undefined && actionType is "SWeaponActionFireChargedParams" or "SWeaponActionSequenceParams") nestedFire = JsonQuery.ObjectsOfType(action, "SWeaponActionFireBurstParams").FirstOrDefault();
            var rpm = JsonQuery.Number(action, "fireRate") ?? (nestedFire.ValueKind == JsonValueKind.Undefined ? null : JsonQuery.Number(nestedFire, "fireRate"));
            var mode = new Dictionary<string, object?>
            {
                ["Name"] = JsonQuery.Text(action, "name"), ["LocalisedName"] = JsonQuery.Text(action, "localisedName"),
                ["RoundsPerMinute"] = rpm, ["FireType"] = FireType(actionType),
                ["AmmoPerShot"] = launcher is null ? null : JsonQuery.Number(launcher.Value, "ammoCost"),
                ["PelletsPerShot"] = launcher is null ? null : JsonQuery.Number(launcher.Value, "pelletCount"),
                ["HeatPerShot"] = JsonQuery.Number(action, "heatPerShot"), ["WearPerShot"] = JsonQuery.Number(action, "wearPerShot"),
                ["DamagePerShot"] = 0d, ["DamagePerSecond"] = 0d, ["Alpha"] = 0d, ["Dps"] = 0d
            };
            foreach (var pair in Attributes(action) ?? []) if (!mode.ContainsKey(pair.Key)) mode[pair.Key] = pair.Value;
            foreach (var resistance in ResistanceKeys)
            {
                var perPellet=DamageValue(ammunition,"ImpactDamage",resistance)+DamageValue(ammunition,"DetonationDamage",resistance);
                var pellets=launcher is null?1:JsonQuery.Number(launcher.Value,"pelletCount")??1;
                var typedAlpha=perPellet*pellets;mode["Alpha"+resistance]=Math.Round(typedAlpha,1);mode["Dps"+resistance]=Math.Round(rpm is null?0:typedAlpha*rpm.Value/60d,1);
            }
            if (spread is not null) { var spreadData = new Dictionary<string, object?> { ["Minimum"] = JsonQuery.Number(spread.Value, "min"), ["Maximum"] = JsonQuery.Number(spread.Value, "max"), ["FirstAttack"] = JsonQuery.Number(spread.Value, "firstAttack"), ["Attack"] = JsonQuery.Number(spread.Value, "attack"), ["Decay"] = JsonQuery.Number(spread.Value, "decay") }; mode["Spread"] = spreadData; mode["AdsSpread"] = new Dictionary<string, object?>(spreadData); }
            if (actionType == "SWeaponActionFireRapidParams") mode["BarrelSpinTime"] = new Dictionary<string, object?> { ["Up"] = JsonQuery.Number(action, "spinUpTime"), ["Down"] = JsonQuery.Number(action, "spinDownTime") };
            if (actionType == "SWeaponActionFireChargedParams")
            {
                mode["Charge"] = Compact(new() { ["ChargeTime"] = JsonQuery.Number(action, "chargeTime"), ["OverchargeTime"] = JsonQuery.Number(action, "overchargeTime"), ["OverchargedTime"] = JsonQuery.Number(action, "overchargedTime"), ["CooldownTime"] = JsonQuery.Number(action, "cooldownTime"), ["AutoFire"] = NumericFlag(action, "fireAutomaticallyOnFullCharge"), ["RequireFullCharge"] = NumericFlag(action, "fireOnlyOnFullCharge"), ["AutoCharge"] = NumericFlag(action, "chargeAutomatically"), ["InterpolateBonus"] = NumericFlag(action, "interpolateChargeBonus") });
                var chargeModifier = JsonQuery.Property(action, "maxChargeModifier"); if (chargeModifier is not null) mode["ChargeModifier"] = ChargeModifier(chargeModifier.Value);
            }
            if (actionType == "SWeaponActionFireHealingBeamParams") { mode["HealingPerSecond"] = JsonQuery.Number(action, "mSCUPerSec"); mode["ExternalHealing"] = NumericFlag(action, "externalHealingMode"); mode["AutoDosageModifier"] = JsonQuery.Number(action, "autoDosageTargetBDLModifier"); mode["BatteryDrainPerSecond"] = JsonQuery.Number(action, "batteryDrainPerSec"); }
            if (actionType == "SWeaponActionGatheringBeamParams") mode["MiningExtractorTag"] = JsonQuery.Text(action, "miningExtractorTag");
            if (actionType == "SWeaponActionSequenceParams") mode["SequenceMode"] = AttributeValue(action, "mode");
            var pelletCount = launcher is null ? 1 : JsonQuery.Number(launcher.Value, "pelletCount") ?? 1; var alpha = AmmunitionDamageTotal(ammunition) * pelletCount; var dps = rpm is null ? 0 : alpha * rpm.Value / 60d;
            mode["DamagePerShot"] = Math.Round(alpha, 3); mode["DamagePerSecond"] = Math.Round(dps, 1); mode["Alpha"] = Math.Round(alpha, 1); mode["Dps"] = Math.Round(dps, 1);
            if (ammunition?.GetValueOrDefault("Capacity") is { } modeCapacity) mode["MaxDamagePerMagazine"] = Math.Round(alpha * ObjectNumber(modeCapacity), 1);
            modes.Add(mode);
            if (!output.ContainsKey("RateOfFire") && rpm is not null) output["RateOfFire"] = rpm;
        }
        output["Modes"] = modes.ToArray();
        if (ammunition?.GetValueOrDefault("Range") is double range) output["EffectiveRange"] = range;
        if (ammunition?.GetValueOrDefault("Capacity") is { } capacity) output["Capacity"] = capacity;
        if (modes.FirstOrDefault() is Dictionary<string, object?> primary)
        {
            output["FireMode"] = primary.GetValueOrDefault("Name");
            output["PelletsPerShot"] = primary.GetValueOrDefault("PelletsPerShot"); output["Spread"] = primary.GetValueOrDefault("Spread"); output["Charge"] = primary.GetValueOrDefault("Charge"); output["ChargeModifier"] = primary.GetValueOrDefault("ChargeModifier");
            double? maxPerMag = output.GetValueOrDefault("Capacity") is { } totalCapacity ? Math.Round(ObjectNumber(primary.GetValueOrDefault("Alpha")) * ObjectNumber(totalCapacity), 1) : null;
            output["Damage"] = new Dictionary<string, object?> { ["Sustained"] = primary.GetValueOrDefault("Dps"), ["Burst"] = primary.GetValueOrDefault("Dps"), ["AlphaTotal"] = primary.GetValueOrDefault("Alpha"), ["DpsTotal"] = primary.GetValueOrDefault("Dps"), ["MaxPerMag"] = maxPerMag, ["Maximum"] = "Infinite", ["Alpha"] = ResistanceKeys.ToDictionary(x => x, x => primary.GetValueOrDefault("Alpha" + x)), ["Dps"] = ResistanceKeys.ToDictionary(x => x, x => primary.GetValueOrDefault("Dps" + x)) };
        }
        var heat = JsonQuery.ObjectsOfType(node.Value, "SWeaponSimplifiedHeatParams").FirstOrDefault(); if (heat.ValueKind != JsonValueKind.Undefined)
        {
            var heatPrimary = modes.FirstOrDefault() as Dictionary<string, object?>; var heatPerShot = ObjectNumber(heatPrimary?.GetValueOrDefault("HeatPerShot")); var rpm = ObjectNumber(heatPrimary?.GetValueOrDefault("RoundsPerMinute"));
            var overheat = JsonQuery.Number(heat, "overheatTemperature") ?? 0; var minimum = JsonQuery.Number(heat, "minTemperature") ?? 0; var shots = heatPerShot > 0 ? Math.Floor(Math.Max(0, overheat - minimum) / heatPerShot) : (double?)null;
            output["Heat"] = Compact(new() { ["HeatPerShot"] = heatPerShot, ["CoolingDelay"] = JsonQuery.Number(heat, "timeTillCoolingStarts"), ["CoolingPerSecond"] = JsonQuery.Number(heat, "coolingPerSecond"), ["OverheatTemperature"] = overheat, ["OverheatFixTime"] = JsonQuery.Number(heat, "overheatFixTime"), ["ShotsToOverheat"] = shots, ["TimeToOverheat"] = shots is null || rpm <= 0 ? null : Math.Round(shots.Value / (rpm / 60), 2) });
        }
        if (modes.FirstOrDefault() is Dictionary<string, object?> sustainedMode && output.GetValueOrDefault("Damage") is Dictionary<string, object?> damage)
        {
            var sustainedRpm = ObjectNumber(sustainedMode.GetValueOrDefault("RoundsPerMinute")); var shotsPerSecond = sustainedRpm / 60d; var damagePerShot = ObjectNumber(sustainedMode.GetValueOrDefault("DamagePerShot")); double? sustained = null;
            if (shotsPerSecond > 0 && damagePerShot > 0)
            {
                var maxAmmo = regen.ValueKind == JsonValueKind.Undefined ? 0 : JsonQuery.Number(regen, "maxAmmoLoad") ?? 0; var regenPerSecond = regen.ValueKind == JsonValueKind.Undefined ? 0 : JsonQuery.Number(regen, "maxRegenPerSec") ?? 0; var cooldown = regen.ValueKind == JsonValueKind.Undefined ? 0 : JsonQuery.Number(regen, "regenerationCooldown") ?? 0;
                if (maxAmmo > 0 && regenPerSecond > 0) { var total = maxAmmo / shotsPerSecond + cooldown + maxAmmo / regenPerSecond; if (total > 0) sustained = maxAmmo * damagePerShot / total; }
                else { var shotHeat = ObjectNumber(sustainedMode.GetValueOrDefault("HeatPerShot")); var overheat = heat.ValueKind == JsonValueKind.Undefined ? 0 : JsonQuery.Number(heat, "overheatTemperature") ?? 0; var minimum = heat.ValueKind == JsonValueKind.Undefined ? 0 : JsonQuery.Number(heat, "minTemperature") ?? 0; var exact = shotHeat > 0 && overheat > minimum ? (overheat - minimum) / shotHeat : (double?)null; if (exact is null) sustained = damagePerShot * shotsPerSecond; else { var total = exact.Value / shotsPerSecond + (JsonQuery.Number(heat, "overheatFixTime") ?? 0); if (total > 0) sustained = damagePerShot * exact.Value / total; } }
            }
            damage["Sustained"] = sustained is null ? null : Math.Round(sustained.Value, 1, MidpointRounding.AwayFromZero);
        }
        if (regen.ValueKind != JsonValueKind.Undefined) output["Capacitor"] = Compact(new() { ["RequestedAmmoLoad"] = JsonQuery.Number(regen, "requestedAmmoLoad"), ["CostPerBullet"] = JsonQuery.Number(regen, "regenerationCostPerBullet"), ["Cooldown"] = JsonQuery.Number(regen, "regenerationCooldown"), ["MaxRegenPerSec"] = JsonQuery.Number(regen, "maxRegenPerSec"), ["MaxAmmoLoad"] = JsonQuery.Number(regen, "maxAmmoLoad") });
        output["AdsSpread"] = modes.FirstOrDefault() is Dictionary<string, object?> firstMode ? firstMode.GetValueOrDefault("AdsSpread") : null;
        var explicitRange = JsonQuery.Number(node.Value, "effectiveRange"); if (explicitRange is not null) output["EffectiveRange"] = explicitRange;
        return output;
    }
    private static double DamageValue(Dictionary<string,object?>? ammunition,string group,string kind)=>ammunition?.GetValueOrDefault(group) is Dictionary<string,object?> values?ObjectNumber(values.GetValueOrDefault(kind)):0d;
    private static Dictionary<string, object?> ChargeModifier(JsonElement node) => Compact(new()
    {
        ["Damage"] = JsonQuery.Number(node, "damageMultiplier") ?? 1d, ["FireRate"] = JsonQuery.Number(node, "fireRateMultiplier") ?? 1d,
        ["AmmoSpeed"] = JsonQuery.Number(node, "projectileSpeedMultiplier"), ["AmmoCost"] = JsonQuery.Number(node, "ammoCost"), ["AmmoCostMultiplier"] = JsonQuery.Number(node, "ammoCostMultiplier"),
        ["FireRateOverride"] = JsonQuery.Number(node, "fireRate"), ["PelletsOverride"] = JsonQuery.Number(node, "pellets"), ["BurstShotsOverride"] = JsonQuery.Number(node, "burstShots"), ["HeatMultiplier"] = JsonQuery.Number(node, "heatGenerationMultiplier")
    });

    private static Dictionary<string, object?>? WeaponModifier(JsonElement entity)
    {
        var node = Component(entity, "SWeaponModifierComponentParams") ?? Component(entity, "EntityComponentAttachableModifierParams"); if (node is null) return null;
        var output = Attributes(node) ?? [];
        var modifier = JsonQuery.Property(node.Value, "modifier");
        var stats = modifier is null ? JsonQuery.DescendantProperty(node.Value, "weaponStats") : JsonQuery.Property(modifier.Value, "weaponStats");
        if (stats is not null)
        {
            Dictionary<string, object?> Part(string name) => JsonQuery.Property(stats.Value, name) is { } part ? DeepObject(part) : [];
            var recoil=Part("recoilModifier");NormalizeRecoil(recoil);
            var baseStats=Attributes(stats, ["recoilModifier", "spreadModifier", "aimModifier", "regenModifier", "salvageModifier"])??[];
            var effectStrength=JsonQuery.Number(node.Value,"barrelEffectsStrength");if(effectStrength is not null)baseStats["MuzzleFlashScale"]=effectStrength;
            var particle=JsonQuery.ObjectsOfType(node.Value,"SWeaponParticleEffectParams").FirstOrDefault();if(particle.ValueKind!=JsonValueKind.Undefined&&JsonQuery.Number(particle,"scale") is { } scale){baseStats["MuzzleFlashScale"]=scale;if(JsonQuery.Number(particle,"delay") is { } delay)baseStats["MuzzleFlashDelay"]=delay;}
            output["WeaponStats"] = new Dictionary<string, object?>
            {
                ["Base"] = baseStats,
                ["Recoil"] = recoil, ["Spread"] = Part("spreadModifier"), ["Aim"] = Part("aimModifier"),
                ["Regen"] = Part("regenModifier"), ["Salvage"] = Part("salvageModifier")
            };
        }
        var zeroing = JsonQuery.ObjectsOfType(node.Value, "SWeaponZeroingParams").FirstOrDefault();
        if (zeroing.ValueKind != JsonValueKind.Undefined) output["Zeroing"] = Attributes(zeroing);
        return Compact(output);
    }
    private static void NormalizeRecoil(Dictionary<string,object?> recoil)
    {
        var keep=new HashSet<string>(new[]{"DecayMultiplier","EndDecayMultiplier","FireRecoilTimeMultiplier","FireRecoilStrengthFirstMultiplier","FireRecoilStrengthMultiplier","AngleRecoilStrengthMultiplier","RandomnessMultiplier","RandomnessBackPushMultiplier","FrontalOscillationRotationMultiplier","FrontalOscillationStrengthMultiplier","FrontalOscillationDecayMultiplier","FrontalOscillationRandomnessMultiplier","AnimatedRecoilMultiplier","AimRecoilModifier"},StringComparer.Ordinal);
        foreach(var key in recoil.Keys.Where(key=>!keep.Contains(key)).ToArray())recoil.Remove(key);
        if(recoil.Remove("AimRecoilModifier",out var raw)&&raw is Dictionary<string,object?> aim){var aimKeep=new HashSet<string>(new[]{"RandomPitchMultiplier","RandomYawMultiplier","DecayMultiplier","EndDecayMultiplier","MaxMultiplier","ShotKickFirstMultiplier","ShotKickMultiplier","CurveRecoil"},StringComparer.Ordinal);foreach(var key in aim.Keys.Where(key=>!aimKeep.Contains(key)).ToArray())aim.Remove(key);if(aim.GetValueOrDefault("CurveRecoil") is Dictionary<string,object?> curve){var curveKeep=new HashSet<string>(new[]{"YawMaxDegreesModifier","PitchMaxDegreesModifier","RollMaxDegreesModifier","MaxFireTimeModifier","RecoilSmoothTimeModifier","DecayStartTimeModifier","MinDecayTimeModifier","MaxDecayTimeModifier","MinLimitsModifier","MaxLimitsModifier"},StringComparer.Ordinal);foreach(var key in curve.Keys.Where(key=>!curveKeep.Contains(key)).ToArray())curve.Remove(key);}recoil["AimRecoil"]=aim;}
    }

    private static Dictionary<string, object?>? WeaponAttachment(JsonElement entity)
    {
        var attach = ItemClassifier.AttachDefinition(entity); if (attach is null) return null;
        var subType = JsonQuery.Text(attach.Value, "SubType") ?? ""; var type = JsonQuery.Text(attach.Value, "Type") ?? "";
        string? point = subType switch { "IronSight" => "Optic", "Magazine" => "Magazine Well", "Barrel" => "Barrel", "Utility" => "Utility", "Weapon" when type == "Light" => "Utility", _ => null };
        string? itemType = point == "Optic" ? "Scope" : subType is "Magazine" or "Barrel" ? subType : null;
        var modifier = Component(entity, "SWeaponModifierComponentParams");
        var aim = modifier is null ? null : JsonQuery.DescendantProperty(modifier.Value, "aimModifier");
        var magnification = aim is null ? null : JsonQuery.Number(aim.Value, "zoomScale");
        var output = new Dictionary<string, object?> { ["ItemType"] = itemType, ["AttachmentPoint"] = point, ["Magnification"] = magnification == 1 ? null : magnification };
        var ammo = Component(entity, "SAmmoContainerComponentParams");
        if (ammo is not null) output["Magazine"] = Compact(new() { ["AmmoParamsRecord"] = AttributeValue(ammo.Value, "ammoParamsRecord"), ["InitialAmmoCount"] = JsonQuery.Number(ammo.Value, "initialAmmoCount"), ["MaxAmmoCount"] = JsonQuery.Number(ammo.Value, "maxAmmoCount") is 0 ? JsonQuery.Number(ammo.Value, "maxRestockCount") : JsonQuery.Number(ammo.Value, "maxAmmoCount"), ["MaxRestockCount"] = JsonQuery.Number(ammo.Value, "maxRestockCount") });
        if (subType == "IronSight" && modifier is not null)
        {
            var zeroing = JsonQuery.ObjectsOfType(modifier.Value, "SWeaponZeroingParams").FirstOrDefault(); var scope = JsonQuery.ObjectsOfType(modifier.Value, "SScopeAttachmentParams").FirstOrDefault();
            output["IronSight"] = Compact(new() { ["ScopeType"] = scope.ValueKind == JsonValueKind.Undefined ? null : JsonQuery.Text(scope, "scopeType"), ["DefaultRange"] = zeroing.ValueKind == JsonValueKind.Undefined ? null : JsonQuery.Number(zeroing, "defaultRange"), ["MaxRange"] = zeroing.ValueKind == JsonValueKind.Undefined ? null : JsonQuery.Number(zeroing, "maxRange"), ["RangeIncrement"] = zeroing.ValueKind == JsonValueKind.Undefined ? null : JsonQuery.Number(zeroing, "rangeIncrement"), ["AutoZeroingTime"] = zeroing.ValueKind == JsonValueKind.Undefined ? null : JsonQuery.Number(zeroing, "autoZeroingTime"), ["ZoomScale"] = aim is null ? null : JsonQuery.Number(aim.Value, "zoomScale"), ["ZoomTimeScale"] = aim is null ? null : JsonQuery.Number(aim.Value, "zoomTimeScale") });
        }
        var auxiliary = Component(entity, "SAuxiliaryWeaponActionComponentParams"); var beam = auxiliary is null ? default : JsonQuery.ObjectsOfType(auxiliary.Value, "SAuxiliaryWeaponActionBeamParams").FirstOrDefault();
        if (beam.ValueKind != JsonValueKind.Undefined) output["LaserPointer"] = Compact(new() { ["Pausable"] = NumericFlag(auxiliary!.Value, "pausable"), ["AlwaysOn"] = NumericFlag(auxiliary.Value, "alwaysOn"), ["Range"] = JsonQuery.Number(beam, "range") });
        if (subType == "Barrel") output["Barrel"] = Compact(new() { ["Type"] = "Barrel" });
        return Compact(output);
    }

    private static object? DeepValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => DeepObject(value),
        JsonValueKind.Array => value.EnumerateArray().Select(DeepValue).Where(item => item is not null).ToArray(),
        JsonValueKind.String => value.GetString(), JsonValueKind.Number when value.TryGetInt64(out var integer) => integer,
        JsonValueKind.Number => value.GetDouble(), JsonValueKind.True => 1, JsonValueKind.False => 0, _ => null
    };
    private static Dictionary<string, object?> DeepObject(JsonElement node)
    {
        var output = new Dictionary<string, object?>(); if (node.ValueKind != JsonValueKind.Object) return output;
        foreach (var property in node.EnumerateObject()) if (!property.Name.StartsWith('_')) { var value = DeepValue(property.Value); if (value is not null) output[Pascal(property.Name)] = value; }
        return output;
    }
    private static double AmmunitionDamageTotal(Dictionary<string, object?>? ammunition)
    {
        if (ammunition?.GetValueOrDefault("ImpactDamage") is not Dictionary<string, object?> impact) return 0;
        var total = impact.Values.Sum(ObjectNumber); if (ammunition.GetValueOrDefault("DetonationDamage") is Dictionary<string, object?> detonation) total += detonation.Values.Sum(ObjectNumber); return total;
    }
    private static Dictionary<string, object?>? WeaponDefensive(JsonElement entity, string type, JsonElement? ammoParams)
    {
        if (!type.Equals("WeaponDefensive", StringComparison.OrdinalIgnoreCase) || ammoParams is null) return null;
        var countermeasure = Descendants(ammoParams.Value).FirstOrDefault(value => {var t=JsonQuery.Text(value,"_Type_")??"";return t.StartsWith("CounterMeasure",StringComparison.Ordinal)&&!t.Equals("CounterMeasureProjectileParams",StringComparison.Ordinal);});
        if (countermeasure.ValueKind == JsonValueKind.Undefined) return null;
        var rawType = JsonQuery.Text(countermeasure, "_Type_") ?? ""; var resolvedType = rawType.EndsWith("Params", StringComparison.Ordinal) ? rawType[..^6] : rawType; if (resolvedType.StartsWith("CounterMeasure", StringComparison.Ordinal)) resolvedType = resolvedType[14..];
        var signatures = new Dictionary<string, object?>();
        foreach (var name in new[] { "Infrared", "Electromagnetic", "CrossSection", "Decibel" })
        {
            var start = JsonQuery.Number(countermeasure, "Start" + name); var end = JsonQuery.Number(countermeasure, "End" + name);
            if (start is not null || end is not null) signatures[name] = Compact(new() { ["Start"] = start, ["End"] = end });
        }
        var container = Component(entity, "SAmmoContainerComponentParams");
        return Compact(new() { ["Type"] = resolvedType, ["Signatures"] = signatures, ["InitialCapacity"] = container is null ? null : JsonQuery.Number(container.Value, "initialAmmoCount"), ["Capacity"] = container is null ? null : JsonQuery.Number(container.Value, "maxAmmoCount") ?? JsonQuery.Number(container.Value, "maxRestockCount") });
    }
    private static string? FireType(string? type) => type switch
    {
        "SWeaponActionFireSingleParams" => "single", "SWeaponActionFireBurstParams" => "burst",
        "SWeaponActionFireRapidParams" => "rapid", "SWeaponActionFireChargedParams" => "charged", "SWeaponActionFireBeamParams" => "beam",
        "SWeaponActionFireHealingBeamParams" => "healingbeam", "SWeaponActionFireSalvageRepairParams" => "salvage", "SWeaponActionGatheringBeamParams" => "collectionbeam", "SWeaponActionFireTractorBeamParams" => "tractorbeam", "SWeaponActionSequenceParams" => "sequence", _ => null
    };
    private static Dictionary<string, object?>? Consumable(JsonElement entity)
    {
        var node = Component(entity, "SCItemConsumableParams"); if (node is null) return null;
        var volumeNode = JsonQuery.Property(node.Value, "consumableVolume"); var volume = volumeNode is null ? 0 : JsonQuery.DescendantProperty(volumeNode.Value, "microSCU") is { ValueKind: JsonValueKind.Number } micro ? micro.GetDouble() : 0;
        return new()
        {
            ["Container"] = new Dictionary<string, object?> { ["Type"] = JsonQuery.Text(node.Value, "containerTypeTag"), ["Closed"] = JsonQuery.Boolean(node.Value, "containerClosed") ?? false, ["CanBeReclosed"] = JsonQuery.Boolean(node.Value, "canBeReclosed") ?? false, ["DiscardWhenConsumed"] = JsonQuery.Boolean(node.Value, "discardWhenConsumed") ?? false },
            ["Consumption"] = new Dictionary<string, object?> { ["Volume"] = volume, ["OneShotConsume"] = JsonQuery.Boolean(node.Value, "oneShotConsume") ?? false }
        };
    }
    private static Dictionary<string, object?>? Ifcs(JsonElement entity)
    {
        var node = Component(entity, "IFCSParams"); if (node is null) return null; var output = Attributes(node, ["pitchYawLimiterType", "linearLimiterType", "thrusterImbalanceMessage", "intoxicationModifierRef"]) ?? [];
        var angular = JsonQuery.Property(node.Value, "maxAngularVelocity"); var afterburner = JsonQuery.Property(node.Value, "afterburner"); var afterburnerNew = JsonQuery.Property(node.Value, "afterburnerNew");
        var multiplier = afterburner is null ? null : JsonQuery.Property(afterburner.Value, "afterburnAngVelocityMultiplier");
        var pitch = angular is null ? null : JsonQuery.Number(angular.Value, "x"); var roll = angular is null ? null : JsonQuery.Number(angular.Value, "y"); var yaw = angular is null ? null : JsonQuery.Number(angular.Value, "z");
        output["Pitch"] = pitch; output["Yaw"] = yaw; output["Roll"] = roll;
        output["PitchBoosted"] = pitch is null ? null : Math.Round(pitch.Value * (multiplier is null ? 1 : JsonQuery.Number(multiplier.Value, "x") ?? 1));
        output["RollBoosted"] = roll is null ? null : Math.Round(roll.Value * (multiplier is null ? 1 : JsonQuery.Number(multiplier.Value, "y") ?? 1));
        output["YawBoosted"] = yaw is null ? null : Math.Round(yaw.Value * (multiplier is null ? 1 : JsonQuery.Number(multiplier.Value, "z") ?? 1));
        output["Afterburner"] = Afterburner(afterburner); output["AfterburnerNew"] = Afterburner(afterburnerNew);
        var gravlev = Component(entity, "GravlevParams"); output["Gravlev"] = gravlev is null ? null : Attributes(JsonQuery.Property(gravlev.Value, "handling"));
        var noFuel = JsonQuery.Property(node.Value, "noFuelParams"); var legacy = JsonQuery.Property(node.Value, "noFuelParamsLegacy");
        if (noFuel is not null || legacy is not null) output["NoFuelParams"] = new Dictionary<string, object?> { ["LinearAccelerationModifier"] = noFuel is null ? null : JsonQuery.Number(noFuel.Value, "linearAccelerationModifier") ?? (legacy is null ? null : JsonQuery.Number(legacy.Value, "linearAccelerationModifier")), ["AngularAccelerationModifier"] = noFuel is null ? null : JsonQuery.Number(noFuel.Value, "angularAccelerationModifier") ?? (legacy is null ? null : JsonQuery.Number(legacy.Value, "angularAccelerationModifier")), ["AngularVelocityModifier"] = noFuel is null ? null : JsonQuery.Number(noFuel.Value, "angularVelocityModifier") ?? (legacy is null ? null : JsonQuery.Number(legacy.Value, "angularVelocityModifier")), ["LegacyMaxSpeed"] = legacy is null ? null : JsonQuery.Number(legacy.Value, "linearMaxSpeed") };
        return output;
    }
    private static Dictionary<string, object?>? Afterburner(JsonElement? node)
    {
        if (node is null) return null; var output = Attributes(node, ["capacitorAssignmentInputOutputRegen", "capacitorAssignmentInputOutputRegenNavMode", "capacitorAssignmentInputOutputUsage"]) ?? [];
        Dictionary<string, object?>? Vector(string property, string x = "x", string y = "y", string z = "z") { var value = JsonQuery.Property(node.Value, property); return value is null ? null : new() { [x] = JsonQuery.Number(value.Value, "x"), [y] = JsonQuery.Number(value.Value, "y"), [z] = JsonQuery.Number(value.Value, "z") }; }
        output["AccelerationMultiplierPositive"] = Vector("afterburnAccelMultiplierPositive"); output["AccelerationMultiplierNegative"] = Vector("afterburnAccelMultiplierNegative"); output["AngularMultiplier"] = Vector("afterburnAngVelocityMultiplier", "Pitch", "Roll", "Yaw"); output["AngularAccelerationMultiplier"] = Vector("afterburnAngAccelMultiplier", "Pitch", "Roll", "Yaw");
        var maximum = JsonQuery.Number(node.Value, "capacitorMax") ?? 0; var regen = JsonQuery.Number(node.Value, "capacitorRegenPerSec") ?? 0; var delay = JsonQuery.Number(node.Value, "capacitorRegenDelayAfterUse") ?? 0; if (regen > 0) output["RegenTime"] = Math.Round(delay + maximum / regen, 1); return output;
    }
    private static Dictionary<string, object?>? Radar(JsonElement entity)
    {
        var node = Component(entity, "SCItemRadarComponentParams"); if (node is null) return null;
        var signatures = JsonQuery.Property(node.Value, "signatureDetection"); var values = signatures is { ValueKind: JsonValueKind.Array } ? signatures.Value.EnumerateArray().ToArray() : [];
        Dictionary<string, object?> Columns(string property)
        {
            var labels = new[] { ("IR", 0), ("CS", 2), ("EM", 1), ("RS", 4), ("dB", 3) };
            return labels.ToDictionary(pair => pair.Item1, pair => (object?)(pair.Item2 < values.Length ? JsonQuery.Number(values[pair.Item2], property) : null));
        }
        var raw = values.Select(value => (object)new Dictionary<string, object?> { ["Sensitivity"] = JsonQuery.Number(value, "sensitivity"), ["Piercing"] = JsonQuery.Number(value, "piercing"), ["PermitPassiveDetection"] = NumericFlag(value, "permitPassiveDetection"), ["PermitActiveDetection"] = NumericFlag(value, "permitActiveDetection") }).ToArray();
        var ping = JsonQuery.Property(node.Value, "pingProperties"); var aim = JsonQuery.Property(node.Value, "aimAssist");
        var sensitivityModifier = JsonQuery.ObjectsOfType(node.Value, "SCItemRadarSensitivityModifier").FirstOrDefault(); var addition = sensitivityModifier.ValueKind == JsonValueKind.Undefined ? null : JsonQuery.Number(sensitivityModifier, "sensitivityAddition");
        var ground = addition is null ? null : new[] { "IR", "CS", "EM", "RS", "dB" }.ToDictionary(key => key, key => (object?)(1 + addition.Value));
        return new() { ["Cooldown"] = ping is null ? null : JsonQuery.Number(ping.Value, "cooldownTime"), ["Sensitivity"] = Columns("sensitivity"), ["GroundVehicleDetectionSensitivity"] = ground, ["Piercing"] = Columns("piercing"), ["GroundVehicleSensitivityAddition"] = addition, ["SignatureDetection"] = raw, ["AimAssist"] = aim is null ? null : Attributes(aim) };
    }
    private static Dictionary<string, object?>? Turret(JsonElement entity)
    {
        var node = Component(entity, "SCItemTurretParams"); if (node is null) return null; var output = Attributes(node, ["toggleTurretPositionInteraction", "defaultMovementTag", "recenterIfUnused", "healthModifierRecord", "switchToCachedOperatorModeOnExit", "operatorModeOnEnter", "jointConvergence", "intoxicationModifierRef", "hudParamsOverride", "autoDeployHelmetTargetingMode"]) ?? [];
        var movementsNode = JsonQuery.Property(node.Value, "movementList"); var movements = new List<object>();
        if (movementsNode is not null) foreach (var movement in DirectChildren(movementsNode.Value))
        {
            var entry = Attributes(movement, ["movementTag"]) ?? [];
            foreach (var (key, property) in new[] { ("PitchAxis", "pitchAxis"), ("YawAxis", "yawAxis"), ("RollAxis", "rollAxis") })
            {
                var axisRoot = JsonQuery.Property(movement, property); if (axisRoot is null) continue; var axis = JsonQuery.ObjectsOfType(axisRoot.Value, "SCItemTurretJointMovementAxisParams").FirstOrDefault(); if (axis.ValueKind == JsonValueKind.Undefined) continue;
                var data = Attributes(axis, ["enableIKRotationalSpeed", "rotateStartedAudioCooldown", "rotateStoppedAudioCooldown", "rotationDirectionChangedAudioCooldown", "rotationSpeedAudioAveragingFrames", "minMovementAngleForAudio"]) ?? [];
                if (JsonQuery.Number(axis, "acceleration_timeToFullSpeed") is { } acceleration) data["AccelerationTimeToFullSpeed"] = acceleration;
                if (JsonQuery.Number(axis, "jerk_timeToFullAcceleration") is { } jerk) data["JerkTimeToFullAcceleration"] = jerk;
                var limits = JsonQuery.Property(axis, "angleLimits"); if (limits is not null)
                {
                    IEnumerable<JsonElement> limitEntries = JsonQuery.Text(limits.Value, "_Type_") is not null ? [limits.Value] : DirectChildren(limits.Value);
                    data["AngleLimits"] = limitEntries.Select(value => { var limit = Attributes(value) ?? []; if (JsonQuery.Text(value, "relative_jointName") is { } relative) limit["RelativeJointName"] = relative; return (object?)limit; }).ToArray();
                }
                entry[key] = data;
            }
            movements.Add(entry);
        }
        if (movements.Count > 0) output["MovementList"] = movements.ToArray(); output["ForceAlignSubgimbalsDuringPipAiming"] = JsonQuery.Boolean(node.Value, "forceAlignSubgimbalsDuringPipAiming") ?? false; return output;
    }
    private static Dictionary<string, object?>? QuantumInterdictionGenerator(JsonElement entity)
    {
        var node = Component(entity, "SCItemQuantumInterdictionGeneratorParams"); if (node is null) return null; var output = Attributes(node, ["mainDeviceSwitchOn", "mainDeviceSwitchOff"]) ?? [];
        var jammer = JsonQuery.ObjectsOfType(node.Value, "SCItemQuantumJammerParams").FirstOrDefault(); var pulse = JsonQuery.ObjectsOfType(node.Value, "SCItemQuantumInterdictionPulseParams").FirstOrDefault();
        output["JammingRange"] = jammer.ValueKind == JsonValueKind.Undefined ? null : JsonQuery.Number(jammer, "jammerRange"); output["InterdictionRange"] = pulse.ValueKind == JsonValueKind.Undefined ? null : JsonQuery.Number(pulse, "radiusMeters"); output["Jammer"] = jammer.ValueKind == JsonValueKind.Undefined ? null : Attributes(jammer);
        if (pulse.ValueKind != JsonValueKind.Undefined) { var pulseOutput = Attributes(pulse) ?? []; if (JsonQuery.Number(pulse, "activationPhaseDuration_seconds") is { } duration) pulseOutput["ActivationPhaseDurationSeconds"] = duration; output["Pulse"] = pulseOutput; }
        return output;
    }
    private static Dictionary<string, object?>? TractorBeam(JsonElement entity)
    {
        var beam = JsonQuery.ObjectsOfType(entity, "SWeaponActionFireTractorBeamParams").FirstOrDefault(); if (beam.ValueKind == JsonValueKind.Undefined) return null;
        var output = Attributes(beam) ?? []; foreach (var name in new[] { "allowScrollingIntoBreakingRange", "shouldFireInHangars", "shouldTractorSelf" }) if (JsonQuery.Boolean(beam, name) is { } flag) output[Pascal(name)] = flag; foreach (var (key, name) in new[] { ("Input", "inputParams"), ("Movement", "movementParams"), ("AttachDetach", "attachDetachParams"), ("Rotation", "rotationParams"), ("Grapple", "grappleParams"), ("Vehicle", "vehicleParams"), ("MultiTractor", "multitractorParams"), ("BeamStrength", "beamStrengthValues") }) output[key] = Attributes(JsonQuery.Property(beam, name));
        var attachDetach = JsonQuery.Property(beam, "attachDetachParams"); if (attachDetach is not null) output["CargoModeOverride"] = Attributes(JsonQuery.Property(attachDetach.Value, "cargoModeOverrideParams"));
        var towing = JsonQuery.ObjectsOfType(beam, "SWeaponActionFireTractorBeamTowingParams").FirstOrDefault(); if (towing.ValueKind != JsonValueKind.Undefined) output["Towing"] = Attributes(towing);
        return output;
    }
    private static Dictionary<string, object?>? SalvageModifier(JsonElement entity)
    {
        var component = Component(entity, "EntityComponentAttachableModifierParams"); if (component is null) return null; var node = JsonQuery.DescendantProperty(component.Value, "salvageModifier"); return node is null ? null : new() { ["SalvageSpeedMultiplier"] = JsonQuery.Number(node.Value, "salvageSpeedMultiplier"), ["RadiusMultiplier"] = JsonQuery.Number(node.Value, "radiusMultiplier"), ["ExtractionEfficiency"] = JsonQuery.Number(node.Value, "extractionEfficiency") };
    }
    private static Dictionary<string, object?>? Missile(JsonElement entity, string componentName)
    {
        var node = Component(entity, componentName); if (node is null) return null; var output = Attributes(node, ["maxArmableOverride", "dragAreaRadius", "centreOfPressureOffsetY", "maxAltitudeForAudioRtpc"]) ?? [];
        var explosion = JsonQuery.Property(node.Value, "explosionParams"); var damage = explosion is null ? null : AmmoDamage(JsonQuery.Property(explosion.Value, "damage")); output["Damage"] = damage; output["DamageTotal"] = damage?.Values.Sum(ObjectNumber); output["ExplosionRadius"] = explosion is null ? null : new Dictionary<string, object?> { ["Minimum"] = JsonQuery.Number(explosion.Value, "minRadius"), ["Maximum"] = JsonQuery.Number(explosion.Value, "maxRadius") };
        var guidance = JsonQuery.Property(node.Value, "GCSParams");
        if (guidance is not null)
        {
            var gcs = Attributes(guidance) ?? [];
            foreach (var (prefix, property) in new[] { ("Boost", "boostPhase"), ("Intercept", "interceptPhase"), ("Terminal", "terminalPhase") })
            {
                var phase = JsonQuery.Property(guidance.Value, property); if (phase is null) continue;
                gcs[prefix + "Speed"] = JsonQuery.Number(phase.Value, "angularSpeed");
                gcs[prefix + "RotationAcceleration"] = JsonQuery.Number(phase.Value, "maxRotationAccel");
            }
            output["GCS"] = Compact(gcs);
            var speed = JsonQuery.Number(guidance.Value, "linearSpeed"); var lifetime = JsonQuery.Number(node.Value, "maxLifetime");
            if (speed is not null && lifetime is not null) output["Distance"] = Math.Round(speed.Value * lifetime.Value, 2);
        }
        var targeting = JsonQuery.Property(node.Value, "targetingParams"); if (targeting is not null) output["Targeting"] = Attributes(targeting);
        if (componentName == "SCItemBombParams" && !output.ContainsKey("Distance")) output["Distance"] = 0d;
        var cluster = JsonQuery.Property(node.Value, "clusterParams"); output["IsCluster"] = cluster is { ValueKind: not JsonValueKind.Null };
        if (cluster is { ValueKind: not JsonValueKind.Null }) output["Cluster"] = Attributes(cluster);
        return output;
    }
    private static Dictionary<string, object?>? Explosive(JsonElement entity, string componentName)
    {
        var node = Component(entity, componentName); if (node is null) return null; var explosion = JsonQuery.DescendantProperty(node.Value, "explosionParams");
        if (explosion is null) { var typed = JsonQuery.ObjectsOfType(entity, "ExplosionParams").FirstOrDefault(); if (typed.ValueKind == JsonValueKind.Undefined) typed = JsonQuery.ObjectsOfType(entity, "SExplosionParams").FirstOrDefault(); if (typed.ValueKind != JsonValueKind.Undefined) explosion = typed; }
        if (explosion is null) return null; var damage = AmmoDamage(JsonQuery.Property(explosion.Value, "damage")); var values = damage?.Values.Select(ObjectNumber).ToArray() ?? []; var maximum = damage?.OrderByDescending(pair => ObjectNumber(pair.Value)).FirstOrDefault();
        return new() { ["AreaOfEffect"] = JsonQuery.Number(explosion.Value, "maxRadius") ?? JsonQuery.Number(explosion.Value, "maxPhysRadius"), ["MinAreaOfEffect"] = JsonQuery.Number(explosion.Value, "minRadius"), ["DamageType"] = maximum?.Key ?? JsonQuery.Text(explosion.Value, "hitType"), ["Damage"] = values.Sum() };
    }
    private static Dictionary<string, object?>? SensorMine(JsonElement entity)
    {
        var mine = Component(entity, "SSensorMineComponentParams"); if (mine is null) return null; var output = Explosive(entity, "SHealthComponentParams") ?? []; var laser = JsonQuery.ObjectsOfType(mine.Value, "SSensorMineLaserTrigger").FirstOrDefault(); if (laser.ValueKind != JsonValueKind.Undefined) output["LaserLength"] = JsonQuery.Number(laser, "LaserLength"); return output;
    }

    private static Dictionary<string, object?>? HackingChip(JsonElement entity, string type)
    {
        var attach = ItemClassifier.AttachDefinition(entity);
        var subType = attach is null ? null : JsonQuery.Text(attach.Value, "SubType");
        if (!type.Equals("RemovableChip", StringComparison.OrdinalIgnoreCase) &&
            !(type.Equals("FPS_Consumable", StringComparison.OrdinalIgnoreCase) && string.Equals(subType, "Hacking", StringComparison.OrdinalIgnoreCase))) return null;
        var chip = Component(entity, "HackingChipParams");
        var removable = Component(entity, "RemovableChipParams");
        object? FindValue(string name)
        {
            if (removable is null) return null;
            foreach (var node in Descendants(removable.Value))
                if (string.Equals(JsonQuery.Text(node, "name"), name, StringComparison.OrdinalIgnoreCase))
                    return JsonQuery.Property(node, "value") is { } value ? Scalar(value) : null;
            return null;
        }
        var tags = attach is null ? [] : ItemClassifier.Tags(attach.Value);
        return Compact(new()
        {
            ["MaxCharges"] = chip is null ? FindValue("maxCharges") : JsonQuery.Number(chip.Value, "maxCharges") ?? ObjectNumber(FindValue("maxCharges")),
            ["DurationMultiplier"] = FindValue("Duration"),
            ["ErrorChance"] = FindValue("ErrorChance") ?? (chip is null ? null : JsonQuery.Number(chip.Value, "errorChance")),
            ["AccessTag"] = tags.Length == 0 ? null : string.Join(' ', tags)
        });
    }

    private static Dictionary<string, object?>? MiningLaser(JsonElement entity)
    {
        var laser = Component(entity, "SEntityComponentMiningLaserParams");
        if (laser is null) return null;
        var result = Attributes(laser, ["globalParams"]) ?? new();
        var filter = JsonQuery.DescendantProperty(laser.Value, "filterModifier");
        var modifiers = new Dictionary<string, object?>
        {
            ["AllChargeRates"] = filter is null ? null : JsonQuery.Number(filter.Value, "value"),
            ["InertMaterials"] = filter is null ? null : -(JsonQuery.Number(filter.Value, "value") ?? 0)
        };
        result["UsesPowerThrottle"] = JsonQuery.Number(laser.Value, "usesPowerThrottle") ?? NumericFlag(laser.Value, "usesPowerThrottle");
        result["Modifiers"] = Compact(modifiers);
        return Compact(result);
    }

    private static Dictionary<string, object?>? MiningModule(JsonElement entity)
    {
        var component = Component(entity, "EntityComponentAttachableModifierParams");
        if (component is null) return null;
        var lifetime = JsonQuery.DescendantProperty(component.Value, "lifetime");
        var laser = JsonQuery.DescendantProperty(component.Value, "MiningLaserModifier");
        var filter = JsonQuery.DescendantProperty(component.Value, "filterParams");
        var visibleWeapon = JsonQuery.ObjectsOfType(component.Value, "ItemWeaponModifiersParams").FirstOrDefault(node => JsonQuery.Boolean(node, "showInUI") == true);
        var weaponStats = visibleWeapon.ValueKind == JsonValueKind.Undefined ? null : JsonQuery.DescendantProperty(visibleWeapon, "weaponStats");
        double? Modifier(JsonElement? root, string property)
        {
            if (root is null) return null; var node = JsonQuery.DescendantProperty(root.Value, property); if (node is null) return null;
            return JsonQuery.Number(node.Value, "value") ?? (node.Value.ValueKind == JsonValueKind.Number ? node.Value.GetDouble() : null);
        }
        var damageMultiplier = weaponStats is null ? null : JsonQuery.Number(weaponStats.Value, "damageMultiplier");
        var modifiers = Compact(new()
        {
            ["AllChargeRates"] = Modifier(filter, "filterModifier"), ["ClusterFactor"] = Modifier(laser, "clusterFactorModifier"),
            ["DamageMultiplier"] = damageMultiplier, ["DamageMultiplierChange"] = damageMultiplier is null ? null : Math.Round(damageMultiplier.Value - 1, 2),
            ["Instability"] = Modifier(laser, "laserInstability"), ["OptimalChargeRate"] = Modifier(laser, "optimalChargeWindowRateModifier"),
            ["OptimalChargeWindow"] = Modifier(laser, "optimalChargeWindowSizeModifier"), ["OverchargeRate"] = Modifier(laser, "catastrophicChargeWindowRateModifier"),
            ["Resistance"] = Modifier(laser, "resistanceModifier"), ["ShatterDamage"] = Modifier(laser, "shatterdamageModifier"),
            ["InertMaterials"] = Modifier(filter, "filterModifier"), ["Extract"] = Modifier(laser, "filterModifier")
        });
        return Compact(new()
        {
            ["Type"] = lifetime is null ? "Passive" : "Active",
            ["Charges"] = JsonQuery.Number(component.Value, "charges"),
            ["Lifetime"] = lifetime is null ? null : Scalar(lifetime.Value),
            ["Modifiers"] = modifiers.Count == 0 ? null : modifiers
        });
    }
    private static Dictionary<string, object?>? QuantumDrive(JsonElement entity)
    {
        var node = Component(entity, "SCItemQuantumDriveParams");
        if (node is null) return null;
        var output = Attributes(node, ["tracePoint"]) ?? [];
        var rawRequirement = JsonQuery.Number(node.Value, "quantumFuelRequirement");
        output["FuelRate"] = rawRequirement / 1e6;
        var standard = JsonQuery.Property(node.Value, "params");
        var spline = JsonQuery.Property(node.Value, "splineJumpParams");
        output["StandardJump"] = Attributes(standard);
        output["SplineJump"] = Attributes(spline);
        output["Heat"] = QuantumHeat(JsonQuery.Property(node.Value, "heatParams"));
        output["Boost"] = Attributes(JsonQuery.Property(node.Value, "quantumBoostParams"));
        var consumption = QuantumFuelConsumption(entity) ?? (rawRequirement is > 0 ? rawRequirement : null);
        output["FuelConsumptionSCUPerGM"] = consumption;
        var speed = standard is null ? null : JsonQuery.Number(standard.Value, "driveSpeed");
        output["FuelEfficiencyGMPerSCU"] = consumption is > 0 && speed is > 0 ? Math.Round(speed.Value / 1_000_000_000d / (consumption.Value * 10d), 2) : null;
        output["FuelRequirement10GM"] = consumption is null ? null : Math.Round(consumption.Value * 10d, 2);
        var seconds = standard is null ? null : QuantumTravelSeconds(standard.Value, 10d);
        output["TravelTime10GMSeconds"] = seconds is null ? null : Math.Round(seconds.Value);
        output["TravelTime10GM"] = seconds is null ? null : FormatDuration(seconds.Value);
        return output;
    }
    private static Dictionary<string, object?>? QuantumHeat(JsonElement? node) => node is null ? null : new()
    {
        ["PreRampUpThermalEnergyDraw"] = JsonQuery.Number(node.Value, "preRampUpThermalEnergyDraw"),
        ["RampUpThermalEnergyDraw"] = JsonQuery.Number(node.Value, "rampUpThermalEnergyDraw"),
        ["InFlightThermalEnergyDraw"] = JsonQuery.Number(node.Value, "inFlightThermalEnergyDraw"),
        ["RampDownThermalEnergyDraw"] = JsonQuery.Number(node.Value, "rampDownThermalEnergyDraw"),
        ["PostRampDownThermalEnergyDraw"] = JsonQuery.Number(node.Value, "postRampDownThermalEnergyDraw")
    };
    private static double? QuantumFuelConsumption(JsonElement entity)
    {
        foreach (var consumption in JsonQuery.ObjectsOfType(entity, "ItemResourceDeltaConsumption"))
        {
            foreach (var node in Descendants(consumption))
            {
                if (!string.Equals(JsonQuery.Text(node, "resource"), "QuantumFuel", StringComparison.OrdinalIgnoreCase)) continue;
                var micro = JsonQuery.DescendantProperty(node, "microResourceUnits");
                if (micro is { ValueKind: JsonValueKind.Number }) return micro.Value.GetDouble() / 1000d;
            }
        }
        return null;
    }
    private static IEnumerable<JsonElement> Descendants(JsonElement node)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            yield return node;
            foreach (var property in node.EnumerateObject()) foreach (var child in Descendants(property.Value)) yield return child;
        }
        else if (node.ValueKind == JsonValueKind.Array) foreach (var value in node.EnumerateArray()) foreach (var child in Descendants(value)) yield return child;
    }
    private static double? QuantumTravelSeconds(JsonElement jump, double distanceGm)
    {
        var vmax = JsonQuery.Number(jump, "driveSpeed") ?? 0; var a1 = JsonQuery.Number(jump, "stageOneAccelRate") ?? 0; var a2 = JsonQuery.Number(jump, "stageTwoAccelRate") ?? 0;
        if (distanceGm <= 0) return 0; if (vmax <= 0 || a1 <= 0 || a2 <= 0) return null;
        var distance = distanceGm * 1_000_000_000d; var rampTime = 2 * vmax / (a1 + a2);
        var sum = a1 + a2; var rampDistance = 2 * vmax * vmax / (sum * sum) * ((a2 - a1) / 3d + a1);
        if (distance >= 2 * rampDistance) return 2 * rampTime + (distance - 2 * rampDistance) / vmax;
        var target = distance / 2d; var low = 0d; var high = rampTime;
        for (var index = 0; index < 60; index++) { var middle = (low + high) / 2d; var traveled = .5 * a1 * middle * middle + (a2 - a1) * middle * middle * middle / (6 * rampTime); if (traveled < target) low = middle; else high = middle; }
        return (low + high) / 2d;
    }
    private static string? FormatDuration(double seconds)
    {
        var total = (int)Math.Floor(seconds); if (total < 0) return null;
        var hours = total / 3600; var minutes = total % 3600 / 60; var remainder = total % 60;
        return hours > 0 ? $"{hours}:{minutes:00}:{remainder:00}" : $"{minutes}:{remainder:00}";
    }
    private static Dictionary<string, object?>? FuelTank(JsonElement entity)
    {
        var container = Component(entity, "ResourceContainer"); if (container is null) return null; var capacity = JsonQuery.Property(container.Value, "capacity"); var tank = Component(entity, "SCItemFuelTankParams");
        return new() { ["Capacity"] = CargoVolume(capacity) ?? 0, ["HydrogenMaxFlowMultiplier"] = tank is null ? 1 : JsonQuery.Number(tank.Value, "hydrogenMaxFlowMultiplier") ?? 1, ["QuantumMaxFlowMultiplier"] = tank is null ? 1 : JsonQuery.Number(tank.Value, "quantumMaxFlowMultiplier") ?? 1 };
    }
    private static Dictionary<string, object?>? Helmet(JsonElement? node) => node is null ? null : new() { ["AtmosphereCapacity"] = JsonQuery.Number(node.Value, "atmosphereCapacity"), ["PunctureMaxArea"] = JsonQuery.Number(node.Value, "punctureMaxArea"), ["PunctureMaxNumber"] = JsonQuery.Number(node.Value, "punctureMaxNumber") };
    private static Dictionary<string, object?>? TemperatureResistance(JsonElement entity)
    {
        var clothing = Component(entity, "SCItemClothingParams"); var node = clothing is null ? null : JsonQuery.Property(clothing.Value, "TemperatureResistance"); return node is null ? null : new() { ["Minimum"] = JsonQuery.Number(node.Value, "MinResistance"), ["Maximum"] = JsonQuery.Number(node.Value, "MaxResistance") };
    }
    private static Dictionary<string, object?>? RadiationResistance(JsonElement entity)
    {
        var clothing = Component(entity, "SCItemClothingParams"); var node = clothing is null ? null : JsonQuery.Property(clothing.Value, "RadiationResistance"); return node is null ? null : new() { ["MaximumRadiationCapacity"] = JsonQuery.Number(node.Value, "MaximumRadiationCapacity"), ["RadiationDissipationRate"] = JsonQuery.Number(node.Value, "RadiationDissipationRate") };
    }
    private static Dictionary<string, object?>? PowerPlant(JsonElement entity)
    {
        var component = Component(entity, "ItemResourceComponentParams"); if (component is null) return null; var units = JsonQuery.DescendantProperty(component.Value, "units"); if (units is not { ValueKind: JsonValueKind.Number }) return null; var generation = units.Value.GetDouble(); return new() { ["Output"] = generation, ["Generation"] = generation };
    }
    private static Dictionary<string, object?>? ResourceContainer(JsonElement entity)
    {
        var node = Component(entity, "ResourceContainer"); if (node is null) return null;
        var capacity = JsonQuery.Property(node.Value, "capacity");
        var output = new Dictionary<string, object?>
        {
            ["Mass"] = JsonQuery.Number(node.Value, "mass"), ["Immutable"] = JsonQuery.Boolean(node.Value, "immutable"),
            ["DefaultFillFraction"] = JsonQuery.Number(node.Value, "defaultCompositionFillFactor"),
            ["Capacity"] = ResourceCapacity(capacity),
            ["InclusiveResources"] = ReferenceValues(JsonQuery.Property(node.Value, "inclusiveResources")),
            ["ExclusiveResources"] = ReferenceValues(JsonQuery.Property(node.Value, "exclusiveResources")),
            ["InclusiveGroups"] = ReferenceValues(JsonQuery.Property(node.Value, "inclusiveGroups")),
            ["ExclusiveGroups"] = ReferenceValues(JsonQuery.Property(node.Value, "exclusiveGroups")),
            ["DefaultComposition"] = Composition(JsonQuery.Property(node.Value, "defaultComposition"))
        };
        return output;
    }
    private static Dictionary<string, object?>? ResourceCapacity(JsonElement? capacity)
    {
        if (capacity is null) return null;
        foreach (var type in new[] { "SStandardCargoUnit", "SCentiCargoUnit", "SMicroCargoUnit" })
        {
            var unit = JsonQuery.ObjectsOfType(capacity.Value, type).FirstOrDefault(); if (unit.ValueKind == JsonValueKind.Undefined) continue;
            var value = JsonQuery.Number(unit, "standardCargoUnits") ?? JsonQuery.Number(unit, "centiSCU") ?? JsonQuery.Number(unit, "microSCU");
            return new() { ["Unit"] = type, ["Value"] = value, ["UnitName"] = type == "SStandardCargoUnit" ? "SCU" : type == "SCentiCargoUnit" ? "cSCU" : "\u00b5SCU", ["SCU"] = CargoVolume(capacity) };
        }
        return null;
    }
    private static object[] ReferenceValues(JsonElement? node)
    {
        if (node is null) return []; var values = new List<object>();
        IEnumerable<JsonElement> children = node.Value.ValueKind == JsonValueKind.Array ? node.Value.EnumerateArray() : node.Value.ValueKind == JsonValueKind.Object ? node.Value.EnumerateObject().Select(property => property.Value) : [];
        foreach (var child in children) { if (child.ValueKind == JsonValueKind.Null) { values.Add("00000000-0000-0000-0000-000000000000"); continue; } var value = child.ValueKind == JsonValueKind.String ? child.GetString() : JsonQuery.Text(child, "value") ?? JsonQuery.Text(child, "_RecordId_"); if (!string.IsNullOrWhiteSpace(value)) values.Add(value); }
        return values.Distinct().ToArray();
    }
    private static object[] Composition(JsonElement? node)
    {
        if (node is null) return []; var values = new List<object>();
        IEnumerable<JsonElement> children = node.Value.ValueKind == JsonValueKind.Array ? node.Value.EnumerateArray() : node.Value.ValueKind == JsonValueKind.Object ? node.Value.EnumerateObject().Select(property => property.Value) : [];
        foreach (var child in children) { var entryNode = JsonQuery.Property(child, "entry"); var entry = entryNode is null ? null : entryNode.Value.ValueKind == JsonValueKind.String ? entryNode.Value.GetString() : JsonQuery.Text(entryNode.Value, "_RecordId_") ?? JsonQuery.Text(entryNode.Value, "value"); if (entry is not null) values.Add(new Dictionary<string, object?> { ["Entry"] = entry, ["Weight"] = JsonQuery.Number(child, "weight") }); }
        return values.ToArray();
    }
    private static Dictionary<string, object?>? Temperature(JsonElement entity)
    {
        var rigid = Component(entity, "SEntityRigidPhysicsControllerParams"); var node = rigid is null ? null : JsonQuery.Property(rigid.Value, "temperature");
        if (node is null || JsonQuery.Boolean(node.Value, "enable") == false) return null;
        var output = Attributes(node) ?? []; var signature = JsonQuery.Property(node.Value, "signatureParams"); var resource = JsonQuery.Property(node.Value, "itemResourceParams");
        output["CoolingEqualizationMultiplier"] = JsonQuery.DescendantProperty(node.Value, "coolingEqualizationMultiplier") is { ValueKind: JsonValueKind.Number } cooling ? cooling.GetDouble() : null;
        output["SignatureParams"] = Attributes(signature); output["ItemResourceParams"] = Attributes(resource);
        var calculated = new Dictionary<string, object?> { ["Unit"] = "C" };
        void AddTemperature(string key, JsonElement? source, string property) { if (source is null) return; var value = JsonQuery.Number(source.Value, property); if (value is not null) calculated[key] = PhpRound(value.Value > 200 ? value.Value - 273.15 : value.Value, 1); }
        AddTemperature("CoolingThreshold", resource, "minCoolingTemperature"); AddTemperature("IrThreshold", signature, "minimumTemperatureForIR"); AddTemperature("Overheat", resource, "overheatWarningTemperature"); AddTemperature("Maximum", resource, "overheatTemperature"); AddTemperature("Recovery", resource, "overheatRecoveryTemperature");
        if (calculated.Count > 1) output["Calculated"] = calculated; return output;
    }
    private static Dictionary<string, object?>? Thruster(JsonElement entity)
    {
        var node = Component(entity, "SCItemThrusterParams"); if (node is null) return null; var output = Attributes(node, ["nozzleAnimation", "thrusterAnimDriver"]) ?? [];
        var legacy = JsonQuery.Number(node.Value, "fuelBurnRatePer10KNewton"); var standard = JsonQuery.DescendantProperty(node.Value, "standardResourceUnits") is { ValueKind: JsonValueKind.Number } rate ? rate.GetDouble() : (double?)null;
        output["BurnRatePerMN"] = (standard ?? legacy) * 100; output["BurnRatePerMNStandardResourceUnits"] = standard * 100; output["BurnRatePerMNMicroUnits"] = standard is null ? null : Math.Round(standard.Value * 100 * 1_000_000, 9); output["NoFuelThresholdRatio"] = JsonQuery.Number(node.Value, "noFuelThresholdRatio") ?? 0; return output;
    }
    private static Dictionary<string, object?>? Seat(JsonElement entity)
    {
        var node = Component(entity, "SCItemSeatParams"); if (node is null) return null;
        var output = new Dictionary<string, object?> { ["SeatType"] = JsonQuery.Text(node.Value, "seatType"), ["Yaw"] = MinMax(node.Value, "minYaw", "maxYaw"), ["Pitch"] = MinMax(node.Value, "minPitch", "maxPitch"), ["SetYawPitchLimits"] = JsonQuery.Boolean(node.Value, "setYawPitchLimits") };
        var eject = JsonQuery.ObjectsOfType(node.Value, "SCItemSeatEjectParams").FirstOrDefault(); if (eject.ValueKind != JsonValueKind.Undefined && JsonQuery.DescendantProperty(eject, "ejectionInteraction") is not null) { output["HasEjection"] = true; output["Ejection"] = Attributes(eject, ["__type", "__polymorphicType"]); }
        output["ActorAttachment"] = Attributes(JsonQuery.Property(node.Value, "actorAttachment"));
        var dashboard = Component(entity, "SCItemSeatDashboardParams");
        if (dashboard is not null) output["Dashboard"] = new Dictionary<string, object?> { ["PowerForObservedItemsToggle"] = AttributeValue(dashboard.Value, "canTogglePowerForObservedItems"), ["LightAmplificationToggle"] = AttributeValue(dashboard.Value, "canToggleLightAmplification") };
        return output;
    }
    private static Dictionary<string, object?>? FlightController(JsonElement entity)
    {
        var node = Component(entity, "SCItemFlightControllerParams"); if (node is null) return null;
        var recall = JsonQuery.ObjectsOfType(node.Value, "ShipRecallParams").FirstOrDefault();
        return new() { ["RecallParams"] = recall.ValueKind == JsonValueKind.Undefined ? null : Attributes(recall, ["AIModuleTag"]), ["CollisionDetection"] = Attributes(JsonQuery.Property(node.Value, "collisionDetection")) };
    }
    private static Dictionary<string, object?>? MissileRack(JsonElement entity, string type)
    {
        var attach = ItemClassifier.AttachDefinition(entity); if (!type.Equals("MissileLauncher", StringComparison.OrdinalIgnoreCase) || attach is null || !string.Equals(JsonQuery.Text(attach.Value, "SubType"), "MissileRack", StringComparison.OrdinalIgnoreCase)) return null;
        var container = Component(entity, "SItemPortContainerComponentParams"); var ports = container is null ? null : JsonQuery.Property(container.Value, "Ports"); if (ports is null || ports.Value.ValueKind != JsonValueKind.Array) return null;
        var definitions = ports.Value.EnumerateArray().Where(port => JsonQuery.Text(port, "_Type_") == "SItemPortDef").ToArray();
        return new() { ["MissileCount"] = definitions.Length, ["MissileSize"] = definitions.Length == 0 ? null : JsonQuery.Number(definitions[0], "MaxSize") };
    }
    private static Dictionary<string, object?> MinMax(JsonElement node, string min, string max) => new() { ["Minimum"] = JsonQuery.Number(node, min), ["Maximum"] = JsonQuery.Number(node, max) };
    private static Dictionary<string, object?>? Emission(JsonElement entity)
    {
        var resources = Component(entity, "ItemResourceComponentParams"); if (resources is null) return null;
        JsonElement? online = JsonQuery.ObjectsOfType(resources.Value, "ItemResourceState").FirstOrDefault(x => string.Equals(JsonQuery.Text(x, "name"), "Online", StringComparison.OrdinalIgnoreCase)); if (online is null || online.Value.ValueKind == JsonValueKind.Undefined) return null;
        var emNode = JsonQuery.DescendantProperty(online.Value, "EMSignature"); var irNode = JsonQuery.DescendantProperty(online.Value, "IRSignature"); var em = emNode is null ? 0 : JsonQuery.Number(emNode.Value, "nominalSignature") ?? 0; var decay = emNode is null ? 0 : JsonQuery.Number(emNode.Value, "decayRate") ?? 0;
        var minimumFraction = 1d; foreach (var delta in Descendants(online.Value).Where(value=>JsonQuery.Number(value,"minimumConsumptionFraction") is not null)) {var consumption=JsonQuery.Property(delta,"consumption");if(consumption is not null&&string.Equals(JsonQuery.Text(consumption.Value,"resource"),"Power",StringComparison.OrdinalIgnoreCase)){minimumFraction=JsonQuery.Number(delta,"minimumConsumptionFraction")??1;break;}}
        var modifier = 1d; foreach (var key in new[] { "low", "medium", "high" }) { var range = JsonQuery.DescendantProperty(online.Value, key); if (range is not null && (JsonQuery.Boolean(range.Value,"registerRange")==true||JsonQuery.Number(range.Value, "registerRange") == 1)) { modifier = JsonQuery.Number(range.Value, "modifier") ?? 1; break; } }
        var ir = irNode is null ? 0 : JsonQuery.Number(irNode.Value, "nominalSignature") ?? 0; var startIr = JsonQuery.DescendantProperty(entity, "StartIREmission") is { ValueKind: JsonValueKind.Number } start ? start.GetDouble() : 0;
        var emOutput = new Dictionary<string, object?> { ["Maximum"] = em, ["Minimum"] = PhpRound(em * minimumFraction * modifier,0), ["Decay"] = decay };
        var plant = PowerPlant(entity); double? segments = plant is null ? null : ObjectNumber(plant.GetValueOrDefault("Generation"));
        if (segments > 0) emOutput["PerSegment"] = Math.Round(em / segments.Value);
        return new() { ["Em"] = emOutput, ["Ir"] = ir + startIr };
    }
    private static Dictionary<string, object?>? InventoryOccupancy(JsonElement entity)
    {
        var attach = ItemClassifier.AttachDefinition(entity); if (attach is null) return null; var output = new Dictionary<string, object?>();
        var min = JsonQuery.Property(attach.Value, "inventoryOccupancyLocalBoundsMin"); var max = JsonQuery.Property(attach.Value, "inventoryOccupancyLocalBoundsMax");
        if (min is not null && max is not null)
        {
            var minX = JsonQuery.Number(min.Value, "x") ?? 0; var minY = JsonQuery.Number(min.Value, "y") ?? 0; var minZ = JsonQuery.Number(min.Value, "z") ?? 0;
            var maxX = JsonQuery.Number(max.Value, "x") ?? 0; var maxY = JsonQuery.Number(max.Value, "y") ?? 0; var maxZ = JsonQuery.Number(max.Value, "z") ?? 0;
            if (minX != 0 || minY != 0 || minZ != 0 || maxX != 0 || maxY != 0 || maxZ != 0) output["Dimensions"] = new Dictionary<string, object?> { ["Width"] = Math.Round(Math.Abs(maxX - minX), 4), ["Length"] = Math.Round(Math.Abs(maxY - minY), 4), ["Height"] = Math.Round(Math.Abs(maxZ - minZ), 4) };
        }
        var grid = JsonQuery.Property(attach.Value, "inventoryOccupancyDimensions");
        if (grid is not null)
        {
            var x = PhpRound(JsonQuery.Number(grid.Value, "x") ?? 0, 2); var y = PhpRound(JsonQuery.Number(grid.Value, "y") ?? 0, 2); var z = PhpRound(JsonQuery.Number(grid.Value, "z") ?? 0, 2);
            if (!(Math.Abs(x - .15) < .001 && Math.Abs(y - .15) < .001 && Math.Abs(z - .15) < .001)) output["CargoGrid"] = new Dictionary<string, object?> { ["Width"] = x, ["Length"] = y, ["Height"] = z };
        }
        var ui = JsonQuery.DescendantProperty(attach.Value, "inventoryOccupancyDimensionsUIOverride"); if (ui is not null) { var vector = Vec(ui.Value); if (vector.Values.Any(value => Convert.ToDouble(value) != 0)) output["UIDimensions"] = vector; }
        var volume = JsonQuery.Property(attach.Value, "inventoryOccupancyVolume"); var volumeInfo = VolumeInfo(volume); if (volumeInfo is not null) output["Volume"] = volumeInfo;
        return output.Count == 0 ? null : output;
    }
    private static Dictionary<string, object?>? Armor(JsonElement entity)
    {
        var armor = Component(entity, "SCItemVehicleArmorParams"); if (armor is null) return null;
        var health = Component(entity, "SHealthComponentParams");
        var damage = JsonQuery.Property(armor.Value, "damageMultiplier"); var penetration = JsonQuery.DescendantProperty(armor.Value, "penetrationAbsorptionForType"); var deflection = JsonQuery.DescendantProperty(armor.Value, "deflectionValue");
        var multipliers = new Dictionary<string, object?>(); var penetrationOut = new Dictionary<string, object?>(); var deflectionOut = new Dictionary<string, object?>();
        foreach (var kind in ResistanceKeys)
        {
            var value = damage is null ? null : JsonQuery.Number(damage.Value, "Damage" + kind); multipliers[kind] = value; multipliers[kind + "Change"] = Math.Round((value ?? 1) - 1, 2);
            penetrationOut[kind] = penetration is null ? null : JsonQuery.Number(penetration.Value, "Damage" + kind); deflectionOut[kind] = deflection is null ? null : JsonQuery.Number(deflection.Value, "Damage" + kind);
        }
        var signals = new Dictionary<string, object?>(); foreach (var (name, property) in new[] { ("CrossSection", "signalCrossSection"), ("Infrared", "signalInfrared"), ("Electromagnetic", "signalElectromagnetic") }) { var value = JsonQuery.Number(armor.Value, property); signals[name] = value; signals[name + "Change"] = Math.Round((value ?? 1) - 1, 2); }
        var resistance = JsonQuery.Property(armor.Value, "armorPenetrationResistance"); penetrationOut["Base"] = resistance is null ? null : JsonQuery.Number(resistance.Value, "basePenetrationReduction");
        var resistanceOut = new Dictionary<string, object?>(); var resistances = health is null ? null : JsonQuery.Property(health.Value, "DamageResistances");
        foreach (var kind in ResistanceKeys) { var entry = resistances is null ? null : JsonQuery.Property(resistances.Value, kind + "Resistance"); resistanceOut[kind] = entry is null ? null : JsonQuery.Number(entry.Value, "Multiplier"); }
        return new() { ["Health"] = health is null ? 0 : JsonQuery.Number(health.Value, "Health") ?? 0, ["ResistanceMultipliers"] = resistanceOut, ["DamageMultipliers"] = multipliers, ["SignalMultipliers"] = signals, ["PenetrationResistance"] = penetrationOut, ["Deflection"] = deflectionOut };
    }
    private static Dictionary<string, object?>? Shield(JsonElement entity)
    {
        var node = Component(entity, "SCItemShieldGeneratorParams"); if (node is null) return null; var output = Attributes(node, ["RegeneratingState", "IdleState"]) ?? [];
        if (output.Remove("DownedRegenDelay", out var down)) output["DownedDelay"] = down; if (output.Remove("DamagedRegenDelay", out var damaged)) output["DamagedDelay"] = damaged;
        var stun = JsonQuery.Property(node.Value, "stunParams"); output["StunParams"] = Attributes(stun);
        output["Absorption"] = MinMaxList(JsonQuery.Property(node.Value, "ShieldAbsorption")); output["Resistance"] = MinMaxList(JsonQuery.Property(node.Value, "ShieldResistance"));
        var health = Convert.ToDouble(output.GetValueOrDefault("MaxShieldHealth") ?? 0); var regen = Convert.ToDouble(output.GetValueOrDefault("MaxShieldRegen") ?? 1); var ratio = Convert.ToDouble(output.GetValueOrDefault("ReservePoolDrainRateRatio") ?? 1);
        output["RegenerationTime"] = Math.Round(health / Math.Max(regen, double.Epsilon), 2); output["ReservePool"] = new Dictionary<string, object?> { ["MaxShieldRegen"] = regen * ratio, ["RegenerationTime"] = Math.Round(health / Math.Max(regen * ratio, double.Epsilon), 2) }; return output;
    }
    private static Dictionary<string, object?>? Durability(JsonElement entity)
    {
        var degradation = Component(entity, "SDegradationParams"); var health = Component(entity, "SHealthComponentParams"); if (degradation is null && health is null) return null;
        var output = new Dictionary<string, object?> { ["Lifetime"] = degradation is null ? null : JsonQuery.DescendantProperty(degradation.Value, "MaxLifetimeHours") is { ValueKind: JsonValueKind.Number } lifetime ? lifetime.GetDouble() : null, ["Health"] = health is null ? null : JsonQuery.Number(health.Value, "Health"), ["Salvageable"] = health is null ? null : NumericFlag(health.Value, "IsSalvagable"), ["Repairable"] = health is null ? null : NumericFlag(health.Value, "IsRepairable") };
        if (health is not null) { var resistances = JsonQuery.Property(health.Value, "DamageResistances"); if (resistances is not null) output["Resistance"] = DamageResistance(resistances.Value); }
        return output;
    }
    private static Dictionary<string, object?> DamageResistance(JsonElement root)
    {
        var resistance = JsonQuery.DescendantProperty(root, "damageResistance") ?? root; var impact = JsonQuery.DescendantProperty(root, "impactForceResistance"); var impactValue = impact is { ValueKind: JsonValueKind.Number } ? impact.Value.GetDouble() : impact is { ValueKind: JsonValueKind.Object } ? JsonQuery.Number(impact.Value, "impactForceResistance") : null; var output = new Dictionary<string, object?> { ["Impact"] = impactValue };
        foreach (var kind in ResistanceKeys) { var node = JsonQuery.DescendantProperty(resistance, kind + "Resistance"); output[kind] = new Dictionary<string, object?> { ["Multiplier"] = node is null ? null : JsonQuery.Number(node.Value, "Multiplier"), ["Threshold"] = node is null ? null : JsonQuery.Number(node.Value, "Threshold") }; }
        return output;
    }
    private static Dictionary<string, object?>? GForceResistance(JsonElement entity)
    {
        var clothing = Component(entity, "SCItemClothingParams"); var flight = clothing is null ? null : JsonQuery.Property(clothing.Value, "Flight"); return flight is null ? null : new() { ["Value"] = JsonQuery.Number(flight.Value, "gForceResistance") };
    }
    private static Dictionary<string, object?>? SuitArmor(JsonElement entity, JsonElement? resolvedResistance, string[]? protectedBodyPartIds)
    {
        var armor = Component(entity, "SCItemSuitArmorParams"); if (armor is null) return null; var parts = new List<string>(); var protectedParts = JsonQuery.Property(armor.Value, "protectedBodyParts"); if (protectedParts is not null) CollectDirectValues(protectedParts.Value, parts);
        var signatures = new Dictionary<string, object?>(); foreach (var signature in JsonQuery.ObjectsOfType(armor.Value, "ItemSuitArmorSignatureParams")) { var key = JsonQuery.Text(signature, "signatureType"); if (key is not null) signatures[key] = JsonQuery.Number(signature, "signatureEmission"); }
        return new() { ["DamageResistance"] = resolvedResistance is null ? null : DamageResistance(resolvedResistance.Value), ["ProtectedBodyParts"] = protectedBodyPartIds ?? parts.ToArray(), ["Signature"] = signatures };
    }
    private static Dictionary<string, object?>? DimensionOverrides(JsonElement entity)
    {
        var attach = ItemClassifier.AttachDefinition(entity); var node = attach is null ? null : JsonQuery.Property(attach.Value, "inventoryOccupancyDimensionsUIOverride"); if (node is null) return null;
        var x = JsonQuery.Number(node.Value, "x") ?? 0; var y = JsonQuery.Number(node.Value, "y") ?? 0; var z = JsonQuery.Number(node.Value, "z") ?? 0; if (x == 0 && y == 0 && z == 0) return null;
        return new() { ["Width"] = x, ["Length"] = y, ["Height"] = z, ["Volume"] = x * y * z / 1.953125d };
    }
    private static object[] Interactions(JsonElement entity)
    {
        var interactable = Component(entity, "SEntityInteractableParams"); if (interactable is null) return [];
        var shared = JsonQuery.DescendantProperty(interactable.Value, "SharedInteractions"); if (shared is null) return [];
        return (shared.Value.ValueKind == JsonValueKind.Array ? shared.Value.EnumerateArray() : []).Select(x => JsonQuery.Text(x, "Name")).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => (object)PhpUcWords(x!)).Distinct().ToArray();
    }
    private static string PhpUcWords(string value){var lower=value.Trim().ToLowerInvariant();return lower.Length==0?lower:char.ToUpperInvariant(lower[0])+lower[1..];}
    private static double PhpRound(double value,int digits)=>Math.Round(value,digits,MidpointRounding.AwayFromZero);
    private static void CollectScalarValues(JsonElement node, List<string> output) { if (node.ValueKind == JsonValueKind.Object) { var value = JsonQuery.Text(node, "value"); if (!string.IsNullOrWhiteSpace(value)) output.Add(value); foreach (var p in node.EnumerateObject()) CollectScalarValues(p.Value, output); } else if (node.ValueKind == JsonValueKind.Array) foreach (var child in node.EnumerateArray()) CollectScalarValues(child, output); else if (node.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(node.GetString())) output.Add(node.GetString()!); }
    private static IEnumerable<JsonElement> DirectChildren(JsonElement node)
    {
        if (node.ValueKind == JsonValueKind.Array) { foreach (var value in node.EnumerateArray()) yield return value; yield break; }
        if (node.ValueKind != JsonValueKind.Object) yield break;
        foreach (var property in node.EnumerateObject()) { if (property.Name.StartsWith('_')) continue; if (property.Value.ValueKind == JsonValueKind.Array) foreach (var value in property.Value.EnumerateArray()) yield return value; else if (property.Value.ValueKind == JsonValueKind.Object) yield return property.Value; }
    }
    private static void CollectDirectValues(JsonElement node, List<string> output)
    {
        IEnumerable<JsonElement> children = node.ValueKind == JsonValueKind.Array ? node.EnumerateArray() : node.ValueKind == JsonValueKind.Object ? node.EnumerateObject().Select(property => property.Value) : [];
        foreach (var child in children) { var value = child.ValueKind == JsonValueKind.String ? child.GetString() : JsonQuery.Text(child, "value"); if (value is not null) output.Add(value); }
    }
    private static object? NumericFlag(JsonElement node, string property)
    {
        var value = JsonQuery.Property(node, property); if (value is null) return null;
        return value.Value.ValueKind switch { JsonValueKind.True => 1, JsonValueKind.False => 0, JsonValueKind.Number when value.Value.TryGetInt64(out var number) => number, JsonValueKind.Number => value.Value.GetDouble(), _ => null };
    }
    private static object? AttributeValue(JsonElement node, string property) => JsonQuery.Property(node, property) is { } value ? Scalar(value) : null;
    private static Dictionary<string, object?>? MinMaxList(JsonElement? node)
    {
        if (node is null) return null; var output = new Dictionary<string, object?>(); var i = 0; IEnumerable<JsonElement> children = node.Value.ValueKind == JsonValueKind.Array ? node.Value.EnumerateArray() : node.Value.ValueKind == JsonValueKind.Object ? node.Value.EnumerateObject().Select(p => p.Value) : [];
        foreach (var child in children) { if (i >= ResistanceKeys.Length) break; var min = JsonQuery.Number(child, "Min"); var max = JsonQuery.Number(child, "Max"); if (min is not null && max is not null) output[ResistanceKeys[i]] = new Dictionary<string, object?> { ["Minimum"] = min, ["Maximum"] = max }; i++; }
        return output.Count == 0 ? null : output;
    }
    private static Dictionary<string, object?> Vec(JsonElement node) => new() { ["Width"] = JsonQuery.Number(node, "x") ?? 0, ["Length"] = JsonQuery.Number(node, "y") ?? 0, ["Height"] = JsonQuery.Number(node, "z") ?? 0 };
    private static Dictionary<string, object?>? VolumeInfo(JsonElement? node)
    {
        if (node is null) return null; var scu = JsonQuery.DescendantProperty(node.Value, "standardCargoUnits"); if (scu is { ValueKind: JsonValueKind.Number }) return new() { ["SCU"] = Math.Round(scu.Value.GetDouble(), 4), ["SCUConverted"] = scu.Value.GetDouble(), ["Unit"] = "SCU" }; var centi = JsonQuery.DescendantProperty(node.Value, "centiSCU"); if (centi is { ValueKind: JsonValueKind.Number }) return new() { ["SCU"] = Math.Round(centi.Value.GetDouble() * 1e-2, 4), ["SCUConverted"] = centi.Value.GetDouble(), ["Unit"] = "cSCU" }; var micro = JsonQuery.DescendantProperty(node.Value, "microSCU"); return micro is { ValueKind: JsonValueKind.Number } ? new() { ["SCU"] = Math.Round(micro.Value.GetDouble() * 1e-6, 4), ["SCUConverted"] = micro.Value.GetDouble(), ["Unit"] = "µSCU" } : null;
    }
    private static double? CargoVolume(JsonElement? node)
    {
        if (node is null) return null; var scu = JsonQuery.DescendantProperty(node.Value, "standardCargoUnits"); if (scu is { ValueKind: JsonValueKind.Number }) return scu.Value.GetDouble(); var centi = JsonQuery.DescendantProperty(node.Value, "centiSCU"); if (centi is { ValueKind: JsonValueKind.Number }) return centi.Value.GetDouble() * 1e-2; var micro = JsonQuery.DescendantProperty(node.Value, "microSCU"); return micro is { ValueKind: JsonValueKind.Number } ? micro.Value.GetDouble() * 1e-6 : null;
    }
    // DataForge booleans originate as numeric XML attributes; the v1 schema therefore
    // serializes generic component attributes as 1/0 rather than JSON booleans.
    private static object? Scalar(JsonElement value) => value.ValueKind switch { JsonValueKind.String => value.GetString(), JsonValueKind.Number when value.TryGetInt64(out var i) => i, JsonValueKind.Number => value.GetDouble(), JsonValueKind.True => 1, JsonValueKind.False => 0, _ => null };
    private static double ObjectNumber(object? value) { try { return value is null ? 0 : Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture); } catch { return 0; } }
    private static string Pascal(string value) => value.Length == 0 ? value : char.ToUpperInvariant(value[0]) + value[1..];
    private static Dictionary<string, object?> Compact(Dictionary<string, object?> value)
    {
        foreach (var key in value.Where(pair => pair.Value is null).Select(pair => pair.Key).ToArray()) value.Remove(key);
        return value;
    }
    private static void Add(Dictionary<string, object?> target, string key, object? value) { if (value is not null) target[key] = value; }
    private static readonly string[] ResistanceKeys = ["Physical", "Energy", "Distortion", "Thermal", "Biochemical", "Stun"];
}
