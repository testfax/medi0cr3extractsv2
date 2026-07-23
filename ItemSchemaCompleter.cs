namespace Medi0cr3ExtractsV2;

internal static class ItemSchemaCompleter
{
    public static void Apply(Dictionary<string, object?> std)
    {
        if (std.GetValueOrDefault("Missile") is Dictionary<string, object?> missile && missile.GetValueOrDefault("Cluster") is Dictionary<string, object?> cluster) Put(cluster, "Size", 0);
        if (std.GetValueOrDefault("TractorBeam") is Dictionary<string, object?> tractor && tractor.GetValueOrDefault("AttachDetach") is Dictionary<string, object?> attach) Put(attach, "AllowActorPortTag", "00000000-0000-0000-0000-000000000000");
        if (std.GetValueOrDefault("Weapon") is Dictionary<string, object?> weapon && weapon.GetValueOrDefault("Modes") is object[] modes)
            foreach (var mode in modes.OfType<Dictionary<string, object?>>()) Put(mode, "MiningExtractorTag", "");
        if (std.GetValueOrDefault("WeaponAttachment") is Dictionary<string, object?> attachment && attachment.GetValueOrDefault("Flashlight") is object[] lights)
            foreach (var light in lights.OfType<Dictionary<string, object?>>()) { Put(light, "Color", new Dictionary<string, object?> { ["R"] = 0, ["G"] = 0, ["B"] = 0 }); Put(light, "ColorCss", "rgb(0,0,0)"); }
        if (std.GetValueOrDefault("WeaponModifier") is Dictionary<string, object?> modifier)
        {
            var stats = Map(modifier, "WeaponStats"); var aim = Map(stats, "Aim"); Put(aim, "HideWeaponInAds", 0);
            var basis = Map(stats, "Base");
            var recoil = Map(stats, "Recoil"); var ar = Map(recoil, "AimRecoil");
            foreach (var key in new[] { "DecayMultiplier", "EndDecayMultiplier", "RandomPitchMultiplier", "RandomYawMultiplier" }) Put(ar, key, 0d);
            foreach (var key in new[] { "MaxMultiplier", "ShotKickFirstMultiplier", "ShotKickMultiplier" }) Put(ar, key, new Dictionary<string, object?> { ["X"] = 0d, ["Y"] = 0d });
            var curve = Map(ar, "CurveRecoil"); foreach(var key in new[]{"DecayStartTimeModifier","MaxDecayTimeModifier","MaxFireTimeModifier","MinDecayTimeModifier","PitchMaxDegreesModifier","RecoilSmoothTimeModifier","RollMaxDegreesModifier","YawMaxDegreesModifier"})Put(curve,key,0d);
        }
    }
    private static Dictionary<string, object?> Map(Dictionary<string, object?> d,string k){if(d.GetValueOrDefault(k) is Dictionary<string,object?> x)return x;d[k]=x=[];return x;}
    private static void Put(Dictionary<string, object?> d,string k,object? v){if(!d.ContainsKey(k)||d[k] is null)d[k]=v;}
}
