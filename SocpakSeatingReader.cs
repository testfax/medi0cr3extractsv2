using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;

namespace Medi0cr3ExtractsV2;

internal static class SocpakSeatingReader
{
    public static object[] ReadBeds(string assetsRoot, JsonElement entity)
    {
        var beds = new List<object>();
        foreach (var reference in JsonQuery.ObjectsOfType(entity, "SVehicleObjectContainerParams"))
        {
            var file = JsonQuery.Text(reference, "fileName");
            var section = JsonQuery.Text(reference, "boneName") ?? "";
            if (string.IsNullOrWhiteSpace(file)) continue;
            var path = Resolve(assetsRoot, file);
            if (path is null) continue;
            foreach (var className in ReadObjectTypes(path))
            {
                if (!IsBed(className)) continue;
                var tier = MedicalTier(className);
                var row = new Dictionary<string, object?>
                {
                    ["HardpointName"] = section, ["ClassName"] = className,
                    ["BedType"] = BedType(className), ["IsMedical"] = tier is not null
                };
                if (tier is not null) row["MedicalTier"] = tier;
                beds.Add(row);
            }
        }
        return beds.ToArray();
    }

    private static IEnumerable<string> ReadObjectTypes(string path)
    {
        XDocument? document = null;
        try
        {
            using var zip = ZipFile.OpenRead(path);
            var entry = zip.Entries.FirstOrDefault(value => value.Name.EndsWith("_editor.xml", StringComparison.OrdinalIgnoreCase));
            if (entry is null) return [];
            using var stream = entry.Open(); document = XDocument.Load(stream, LoadOptions.None);
        }
        catch { return []; }
        return document.Descendants().Where(value => value.Name.LocalName == "Object")
            .Select(value => value.Attribute("type")?.Value).Where(value => !string.IsNullOrWhiteSpace(value)).Cast<string>().ToArray();
    }

    private static bool IsBed(string value) => value.StartsWith("Bed_", StringComparison.Ordinal) ||
        (value.Contains("Med_Bed", StringComparison.Ordinal) && !new[] { "Console_", "ControlPanel_", "SCItemDisplayScreen_", "Cupboard_" }.Any(value.StartsWith));
    private static string BedType(string value) { var lower=value.ToLowerInvariant(); return lower.Contains("medical")||lower.Contains("med_bed")||lower.Contains("medbed")?"Medical":lower.Contains("bunk")?"Bunk":lower.Contains("double")?"Double":lower.Contains("capsule")?"Capsule":lower.Contains("frameless")?"Frameless":"Single"; }
    private static string? MedicalTier(string value)
    {
        var match=System.Text.RegularExpressions.Regex.Match(value,@"_t([123])_",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if(match.Success)return "T"+match.Groups[1].Value;
        match=System.Text.RegularExpressions.Regex.Match(value,@"_tier_*([123])$",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return match.Success?"T"+match.Groups[1].Value:null;
    }
    private static string? Resolve(string root,string relative)
    {
        var normalized=relative.Replace('/',Path.DirectorySeparatorChar).Replace('\\',Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
        foreach(var path in new[]{Path.Combine(root,"Data",normalized),Path.Combine(root,normalized)})if(File.Exists(path))return path;
        return null;
    }
}
