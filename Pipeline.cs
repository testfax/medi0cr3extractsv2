using System.Text.Json;

namespace Medi0cr3ExtractsV2;
internal sealed class Pipeline(Settings settings)
{
    private readonly ProcessRunner processes = new();
    private readonly HardwareBudget hardware = new(settings.WorkerCount, settings.MemoryUsePercent);
    private string Assets => Path.Combine(settings.Output, "non-graphical-files");
    private string Records => Path.Combine(settings.Output, "datacore");
    public bool HasExistingExtraction => Directory.Exists(Records) && Directory.EnumerateFiles(Records, "*.json", SearchOption.AllDirectories).Any();

    public Task DoctorAsync()
    {
        RequireFile(settings.DataP4k, "Data.p4k"); RequireFile(settings.StarBreaker, "StarBreaker");
        var drive = new DriveInfo(Path.GetPathRoot(settings.Root)!);
        Console.WriteLine($"  [OK] Data.p4k\n  [OK] StarBreaker\n  [OK] CPUs: {Environment.ProcessorCount}; workers: {hardware.Workers}\n  [OK] available RAM: {hardware.AvailableBytes / 1_073_741_824d:N1} GiB; managed ceiling: {hardware.MemoryLimitBytes / 1_073_741_824d:N1} GiB ({settings.MemoryUsePercent}%)\n  [OK] free space: {drive.AvailableFreeSpace / 1_000_000_000d:N1} GB");
        if (drive.AvailableFreeSpace < settings.MinimumFreeSpaceGb * 1_000_000_000L) Console.WriteLine($"  [WARN] Less than {settings.MinimumFreeSpaceGb} GB free");
        return Task.CompletedTask;
    }

    public async Task FullAsync(bool validated = false)
    {
        if (!validated) await DoctorAsync();
        SafeDirectories.Reset(settings.Root, settings.Work); SafeDirectories.Reset(settings.Root, settings.Output);
        Console.WriteLine("[1/6] Extracting non-graphical archive content");
        const string nonGraphical = @"(?i)\.(xml|ini|socpak|json|cfg|txt|csv|lua)$";
        await processes.RunAsync(settings.StarBreaker, ["p4k", "extract", "--p4k", settings.DataP4k, "--output", Assets, "--regex", nonGraphical, "--max-threads", settings.WorkerCount.ToString(), "--convert", "cryxml"], settings.Root, "Archive");

        Console.WriteLine("[2/6] Exporting every DataCore record as native JSON");
        await processes.RunAsync(settings.StarBreaker, ["dcb", "extract", "--p4k", settings.DataP4k, "--output", Records, "--format", "json"], settings.Root, "DataCore");

        await BuildOutputsAsync();
    }

    public async Task ResumeAsync(bool validated = false)
    {
        if (!validated) await DoctorAsync();
        if (!HasExistingExtraction) throw new InvalidOperationException("No existing DataCore extraction was found. Run the full workflow first.");
        if (!Directory.Exists(Assets)) throw new InvalidOperationException("The existing non-graphical archive extraction is missing. Run the full workflow first.");
        Console.WriteLine("[Resume] Reusing the existing archive and  DataCore extraction; no P4K extraction will run.");
        await BuildOutputsAsync();
    }

    private async Task BuildOutputsAsync()
    {
        Console.WriteLine("[3/6] Building parallel category indexes");
        var summary = await DataCoreIndexer.BuildAsync(Records, settings.Output, settings.WorkerCount);
        Console.WriteLine($"[Indexes] {summary.RecordCount:N0} records, {summary.Categories:N0} categories, {summary.VehicleCount:N0} vehicle definitions");

        Console.WriteLine("[4/6] Building enriched datasets");
        var catalog = await DataCoreCatalog.BuildAsync(Records, hardware);
        var localization = await LocalizationCatalog.LoadAsync(Assets, hardware.Workers);
        var tags = await TagCatalog.BuildAsync(catalog, hardware);
        Console.WriteLine($"[Catalog] {localization.Count:N0} localization labels and {tags.Count:N0} tags loaded");
        var exactManufacturers = await ExactManufacturerExporter.ExportAsync(catalog, localization, settings.Output, hardware);
        var exactCommodities = await ExactCommodityExporter.ExportAsync(catalog, localization, settings.Output);
        var exactFactions = await ExactFactionExporter.ExportAsync(catalog, localization, settings.Output);
        var exactResources = await ExactResourceExporter.ExportAsync(catalog, localization, settings.Output, hardware);
        var exactItems = await ExactItemExporter.ExportAsync(catalog, localization, tags, settings.Output, hardware);
        var exactStructured = await ExactStructuredExporter.ExportAsync(catalog, localization, tags, settings.Output, hardware);
        var positions = await StarmapPositionExporter.ExportAsync(Assets, Path.Combine(settings.Output, "starmap.json"), Path.Combine(settings.Output, "starmap_positions.json"), catalog);
        var exactVehicles = await ExactVehicleExporter.ExportAsync(catalog, localization, Assets, settings.Output, hardware);
        await NativeSupportExporter.ExportAsync(localization, tags, settings.Output);
        await NativeSupportExporter.ExportCommodityLocationsAsync(settings.Output);
        Console.WriteLine($"[Enrichment] {exactVehicles:N0} ships/vehicles, {exactItems.Items:N0} items, {exactItems.FpsItems:N0} FPS items, {exactItems.ShipItems:N0} ship items");
        Console.WriteLine($"[Enrichment] {exactStructured.Blueprints:N0} blueprints, {exactStructured.Contracts:N0} contracts, {exactStructured.Starmap:N0} starmap objects, {exactStructured.TradeLocations:N0} trade locations, {exactCommodities:N0} commodities");
        Console.WriteLine($"[Exact schema] {exactManufacturers:N0} manufacturers, {exactCommodities:N0} commodities, {exactFactions:N0} factions");
        Console.WriteLine($"[Exact schema] {exactResources.Resources:N0} resources, {exactResources.Locations:N0} resource locations");
        Console.WriteLine($"[Exact schema] {exactStructured.Blueprints:N0} blueprints, {exactStructured.Contracts:N0} contracts, {exactStructured.Starmap:N0} starmap objects, {exactStructured.TradeLocations:N0} trade locations");
        Console.WriteLine($"[Starmap positions] {positions.Entities:N0} entities, {positions.Connections:N0} jump connections");

        Console.WriteLine("[5/6] Generating SOC location aliases");
        var aliases = await NativeAliasGenerator.GenerateAsync(Assets, Records, Path.Combine(settings.Output, "location_aliases.json"), settings.WorkerCount);

        Console.WriteLine("[6/6] Validating export completeness");
        if (summary.RecordCount < 10_000) throw new InvalidDataException($"DataCore export is unexpectedly small: {summary.RecordCount:N0}");
        if (summary.VehicleCount == 0) throw new InvalidDataException("No ship or ground-vehicle records were indexed");
        if (exactVehicles == 0 || exactItems.Items == 0) throw new InvalidDataException("Enriched ship/item datasets are empty");
        if (aliases == 0) throw new InvalidDataException("No location aliases were generated");
        CompatibilityValidator.Validate(settings.Output);
        File.WriteAllText(Path.Combine(settings.Output, "export-summary.json"), JsonSerializer.Serialize(new { generatedAt = DateTimeOffset.UtcNow, summary.RecordCount, summary.Categories, summary.VehicleCount, ships = exactVehicles, items = exactItems, structured = exactStructured, commodities = exactCommodities, resources = exactResources, manufacturers = exactManufacturers, factions = exactFactions, aliasCount = aliases, workers = hardware.Workers, memoryUsePercent = settings.MemoryUsePercent, memoryCeilingBytes = hardware.MemoryLimitBytes, graphicalAssetsIncluded = false }, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"COMPLETE: non-graphical export written to {settings.Output}");
    }

    private static void RequireFile(string path, string name) { if (!File.Exists(path)) throw new FileNotFoundException($"{name} not found", path); }
}
