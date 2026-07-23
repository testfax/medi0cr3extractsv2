using System.Text.Json;

namespace Medi0cr3ExtractsV2;

internal static class VehicleMetricsBuilder
{
    public static Dictionary<string, object?> Build(IEnumerable<JsonElement> installed, double hullMass)
    {
        var items = new List<(string Type, string SubType, Dictionary<string, object?> Std)>();
        foreach (var entity in installed)
        {
            var attach = ItemClassifier.AttachDefinition(entity); if (attach is null) continue;
            var type = JsonQuery.Text(attach.Value, "Type") ?? ""; var subType = JsonQuery.Text(attach.Value, "SubType") ?? "";
            var std = new Dictionary<string, object?>(); ItemComponentBuilder.AddSimpleComponents(std, entity, type); std["Mass"] = FindMass(entity);std["Size"]=JsonQuery.Number(attach.Value,"Size")??0;
            if (ResourceNetworkBuilder.Build(entity, type) is { } network) std["ResourceNetwork"] = network;
            items.Add((type, subType, std));
        }

        // ScDataDumper's standardized loadout walker does not include vehicle
        // thruster-part entities in installed-item mass. They remain in this
        // collection for propulsion calculations, but must not inflate loadout mass.
        var massLoadout = items.Where(item => !item.Type.Contains("Thruster", StringComparison.OrdinalIgnoreCase) && !item.Type.StartsWith("SeatAccess", StringComparison.OrdinalIgnoreCase))
            .Sum(item => Number(item.Std.GetValueOrDefault("Mass")));
        var shields = items.Select(item => item.Std.GetValueOrDefault("Shield") as Dictionary<string, object?>).Where(value => value is not null).Cast<Dictionary<string, object?>>().ToArray();
        var shieldHp = shields.Sum(value => Number(value.GetValueOrDefault("MaxShieldHealth")));
        var shieldRegen = shields.Sum(value => Number(value.GetValueOrDefault("MaxShieldRegen")));
        var distortion = items.Select(item => item.Std.GetValueOrDefault("Distortion") as Dictionary<string, object?>).Where(value => value is not null).Sum(value => Number(value!.GetValueOrDefault("Maximum")));
        var missiles = items.Count(item => item.Type.StartsWith("Missile", StringComparison.OrdinalIgnoreCase) && !item.Type.StartsWith("MissileLauncher", StringComparison.OrdinalIgnoreCase));
        var rackCapacity = items.Select(item => item.Std.GetValueOrDefault("MissileRack") as Dictionary<string, object?>).Where(value => value is not null).Sum(value => Number(value!.GetValueOrDefault("Count")));

        var propulsion = Propulsion(items);
        if (propulsion.GetValueOrDefault("Thrusters") is object[] thrusters)
            foreach (var thruster in thrusters.OfType<Dictionary<string, object?>>()) thruster["G"] = hullMass + massLoadout > 0 ? Math.Round(Number(thruster.GetValueOrDefault("Capacity")) * 1_000_000d / (hullMass + massLoadout) / 9.80665d, 2) : 0d;
        var ifcs = items.Select(item => item.Std.GetValueOrDefault("Ifcs") as Dictionary<string, object?>).FirstOrDefault(value => value is not null);
        var flight = Flight(ifcs, propulsion, hullMass + massLoadout);
        var armor = items.Select(item => item.Std.GetValueOrDefault("Armor") as Dictionary<string, object?>).FirstOrDefault(value => value is not null);
        var cargoGrids = items.Select(item => item.Std.GetValueOrDefault("CargoGrid")).Where(value => value is not null).ToArray();
        var cargo = cargoGrids.OfType<Dictionary<string, object?>>().Sum(value => Number(value.GetValueOrDefault("Capacity")));

        var resource = ResourceSummaries(items);
        var quantumTravel = QuantumTravel(items);
        var shieldTotal = new Dictionary<string, object?> { ["Hp"] = shieldHp, ["Regen"] = shieldRegen, ["RegenerationTime"] = shieldRegen > 0 ? Math.Round(shieldHp / shieldRegen, 2) : null, ["RegenRaw"] = shieldRegen, ["RegenMinPower"] = shieldRegen };
        if (shields.FirstOrDefault()?.GetValueOrDefault("Resistance") is { } resistance) shieldTotal["Resistance"] = resistance;
        if (shields.FirstOrDefault()?.GetValueOrDefault("Absorption") is { } absorption) shieldTotal["Absorption"] = absorption;
        return new()
        {
            ["MassLoadout"] = Math.Round(massLoadout), ["MassTotal"] = Math.Round(hullMass + massLoadout),
            ["ShieldsTotal"] = shieldTotal,
            ["ShieldHp"] = shieldHp, ["Distortion"] = new Dictionary<string, object?> { ["Pool"] = distortion },
            ["Ammo"] = new Dictionary<string, object?> { ["Missiles"] = missiles, ["MissileRackCapacity"] = rackCapacity },
            ["Propulsion"] = propulsion, ["FlightCharacteristics"] = flight?.GetValueOrDefault("FlightCharacteristics"), ["Agility"] = flight?.GetValueOrDefault("Agility"),
            ["Armor"] = armor, ["CargoGrids"] = cargoGrids, ["Cargo"] = cargo,
            ["Power"] = resource.Power, ["Cooling"] = resource.Cooling, ["Emission"] = resource.Emission,
            ["QuantumTravel"] = quantumTravel, ["QuantumFuelCapacity"] = quantumTravel.GetValueOrDefault("FuelCapacity")
        };
    }

    private static Dictionary<string, object?> QuantumTravel(IEnumerable<(string Type, string SubType, Dictionary<string, object?> Std)> items)
    {
        const double distance = 41_927_351_070d; var values = items.ToArray();
        var drive = values.Select(item => item.Std.GetValueOrDefault("QuantumDrive") as Dictionary<string, object?>).FirstOrDefault(value => value is not null);
        var tankCapacityScu = values.Select(item => item.Std.GetValueOrDefault("QuantumFuelTank") as Dictionary<string, object?>).Where(value => value is not null).Sum(value => Number(value!.GetValueOrDefault("Capacity")));
        var capacity = tankCapacityScu * 1000d; if (drive is null) return [];
        var jump = drive.GetValueOrDefault("StandardJump") as Dictionary<string, object?>; var speed = Number(jump?.GetValueOrDefault("DriveSpeed")); var rate = Number(drive.GetValueOrDefault("FuelRate"));
        return new()
        {
            ["FuelCapacity"] = capacity, ["Range"] = rate > 0 ? Math.Round(capacity / rate) : null, ["Speed"] = speed,
            ["SpoolTime"] = jump?.GetValueOrDefault("SpoolUpTime"), ["PortOlisarToArcCorpTime"] = speed > 0 ? Math.Round(distance / speed) : null,
            ["PortOlisarToArcCorpFuel"] = rate > 0 ? Math.Round(distance * rate) : null,
            ["PortOlisarToArcCorpAndBack"] = rate > 0 ? Math.Round((capacity / rate) / (2 * distance), 2) : null
        };
    }

    private static (Dictionary<string, object?> Power, Dictionary<string, object?> Cooling, Dictionary<string, object?> Emission, Dictionary<string, object?> PowerPools) ResourceSummaries(IEnumerable<(string Type, string SubType, Dictionary<string, object?> Std)> source)
    {
        var items=source.ToArray();var powerUsed=new Dictionary<string,double>();var coolantUsed=new Dictionary<string,double>();var em=new Dictionary<string,double>();var maximum=new Dictionary<string,double>();double powerGeneration=0,coolantGeneration=0,irTotal=0,powerGeneratorEm=0;var powerPlants=new List<(double Segments,int Size)>();double armorIr=1,armorEm=1;
        foreach (var item in items)
        {
            var type=item.Type;if(string.IsNullOrWhiteSpace(type)||type.StartsWith("NOITEM_Vehicle",StringComparison.OrdinalIgnoreCase))continue;var shield=type=="Shield";var quantum=type=="QuantumDrive";var generator=type=="PowerPlant";var cooler=type=="Cooler";var weapon=type is "Turret" or "TurretBase" or "WeaponGun";var flight=type=="FlightController";
            if (item.Std.GetValueOrDefault("ResourceNetwork") is Dictionary<string, object?> network)
            {
                var pmax=NestedNumber(network,"Usage","Power","Maximum");var cmax=NestedNumber(network,"Usage","Coolant","Maximum");
                if(quantum){Add(coolantUsed,type,cmax+pmax);}
                else if(shield||weapon){Add(coolantUsed,type,cmax);Add(powerUsed,type,pmax);}
                else if(flight)Add(powerUsed,type,pmax);
                else {if(!cooler&&!generator)Add(coolantUsed,type,pmax);else coolantGeneration+=NestedNumber(network,"Generation","Coolant");if(!generator)Add(powerUsed,type,pmax);}
                var generated=NestedNumber(network,"Generation","Power");powerGeneration+=generated;if(generator&&generated>0)powerPlants.Add((generated,Convert.ToInt32(item.Std.GetValueOrDefault("Size")??0)));
                Add(maximum,type,Math.Max(pmax,NestedNumber(network,"Usage","Power","Minimum")));
                irTotal+=Number((item.Std.GetValueOrDefault("Emission") as Dictionary<string,object?>)?.GetValueOrDefault("Ir"));
            }
            if (item.Std.GetValueOrDefault("Emission") is Dictionary<string, object?> emission)
            {
                if(emission.GetValueOrDefault("Em") is Dictionary<string,object?> emValues){var value=Number(emValues.GetValueOrDefault("Maximum"));Add(em,type,value);if(generator)powerGeneratorEm+=value;}
            }
            if(type=="Armor"&&item.Std.GetValueOrDefault("Armor") is Dictionary<string,object?> armor&&armor.GetValueOrDefault("SignalMultipliers") is Dictionary<string,object?> signals){armorIr*=Number(signals.GetValueOrDefault("Infrared")) is 0?1:Number(signals.GetValueOrDefault("Infrared"));armorEm*=Number(signals.GetValueOrDefault("Electromagnetic")) is 0?1:Number(signals.GetValueOrDefault("Electromagnetic"));}
        }
        foreach(var key in powerUsed.Keys.Where(key=>key.Contains("Thruster",StringComparison.OrdinalIgnoreCase)).ToArray())powerUsed.Remove(key);foreach(var key in coolantUsed.Keys.Where(key=>key.Contains("Thruster",StringComparison.OrdinalIgnoreCase)).ToArray())coolantUsed.Remove(key);coolantUsed["WeaponGun"]=0;
        var shieldsPower=powerUsed.Where(pair=>pair.Key!="QuantumDrive").Sum(pair=>pair.Value);var quantumPower=powerUsed.Where(pair=>pair.Key!="Shield").Sum(pair=>pair.Value);var shieldsCoolingBase=coolantUsed.Where(pair=>pair.Key!="QuantumDrive").Sum(pair=>pair.Value);var quantumCoolingBase=coolantUsed.Where(pair=>pair.Key!="Shield").Sum(pair=>pair.Value);var shieldsCooling=shieldsCoolingBase+shieldsPower;var quantumCooling=quantumCoolingBase+quantumPower;
        var available=AvailablePower(powerPlants)??(powerGeneration>0?(int)Math.Round(powerGeneration):0);var emPerSegment=available>0?powerGeneratorEm/available:0;irTotal*=armorIr;var irShields=PhpRound(irTotal*(coolantGeneration>0?shieldsCooling/coolantGeneration:0));var irQuantum=PhpRound(irTotal*(coolantGeneration>0?quantumCooling/coolantGeneration:0));
        Dictionary<string, object?> ObjectMap(Dictionary<string, double> values) => values.ToDictionary(pair => pair.Key, pair => (object?)Math.Round(pair.Value, 2));
        var shieldsCoolMap=coolantUsed.Where(pair=>pair.Key!="QuantumDrive"&&pair.Value>0).ToDictionary(pair=>pair.Key,pair=>pair.Value);shieldsCoolMap["PowerPlant"]=shieldsPower;var quantumCoolMap=coolantUsed.Where(pair=>pair.Key!="Shield"&&pair.Value>0).ToDictionary(pair=>pair.Key,pair=>pair.Value);quantumCoolMap["PowerPlant"]=quantumPower;
        var emBase=em.Where(pair=>!pair.Key.Contains("Thruster",StringComparison.OrdinalIgnoreCase)).ToDictionary(pair=>pair.Key,pair=>pair.Value*armorEm);emBase["PowerPlant"]=PhpRound(emPerSegment*shieldsPower*armorEm);var emShields=emBase.Where(pair=>pair.Key!="QuantumDrive"&&pair.Value>0).ToDictionary(pair=>pair.Key,pair=>PhpRound(pair.Value));var emQuantum=emBase.Where(pair=>pair.Key!="Shield"&&pair.Value>0).ToDictionary(pair=>pair.Key,pair=>PhpRound(pair.Value));
        var power = new Dictionary<string, object?> { ["UsedSegmentsShields"] = Math.Round(shieldsPower,2), ["UsedSegmentsQuantum"] = Math.Round(quantumPower,2), ["GenerationSegments"] = available>0?available:null, ["UsedSegmentsGrouped"] = ObjectMap(powerUsed.Where(pair=>pair.Value>0).ToDictionary()), ["MaxSegments"] = powerUsed.Where(pair=>pair.Value>0).ToDictionary(pair=>pair.Key,pair=>(object?)Convert.ToInt32(Math.Round(pair.Value))) };
        var cooling = new Dictionary<string, object?> { ["GenerationSegments"] = coolantGeneration, ["UsedSegmentsShields"] = shieldsCooling, ["UsedSegmentsShieldsGrouped"] = ObjectMap(shieldsCoolMap), ["UsedSegmentsShieldsPct"] = coolantGeneration > 0 ? Math.Round(shieldsCooling / coolantGeneration, 2) : 0, ["UsedSegmentsQuantum"] = quantumCooling, ["UsedSegmentsQuantumGrouped"] = ObjectMap(quantumCoolMap), ["UsedSegmentsQuantumPct"] = coolantGeneration > 0 ? Math.Round(quantumCooling / coolantGeneration, 2) : 0 };
        var emissionSummary = new Dictionary<string, object?> { ["IrShields"] = irShields>0?irShields:null, ["IrQuantum"] = irQuantum>0?irQuantum:null, ["EmShields"] = emShields.Values.Sum(), ["EmQuantum"] = emQuantum.Values.Sum(), ["EmGroupsShields"] = ObjectMap(emShields), ["EmGroupsQuantum"] = ObjectMap(emQuantum), ["EmSegmentGroupsShields"] = ObjectMap(powerUsed.Where(pair=>pair.Value>0&&pair.Key!="Shield").ToDictionary()), ["EmSegmentGroupsQuantum"] = ObjectMap(powerUsed.Where(pair=>pair.Value>0&&pair.Key!="QuantumDrive").ToDictionary()), ["EmPerSegment"] = emPerSegment };
        var pools = maximum.ToDictionary(pair => pair.Key, pair => (object?)new Dictionary<string, object?> { ["ItemType"] = pair.Key, ["Size"] = -1, ["Segments"] = pair.Value });
        return (power, cooling, emissionSummary, pools);
    }
    private static int? AvailablePower(List<(double Segments,int Size)> plants){var n=plants.Count;if(n==0)return null;var basis=plants.Sum(value=>(int)Math.Round(value.Segments/n));if(basis<=0)return null;return basis+(n-1)*plants.Sum(value=>value.Size);}
    private static double PhpRound(double value)=>Math.Round(value,0,MidpointRounding.AwayFromZero);
    private static void Add(Dictionary<string, double> values, string key, double value) { if (value == 0) return; values[key] = values.GetValueOrDefault(key) + value; }
    private static double NestedNumber(Dictionary<string, object?> root, params string[] path)
    {
        object? current = root; foreach (var key in path) { if (current is not Dictionary<string, object?> map || !map.TryGetValue(key, out current)) return 0; } return Number(current);
    }

    private static Dictionary<string, object?> Propulsion(IEnumerable<(string Type, string SubType, Dictionary<string, object?> Std)> items)
    {
        var fuelCapacity = items.Select(item => item.Std.GetValueOrDefault("FuelTank") as Dictionary<string, object?>).Where(value => value is not null).Sum(value => Number(value!.GetValueOrDefault("Capacity")) * 1000d);
        var intake = items.Select(item => item.Std.GetValueOrDefault("FuelIntake") as Dictionary<string, object?>).Where(value => value is not null).Sum(value => Number(value!.GetValueOrDefault("FuelPushRate")));
        var thrust = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) { ["Main"] = 0, ["Retro"] = 0, ["Vtol"] = 0, ["Maneuvering"] = 0 };
        var usage = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) { ["Main"] = 0, ["Retro"] = 0, ["Vtol"] = 0, ["Maneuvering"] = 0 };
        var counts = thrust.Keys.ToDictionary(key => key, _ => 0, StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            if (item.Std.GetValueOrDefault("Thruster") is not Dictionary<string, object?> thruster) continue;
            var group = ThrusterGroup(item.SubType, thruster); var capacity = Number(thruster.GetValueOrDefault("ThrustCapacity"));
            thrust[group] += capacity; counts[group]++; usage[group] += Number(thruster.GetValueOrDefault("FuelBurnRatePer10KNewton")) / 1e4 * capacity;
        }
        var thrusters = counts.Where(pair => pair.Value > 0).Select(pair => (object)new Dictionary<string, object?> { ["Type"] = pair.Key == "Maneuvering" ? "Maneuver" : pair.Key, ["Count"] = pair.Value, ["Capacity"] = Math.Round(thrust[pair.Key] / 1_000_000d, 2) }).ToArray();
        return new()
        {
            ["FuelCapacity"] = fuelCapacity, ["FuelIntakeRate"] = intake,
            ["FuelUsage"] = usage.ToDictionary(pair => pair.Key, pair => (object?)Math.Round(pair.Value, 2)),
            ["ThrustCapacity"] = thrust.ToDictionary(pair => pair.Key, pair => (object?)pair.Value), ["Thrusters"] = thrusters,
            ["IntakeToMainFuelRatio"] = usage["Main"] > 0 ? Math.Round(intake / usage["Main"], 2) : null,
            ["IntakeToTankCapacityRatio"] = fuelCapacity > 0 ? Math.Round(intake / fuelCapacity, 2) : null,
            ["TimeForIntakesToFillTank"] = intake > 0 ? Math.Round(fuelCapacity / intake, 2) : null,
            ["ManeuveringTimeTillEmpty"] = usage["Main"] > 0 && usage["Maneuvering"] > 0 ? Math.Round(fuelCapacity / (usage["Main"] + usage["Maneuvering"] / 2), 2) : null
        };
    }

    private static Dictionary<string, object?>? Flight(Dictionary<string, object?>? ifcs, Dictionary<string, object?> propulsion, double mass)
    {
        if (ifcs is null) return null;
        var flightIfcs = Clone(ifcs); NormalizeAfterburner(flightIfcs);
        double Value(string name) => Number(flightIfcs.GetValueOrDefault(name));
        var thrust = (Dictionary<string, object?>)propulsion["ThrustCapacity"]!;
        double Accel(string key) => mass > 0 ? Math.Round(Number(thrust.GetValueOrDefault(key)) / mass, 2) : 0;
        var rawAcceleration = new Dictionary<string, object?>
        {
            ["Main"] = Accel("Main"), ["Retro"] = Accel("Retro"),
            ["Vtol"] = Accel("Vtol"), ["Maneuver"] = Accel("Maneuvering")
        };
        var afterburner = flightIfcs.GetValueOrDefault("Afterburner") as Dictionary<string, object?> ?? new Dictionary<string, object?>();
        var positive = afterburner.GetValueOrDefault("AccelerationMultiplierPositive") as Dictionary<string, object?> ?? new Dictionary<string, object?>();
        var negative = afterburner.GetValueOrDefault("AccelerationMultiplierNegative") as Dictionary<string, object?> ?? new Dictionary<string, object?>();
        double Multiplier(Dictionary<string, object?> vector, string axis) => Number(vector.GetValueOrDefault(axis)) is var value && value > 0 ? value : 1d;
        var accelerationMultipliers = new Dictionary<string, object?>
        {
            ["Main"] = Multiplier(positive, "Y"), ["Retro"] = Multiplier(negative, "Y"),
            ["Vtol"] = Multiplier(positive, "Z"), ["Maneuver"] = Multiplier(positive, "X")
        };
        var boostedAcceleration = rawAcceleration.ToDictionary(
            pair => pair.Key,
            pair => (object?)Math.Round(Number(pair.Value) * Number(accelerationMultipliers[pair.Key]), 2));
        var agility = new Dictionary<string, object?>
        {
            ["Pitch"] = Value("Pitch"), ["Yaw"] = Value("Yaw"), ["Roll"] = Value("Roll"),
            ["PitchBoosted"] = Value("PitchBoosted"), ["YawBoosted"] = Value("YawBoosted"), ["RollBoosted"] = Value("RollBoosted"),
            ["Acceleration"] = new Dictionary<string, object?>
            {
                ["Main"] = rawAcceleration["Main"], ["Retro"] = rawAcceleration["Retro"],
                ["Vtol"] = rawAcceleration["Vtol"], ["Maneuver"] = rawAcceleration["Maneuver"],
                ["MainBoosted"] = boostedAcceleration["Main"], ["RetroBoosted"] = boostedAcceleration["Retro"],
                ["VtolBoosted"] = boostedAcceleration["Vtol"], ["ManeuverBoosted"] = boostedAcceleration["Maneuver"]
            }
        };
        var speeds = new Dictionary<string, object?> { ["Scm"] = Value("ScmSpeed"), ["Max"] = Value("MaxSpeed"), ["BoostForward"] = Value("BoostSpeedForward"), ["BoostBackward"] = Value("BoostSpeedBackward") };
        var boosted = new Dictionary<string, object?> { ["Pitch"] = Value("PitchBoosted"), ["Yaw"] = Value("YawBoosted"), ["Roll"] = Value("RollBoosted") };
        var multipliers = new Dictionary<string, object?> { ["Pitch"] = Value("Pitch") == 0 ? 0 : Math.Round(Value("PitchBoosted") / Value("Pitch"), 2), ["Yaw"] = Value("Yaw") == 0 ? 0 : Math.Round(Value("YawBoosted") / Value("Yaw"), 2), ["Roll"] = Value("Roll") == 0 ? 0 : Math.Round(Value("RollBoosted") / Value("Roll"), 2) };
        return new() { ["Agility"] = agility, ["FlightCharacteristics"] = new Dictionary<string, object?> { ["IFCS"] = flightIfcs, ["Afterburner"] = afterburner, ["Speeds"] = speeds, ["AngularRates"] = new Dictionary<string, object?> { ["Pitch"] = Value("Pitch"), ["Yaw"] = Value("Yaw"), ["Roll"] = Value("Roll") }, ["AngularRatesBoosted"] = boosted, ["AngularRateMultipliers"] = multipliers, ["Acceleration"] = new Dictionary<string, object?> { ["Raw"] = rawAcceleration, ["Boosted"] = boostedAcceleration, ["BoostMultipliers"] = accelerationMultipliers } } };
    }
    private static Dictionary<string,object?> Clone(Dictionary<string,object?> source)=>source.ToDictionary(pair=>pair.Key,pair=>pair.Value is Dictionary<string,object?> map?Clone(map):pair.Value is object[] array?array.Select(value=>value is Dictionary<string,object?> child?Clone(child):value).ToArray():pair.Value);
    private static void NormalizeAfterburner(Dictionary<string,object?> ifcs){foreach(var key in new[]{"Afterburner","AfterburnerNew"})if(ifcs.GetValueOrDefault(key) is Dictionary<string,object?> a)foreach(var vectorKey in new[]{"AccelerationMultiplierNegative","AccelerationMultiplierPositive"})if(a.GetValueOrDefault(vectorKey) is Dictionary<string,object?> v){foreach(var (lower,upper) in new[]{("x","X"),("y","Y"),("z","Z")}){if(v.Remove(lower,out var value))v[upper]=value;}}}

    private static string ThrusterGroup(string subtype, Dictionary<string, object?> thruster)
    {
        var value = subtype + " " + Convert.ToString(thruster.GetValueOrDefault("ThrusterType"));
        if (value.Contains("retro", StringComparison.OrdinalIgnoreCase)) return "Retro";
        if (value.Contains("vtol", StringComparison.OrdinalIgnoreCase)) return "Vtol";
        if (value.Contains("main", StringComparison.OrdinalIgnoreCase)) return "Main";
        return "Maneuvering";
    }
    private static double FindMass(JsonElement entity)
    {
        var physics = JsonQuery.ObjectsOfType(entity, "SEntityRigidPhysicsControllerParams").FirstOrDefault();
        if (physics.ValueKind == JsonValueKind.Undefined) return 0;
        return (JsonQuery.Property(physics, "Mass") ?? JsonQuery.Property(physics, "mass")) is { ValueKind: JsonValueKind.Number } mass ? mass.GetDouble() : 0;
    }
    private static double Number(object? value) { try { return value is null ? 0 : Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture); } catch { return 0; } }
}
