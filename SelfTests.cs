using System.Text.Json;
namespace Medi0cr3ExtractsV2;
internal static class SelfTests
{
    public static async Task RunAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "medi0cr3extractsv2-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var records = Path.Combine(root, "records", "libs", "foundry", "records", "entities", "spaceships"); Directory.CreateDirectory(records);
            await File.WriteAllTextAsync(Path.Combine(records, "ship.json"), "{\"_RecordName_\":\"EntityClassDefinition.TEST_Ship\",\"_RecordId_\":\"1\"}");
            var samples = new Dictionary<string, string>
            {
                ["entities/items/fps/armor/item.json"] = "Item",
                ["entities/items/ships/components/component.json"] = "ShipItem",
                ["crafting/blueprints/test.json"] = "Blueprint",
                ["contracts/contractgenerator/test.json"] = "Contract",
                ["starmap/objects/test.json"] = "Starmap",
                ["resourcetypedatabase/resources/test.json"] = "Commodity",
                ["missionlocation/test.json"] = "TradeLocation",
                ["scitemmanufacturer/test.json"] = "Manufacturer",
                ["faction/test.json"] = "Faction"
            };
            foreach (var sample in samples) { var path = Path.Combine(root, "records", sample.Key.Replace('/', Path.DirectorySeparatorChar)); Directory.CreateDirectory(Path.GetDirectoryName(path)!); var type = sample.Value == "Commodity" ? "ResourceType" : sample.Value; await File.WriteAllTextAsync(path, $"{{\"_RecordName_\":\"{sample.Value}\",\"_RecordId_\":\"{Guid.NewGuid()}\",\"_Type_\":\"{type}\",\"displayName\":\"Test\",\"position\":{{\"x\":1}}}}"); }
            var tagPath = Path.Combine(root, "records", "tagdatabase", "tags.json"); Directory.CreateDirectory(Path.GetDirectoryName(tagPath)!);
            await File.WriteAllTextAsync(tagPath, "{\"_RecordName_\":\"TagDatabase.Test\",\"_RecordId_\":\"10000000-0000-0000-0000-000000000000\",\"_RecordValue_\":{\"_Type_\":\"TagDatabase\",\"tags\":[{\"_Type_\":\"Tag\",\"_RecordName_\":\"Tag.Rare\",\"_RecordId_\":\"20000000-0000-0000-0000-000000000000\",\"tagName\":\"Rare\",\"children\":[]}]}}" );
            var entityPath = Path.Combine(root, "records", "entities", "items", "test_native_item.json"); Directory.CreateDirectory(Path.GetDirectoryName(entityPath)!);
            await File.WriteAllTextAsync(entityPath, "{\"_RecordName_\":\"EntityClassDefinition.TEST_NativeItem\",\"_RecordId_\":\"30000000-0000-0000-0000-000000000000\",\"_RecordValue_\":{\"_Type_\":\"EntityClassDefinition\",\"Components\":{\"SAttachableComponentParams\":{\"AttachDef\":{\"Type\":\"WeaponPersonal\",\"SubType\":\"Pistol\",\"Size\":1,\"Grade\":1,\"Localization\":{\"Name\":\"@test_label\"},\"Tags\":\"FPS_Test\"}},\"ItemResourceComponentParams\":{\"isResourceNetworked\":true,\"isRelay\":false,\"defaultPriority\":2,\"states\":[{\"_Type_\":\"ItemResourceState\",\"name\":\"Online\",\"deltas\":[{\"_Type_\":\"ItemResourceDeltaConsumption\",\"minimumConsumptionFraction\":0.5,\"consumption\":{\"resource\":\"Power\",\"resourceAmountPerSecond\":[{\"_Type_\":\"SStandardResourceUnit\",\"standardResourceUnits\":10}]}}]}]}}}}" );
            var resourceEntityPath = Path.Combine(root, "records", "entities", "items", "test_resource.json");
            await File.WriteAllTextAsync(resourceEntityPath, "{\"_RecordName_\":\"EntityClassDefinition.TEST_Mineable\",\"_RecordId_\":\"40000000-0000-0000-0000-000000000000\",\"_RecordValue_\":{\"_Type_\":\"EntityClassDefinition\",\"Components\":{\"SAttachableComponentParams\":{\"AttachDef\":{\"Type\":\"Commodity\",\"SubType\":\"Mineable\",\"Localization\":{\"Name\":\"@test_label\"}}},\"ResourceContainer\":{\"_Type_\":\"ResourceContainer\",\"defaultFillFraction\":1,\"capacity\":{\"SStandardCargoUnit\":{\"standardCargoUnits\":1}},\"defaultComposition\":[]}}}}" );
            var harvestablePath = Path.Combine(root, "records", "harvestable", "presets", "test.json"); Directory.CreateDirectory(Path.GetDirectoryName(harvestablePath)!);
            await File.WriteAllTextAsync(harvestablePath, "{\"_RecordName_\":\"HarvestablePreset.TEST_Mineable\",\"_RecordId_\":\"50000000-0000-0000-0000-000000000000\",\"_RecordValue_\":{\"_Type_\":\"HarvestablePreset\",\"entityClass\":{\"_RecordId_\":\"40000000-0000-0000-0000-000000000000\"},\"respawnInSlotTime\":60}}" );
            var providerPath = Path.Combine(root, "records", "harvestable", "providers", "test.json"); Directory.CreateDirectory(Path.GetDirectoryName(providerPath)!);
            await File.WriteAllTextAsync(providerPath, "{\"_RecordName_\":\"HarvestableProviderPreset.HPP_Stanton_Test\",\"_RecordId_\":\"60000000-0000-0000-0000-000000000000\",\"_RecordValue_\":{\"_Type_\":\"HarvestableProviderPreset\",\"harvestableGroups\":[{\"_Type_\":\"HarvestableElementGroup\",\"groupName\":\"Test\",\"groupProbability\":1,\"harvestables\":[{\"_Type_\":\"HarvestableElement\",\"harvestable\":{\"_RecordId_\":\"50000000-0000-0000-0000-000000000000\"},\"relativeProbability\":1}]}]}}" );
            var output = Path.Combine(root, "output"); Directory.CreateDirectory(output);
            var result = await DataCoreIndexer.BuildAsync(Path.Combine(root, "records"), output, 2);
            if (result.RecordCount != 15 || result.VehicleCount != 1) throw new InvalidDataException("Vehicle index test failed");
            var assets = Path.Combine(root, "assets"); var english = Path.Combine(assets, "Data", "Localization", "english"); var chinese = Path.Combine(assets, "Data", "Localization", "chinese_(simplified)"); Directory.CreateDirectory(english); Directory.CreateDirectory(chinese); await File.WriteAllTextAsync(Path.Combine(english, "global.ini"), "test_label=Test Label"); await File.WriteAllTextAsync(Path.Combine(chinese, "global.ini"), "test_label=错误");
            var enriched = await EnrichedExporter.RunAsync(Path.Combine(root, "records"), assets, output, new HardwareBudget(2, 70));
            if (enriched.Ships != 1 || enriched.Items == 0 || enriched.Blueprints == 0 || enriched.Contracts == 0 || enriched.Starmap == 0 || enriched.TradeLocations == 0 || enriched.Commodities == 0) throw new InvalidDataException($"Complete enrichment test failed: {JsonSerializer.Serialize(enriched)}");
            var hardware = new HardwareBudget(2, 70); var catalog = await DataCoreCatalog.BuildAsync(Path.Combine(root, "records"), hardware);
            if (catalog.OfType("Tag").Count != 1 || !catalog.TryById("20000000-0000-0000-0000-000000000000", out _)) throw new InvalidDataException("Nested DataCore catalog test failed");
            var tags = await TagCatalog.BuildAsync(catalog, hardware); if (tags.Count != 1 || tags.Name("20000000-0000-0000-0000-000000000000") != "Rare") throw new InvalidDataException("Tag catalog test failed");
            var localization = await LocalizationCatalog.LoadAsync(assets, 2); if (localization.Translate("@test_label") != "Test Label") throw new InvalidDataException("English localization selection test failed");
            var exactResources = await ExactResourceExporter.ExportAsync(catalog, localization, output, hardware);
            if (exactResources.Resources != 1 || exactResources.Locations != 1) throw new InvalidDataException($"Resource export test failed: {JsonSerializer.Serialize(exactResources)}");
            CompatibilityValidator.Validate(output);
            if (!catalog.TryById("30000000-0000-0000-0000-000000000000", out var itemRecord)) throw new InvalidDataException("Native item lookup test failed");
            var nativeItem = await new NativeItemBuilder(catalog, localization).BuildAsync(itemRecord); if (nativeItem is null || Convert.ToString(nativeItem["classification"]) != "FPS.Weapon.Pistol") throw new InvalidDataException("Native item builder test failed");
            var stdItem = (Dictionary<string, object?>)nativeItem["stdItem"]!; if (stdItem["ResourceNetwork"] is not Dictionary<string, object?> network || network["Usage"] is not Dictionary<string, object?> usage || usage["Power"] is not Dictionary<string, object?> power || Convert.ToDouble(power["Maximum"]) != 10) throw new InvalidDataException("Resource network test failed");
            var exactItems = await ExactItemExporter.ExportAsync(catalog, localization, tags, output, hardware);
            if (exactItems.Items != 2 || exactItems.FpsItems != 1 || exactItems.ShipItems != 0) throw new InvalidDataException("Exact item exporter count test failed");
            using (var itemsDocument = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(output, "items.json"))))
            {
                var first = itemsDocument.RootElement[0];
                if (first.TryGetProperty("data", out _) || first.GetProperty("stdItem").GetProperty("Name").GetString() != "Test Label") throw new InvalidDataException("Exact item schema test failed");
            }
            using var doc = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(output, "ships.json")));
            if (doc.RootElement.GetArrayLength() != 1) throw new InvalidDataException("ships.json test failed");
            Console.WriteLine("Self-test passed.");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
