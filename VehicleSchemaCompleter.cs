namespace Medi0cr3ExtractsV2;

// Keeps the native exporter structurally compatible with ScDataDumper while the
// values populated by the native calculators remain authoritative.
internal static class VehicleSchemaCompleter
{
    public static void Apply(Dictionary<string, object?> vehicle)
    {
        if(vehicle.ContainsKey("Armor"))EnsureArmor(vehicle); if(vehicle.ContainsKey("DriveCharacteristics"))EnsureDrive(vehicle); if(vehicle.ContainsKey("Physics"))EnsurePhysics(vehicle); if(vehicle.ContainsKey("ShipServices"))EnsureServices(vehicle); EnsureInsurance(vehicle); if(vehicle.ContainsKey("FlightCharacteristics"))EnsureFlight(vehicle); EnsureStorage(vehicle); EnsureLoadout(vehicle); EnsureSystems(vehicle); EnsureTurrets(vehicle);
    }
    private static void EnsureArmor(Dictionary<string,object?> v){var a=Map(v,"Armor");Put(a,"UUID","00000000-0000-0000-0000-000000000000");Put(a,"Health",0d);var r=Map(a,"ResistanceMultipliers");foreach(var k in new[]{"Biochemical","Distortion","Energy","Physical","Stun","Thermal"})Put(r,k,0d);}
    private static void EnsureDrive(Dictionary<string,object?> v){var d=Map(v,"DriveCharacteristics");if(d.GetValueOrDefault("Agility") is not Dictionary<string,object?>){d["Agility"]=Obj(("HandlingScore",0d),("GripScore",0d),("AccelerationScore",0d),("SuspensionCompliance",0d));}var e=Map(d,"Engine");foreach(var k in new[]{"BrakeTorque","RPMIdle","RPMMax","TorqueScale"})Put(e,k,0d);if(e.GetValueOrDefault("Gears") is not Dictionary<string,object?>)e["Gears"]=Obj();var gears=Map(e,"Gears");Put(gears,"FirstRatio",0d);Put(gears,"ForwardCount",0);Put(gears,"ReverseRatio",0d);var speed=Map(d,"Speed");foreach(var k in new[]{"ReverseSpeedMs","ReverseSpeedKph","WheelMaxSpeedMs","WheelMaxSpeedKph","TopSpeedKph","TopSpeedMs","TrackMaxSpeedKph","TrackMaxSpeedMs"})Put(speed,k,0d);var wheels=Map(d,"Wheels");foreach(var k in new[]{"Count","DrivingCount","SteeringCount"})Put(wheels,k,0);Put(wheels,"RimRadiusMeters",0d);Put(wheels,"DriveType","");var friction=Map(wheels,"Friction");Put(friction,"MaxAverage",0d);Put(friction,"MinAverage",0d);var suspension=Map(wheels,"Suspension");foreach(var k in new[]{"DampingAverage","LengthMeters","MaxExtensionMeters","StiffnessAverage"})Put(suspension,k,0d);}
    private static void EnsureServices(Dictionary<string,object?> v){var s=Map(v,"ShipServices");foreach(var k in new[]{"AllowHostile","RepairAvailable","RequireBeingLanded","UseZoneServicing"})Put(s,k,false);Put(s,"Services",Array.Empty<object>());}
    private static void EnsurePhysics(Dictionary<string,object?> v){var p=Map(v,"Physics");foreach(var k in new[]{"Mass","Inertia","InertiaAccel","AirResistance","AirControl","MaxVelGround","MinSlideAngle","MaxClimbAngle","MinFallAngle","MinColSpeedForExternalForceEvent","MinSpeedForChargeCollisionDamage","ChargeAttackDamage"})Put(p,k,0d);}

    private static void EnsureInsurance(Dictionary<string, object?> v)
    {
        var x = Map(v, "Insurance"); Put(x, "CooldownMultiplier", 0d); Put(x, "CostMultiplier", 0d);
    }
    private static void EnsureFlight(Dictionary<string, object?> v)
    {
        var f = Map(v, "FlightCharacteristics"); var ifcs = Map(f, "IFCS"); CompleteIfcs(ifcs); var ab = Map(f, "Afterburner"); CompleteAfterburner(ab);
        Put(f, "AngularRatesBoosted", Axes()); Put(f, "AngularRateMultipliers", Axes(1)); Put(f, "Timing", Obj(("BoostBackwardToZero",0d),("BoostForwardToZero",0d),("MaxToZero",0d),("ScmToZero",0d),("ZeroToBoostBackward",0d),("ZeroToBoostForward",0d),("ZeroToMax",0d),("ZeroToScm",0d)));
        var a = Map(f, "Acceleration"); Put(a, "Raw", Thrust()); Put(a, "Boosted", Thrust()); Put(a, "BoostMultipliers", Thrust(1));
    }
    private static void CompleteIfcs(Dictionary<string, object?> x)
    {
        foreach(var k in new[]{"AngularAccelDecay","BoostSpeedBackward","BoostSpeedForward","DragMultiplier","LiftMultiplier","LinearAccelDecay","MaxSpeed","MaxSpeedPrecisionModeFullProximityAssist","MaxSpeedPrecisionModeZeroProximityAssist","Pitch","PitchBoosted","PrecisionLandingMultiplier","PrecisionMaxDistance","PrecisionMinDistance","RefreshCachesOnLandingMode","Roll","RollBoosted","ScmMaxDragMultiplier","ScmSpeed","TorqueDistanceThreshold","TorqueImbalanceMultiplier","Yaw","YawBoosted"}) Put(x,k,0d);
        var a=Map(x,"Afterburner");CompleteAfterburner(a);var n=Map(x,"AfterburnerNew");CompleteAfterburner(n);Put(x,"NoFuelParams",Obj());
    }
    private static void CompleteAfterburner(Dictionary<string, object?> x)
    {
        foreach(var k in new[]{"AfterburnerAngCapacitorScaling","AfterburnerCapacitorThresholdRatio","AfterburnerPreDelayTime","AfterburnerRampDownTime","AfterburnerRampUpTime","CapacitorAfterburnerAngularCost","CapacitorAfterburnerIdleCost","CapacitorAfterburnerLinearCost","CapacitorMax","CapacitorRegenDelayAfterUse","CapacitorRegenPerSec","RegenTime"})Put(x,k,0d);
        CompleteVector(Map(x,"AccelerationMultiplierNegative"));CompleteVector(Map(x,"AccelerationMultiplierPositive"));Put(x,"AngularAccelerationMultiplier",Axes());Put(x,"AngularMultiplier",Axes());
    }
    private static void CompleteVector(Dictionary<string,object?> v){Put(v,"X",v.GetValueOrDefault("x")??0d);Put(v,"Y",v.GetValueOrDefault("y")??0d);Put(v,"Z",v.GetValueOrDefault("z")??0d);}
    private static void EnsureSeating(Dictionary<string, object?> v)
    {
        var s = Map(v, "Seating"); Put(s, "Seats", Array.Empty<object>()); Put(s, "Beds", Array.Empty<object>()); Put(s, "MedicalBeds", Array.Empty<object>());
        Put(s, "JumpSeats", 0); Put(s, "EjectionSeats", 0); Put(s, "EscapePods", 0); Put(s, "TotalBeds", 0);
    }
    private static void EnsureStorage(Dictionary<string, object?> v)
    {
        if (v.GetValueOrDefault("SuitStorage") is Dictionary<string, object?> suit) { Put(suit, "Lockers", 0); Put(suit, "SlotsTotal", 0); Put(suit, "ByLocker", Array.Empty<object>()); }
        var weapon = Map(v, "WeaponStorage"); Put(weapon, "ByLocker", Array.Empty<object>());
    }
    private static void EnsureLoadout(Dictionary<string, object?> v)
    {
        if (v.GetValueOrDefault("Loadout") is object[] loadout) foreach (var entry in loadout.OfType<Dictionary<string, object?>>()) CompleteEntry(entry);
    }
    private static void CompleteEntry(Dictionary<string, object?> e)
    {
        e["Editable"] = Convert.ToBoolean(e.GetValueOrDefault("Editable") ?? false); e["EditableChildren"] = Convert.ToBoolean(e.GetValueOrDefault("EditableChildren") ?? false);
        Put(e, "CompatibleTypes", Array.Empty<object>());
        if (e.GetValueOrDefault("Loadout") is object[] nested) { foreach (var child in nested.OfType<Dictionary<string, object?>>()) CompleteEntry(child); var weapons=nested.OfType<Dictionary<string,object?>>().Where(child=>string.Equals(Convert.ToString(child.GetValueOrDefault("Type")),"WeaponGun",StringComparison.OrdinalIgnoreCase)).Select(child=>(object)Obj(("UUID",child.GetValueOrDefault("UUID")),("ClassName",child.GetValueOrDefault("ClassName")),("Name",child.GetValueOrDefault("Name")),("Dps",child.GetValueOrDefault("DpsTotal")??0d),("SustainedDps",child.GetValueOrDefault("SustainedDpsTotal")??0d),("Alpha",child.GetValueOrDefault("AlphaTotal")??0d),("IsPilotSlaveable",child.GetValueOrDefault("IsPilotSlaveable")??false))).ToArray();if(weapons.Length>0)e["Weapons"]=weapons; }
    }
    private static void EnsureSystems(Dictionary<string, object?> v)
    {
        var systems = Map(v, "Systems");
        Summary(systems, "FuelIntakes", Obj(("FuelPushRate", 0d))); Summary(systems, "HydrogenFuelTanks", Obj(("Capacity", 0d)));
        Summary(systems, "QuantumFuelTanks", Obj(("Capacity", 0d))); Summary(systems, "MissileRacks", Obj(("Count", 0)));
        Summary(systems, "Missiles", Obj(("Count", 0))); var fallbackWeaponry = Weaponry(); var weaponry=Map(v,"Weaponry");foreach(var pair in fallbackWeaponry)Put(weaponry,pair.Key,pair.Value);CompleteWeaponry(weaponry); Summary(systems, "Weapons", weaponry);
        if(v.GetValueOrDefault("CargoGrids") is object[] {Length:0} && Map(systems,"CargoGrids").GetValueOrDefault("Ports") is IEnumerable<object> cargo) v["CargoGrids"]=cargo.OfType<Dictionary<string,object?>>().Select(Cargo).Cast<object>().ToArray();
    }
    private static void CompleteWeaponry(Dictionary<string,object?> w){var fixedWeapons=Map(w,"FixedWeapons");if(fixedWeapons.GetValueOrDefault("Weapons") is not object[] weapons||weapons.Length==0){if(w.GetValueOrDefault("Weapons") is object[] raw&&raw.Length>0)fixedWeapons["Weapons"]=weapons=raw.OfType<Dictionary<string,object?>>().Select(value=>(object)Obj(("UUID",value.GetValueOrDefault("UUID")),("ClassName",value.GetValueOrDefault("ClassName")),("Name",value.GetValueOrDefault("Name")??value.GetValueOrDefault("ClassName")),("Dps",value.GetValueOrDefault("DpsTotal")??0d),("SustainedDps",value.GetValueOrDefault("SustainedDpsTotal")??0d),("Alpha",value.GetValueOrDefault("AlphaTotal")??0d))).ToArray();}weapons=fixedWeapons.GetValueOrDefault("Weapons") as object[]??Array.Empty<object>();var rows=weapons.OfType<Dictionary<string,object?>>().ToArray();fixedWeapons["DpsTotal"]=Math.Round(rows.Sum(value=>Convert.ToDouble(value.GetValueOrDefault("Dps")??0d)),1);fixedWeapons["SustainedDpsTotal"]=Math.Round(rows.Sum(value=>Convert.ToDouble(value.GetValueOrDefault("SustainedDps")??0d)),1);fixedWeapons["AlphaTotal"]=Math.Round(rows.Sum(value=>Convert.ToDouble(value.GetValueOrDefault("Alpha")??0d)),1);w["PilotDps"]=fixedWeapons["DpsTotal"];w["PilotSustainedDps"]=fixedWeapons["SustainedDpsTotal"];w["PilotAlpha"]=fixedWeapons["AlphaTotal"];w.Remove("Weapons");w.Remove("WeaponCount");var missiles=Map(w,"Missiles");Put(missiles,"Count",0);var damage=Map(missiles,"Damage");foreach(var k in new[]{"Physical","Energy","Distortion","Thermal","Biochemical","Stun","Total"})Put(damage,k,0d);}
    private static void EnsureEnergy(Dictionary<string,object?> v)
    {
        foreach(var key in new[]{"Cooling","Power"}) if(v.GetValueOrDefault(key) is Dictionary<string,object?> x) foreach(var group in x.Values.OfType<Dictionary<string,object?>>())Put(group,"WeaponMining",0d);
        if(v.GetValueOrDefault("Emission") is Dictionary<string,object?> em)foreach(var key in new[]{"EmSegmentGroupsQuantum","EmSegmentGroupsShields"})Put(Map(em,key),"WeaponMining",0d);
        Put(Map(v,"PowerPools"),"WeaponMining",Obj(("ItemType","WeaponMining"),("Size",-1),("Segments",0d)));
    }
    private static void EnsureTurrets(Dictionary<string,object?> v)
    {
        foreach(var key in new[]{"MannedTurrets","RemoteTurrets","PdcTurrets"})if(v.GetValueOrDefault(key) is object[] values)foreach(var t in values.OfType<Dictionary<string,object?>>()){
            foreach(var s in new[]{"PartName","HardpointName","DisplayName","TurretClassName","TurretType"})Put(t,s,"");foreach(var n in new[]{"Size","MountCount"})Put(t,n,0);foreach(var n in new[]{"DpsTotal","SustainedDpsTotal","AlphaTotal"})Put(t,n,0d);
            Put(t,"Mounts",Array.Empty<object>());Put(t,"WeaponSizes",Array.Empty<object>());Put(t,"PayloadSizes",Array.Empty<object>());Put(t,"PayloadTypes",Array.Empty<object>());Put(t,"Weapons",Array.Empty<object>());Put(t,"Gimballed",false);Put(t,"Turret",true);t["Fixed"]=Convert.ToBoolean(t.GetValueOrDefault("Fixed") is bool b?b:false);Put(t,"IsPilotSlaveable",false);if(t.GetValueOrDefault("Mounts") is object[] mounts)foreach(var m in mounts.OfType<Dictionary<string,object?>>())CompleteMount(m);
        }
    }
    private static void CompleteMount(Dictionary<string,object?> m){Put(m,"HardpointName","");Put(m,"DisplayName",m.GetValueOrDefault("Name")??"");Put(m,"MountClassName",m.GetValueOrDefault("ClassName")??"");Put(m,"MountType",$"{m.GetValueOrDefault("Type")}.{m.GetValueOrDefault("SubType")}".Trim('.'));foreach(var k in new[]{"Size","MinSize","MaxSize"})Put(m,k,m.GetValueOrDefault("MaxSize")??0);if(m.GetValueOrDefault("CompatibleTypes") is object[] compatible){var types=compatible.OfType<Dictionary<string,object?>>().SelectMany(value=>value.GetValueOrDefault("SubTypes") is object[] subs&&subs.Length>0?subs.Select(sub=>(object)$"{value.GetValueOrDefault("Type")}.{sub}"):new[]{value.GetValueOrDefault("Type")!}).Where(value=>value is not null).ToArray();m["Types"]=types;}var ownType=Convert.ToString(m.GetValueOrDefault("Type"))??"";var values=ownType.StartsWith("WeaponGun",StringComparison.OrdinalIgnoreCase)&&!string.IsNullOrWhiteSpace(Convert.ToString(m.GetValueOrDefault("ClassName")))?new[]{m}:m.GetValueOrDefault("Loadout") is object[] payload&&payload.Length>0?payload.OfType<Dictionary<string,object?>>().ToArray():string.IsNullOrWhiteSpace(Convert.ToString(m.GetValueOrDefault("ClassName")))?Array.Empty<Dictionary<string,object?>>():new[]{m};if(values.Length>0){m["PayloadClassNames"]=values.Select(value=>value.GetValueOrDefault("ClassName")).Where(value=>value is not null).ToArray()!;m["PayloadSizes"]=values.Select(value=>value.GetValueOrDefault("MaxSize")??0).Cast<object>().ToArray();m["WeaponSizes"]=m["PayloadSizes"];m["PayloadTypes"]=values.Select(value=>Convert.ToString(value.GetValueOrDefault("Type"))??"").Where(value=>value.Length>0).Distinct().Cast<object>().ToArray();}foreach(var k in new[]{"Types","PayloadClassNames","PayloadSizes","PayloadTypes","WeaponSizes"})Put(m,k,Array.Empty<object>());}
    private static void Summary(Dictionary<string, object?> systems, string key, Dictionary<string, object?> fallback)
    { var bucket = Map(systems, key); if (bucket.GetValueOrDefault("Summary") is not Dictionary<string, object?> summary) bucket["Summary"] = summary = Obj(); foreach (var p in fallback) Put(summary, p.Key, p.Value); }
    private static Dictionary<string,object?> Cargo(Dictionary<string,object?> p)=>Obj(("UUID",p.GetValueOrDefault("UUID")),("Class",p.GetValueOrDefault("ClassName")),("SCU",0d),("Capacity",0d),("CapacityName","SCU"),("X",0d),("Y",0d),("Z",0d),("IsOpenContainer",false),("IsExternalContainer",false),("IsClosedContainer",true),("MinSize",Obj(("X",0d),("Y",0d),("Z",0d))),("MaxSize",Obj(("X",0d),("Y",0d),("Z",0d))));
    private static Dictionary<string, object?> Weaponry() => Obj(("FixedWeapons", Obj(("DpsTotal",0d),("SustainedDpsTotal",0d),("AlphaTotal",0d),("Weapons",Array.Empty<object>()))), ("Missiles", Obj(("Count",0),("Damage",Obj()))), ("PilotAlpha", 0d), ("PilotDps", 0d), ("PilotSustainedDps", 0d), ("TotalMissiles", 0), ("TurretAlpha", 0d), ("TurretDps", 0d), ("TurretSustainedDps", 0d));
    private static Dictionary<string, object?> Axes(double n=0) => Obj(("Pitch",n),("Yaw",n),("Roll",n));
    private static Dictionary<string, object?> Thrust(double n=0) => Obj(("Main",n),("Retro",n),("Vtol",n),("Maneuver",n));
    private static Dictionary<string, object?> Map(Dictionary<string, object?> d,string k){ if(d.GetValueOrDefault(k) is Dictionary<string,object?> x)return x; d[k]=x=Obj(); return x; }
    private static void Put(Dictionary<string, object?> d,string k,object? v){if(!d.ContainsKey(k)||d[k] is null)d[k]=v;}
    private static Dictionary<string, object?> Obj(params (string Key, object? Value)[] p)=>p.ToDictionary(x=>x.Key,x=>x.Value);
}
