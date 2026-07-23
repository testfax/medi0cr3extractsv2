# medi0cr3extractsv2

Standalone Windows exporter for complete non-graphical Star Citizen data. V2 reads `Data.p4k` with StarBreaker, exports every `Game2.dcb` DataCore record as native JSON, creates parallel category indexes and enriched datasets, and generates `location_aliases.json` from extracted SOC containers and starmap records.

V2 intentionally excludes textures, meshes, geometry, materials, shaders, animations, video, music, and audio. It has no Docker, PHP, Composer, ScDataDumper, `unp4k`, or `unforge` dependency.

## Quick start

1. Review `dataP4k` in `extractor.settings.json`.
2. Double-click `medi0cr3extractsv2.exe` or `Run-Full-Export.bat`.

Or use PowerShell:

```powershell
.\medi0cr3extractsv2.exe doctor
.\medi0cr3extractsv2.exe full
```

## Output

- `output/datacore`: every DataCore record as StarBreaker-native JSON.
- `output/non-graphical-files`: extracted XML, INI, SOC pak, JSON, CFG, TXT, CSV, and Lua files.
- `output/indexes`: aggregated JSON arrays organized by Foundry record category.
- `output/ships.json`, `items.json`, `fps-items.json`, `ship-items.json`, `blueprints.json`, `contracts.json`, `starmap.json`, `trade_locations.json`, `manufacturers.json`, and `factions.json`: normalized records with stable identity fields and the complete native record under `data`.
- Matching output directories contain individual normalized records.
- `output/labels.json`: merged localization labels from the extracted INI data.
- `output/starmap_positions.json`: positions indexed by starmap UUID or class name.
- `output/resources/resources.json`: mineable, harvestable, cave-harvestable, and salvageable resource entities.
- `output/resources/locations.json`: resource-provider locations, areas, deposit groups, probabilities, clustering, and harvestable setup data.
- `output/resources/commodities.json` and `commodity_trade_locations.json`: commodity and trading datasets.
- `output/location_aliases.json`: SOC pak, GUID, entity-name, and internal-location aliases.
- `output/export-summary.json`: final counts and validation status.

Archive extraction retains non-graphical XML, INI, SOC pak, JSON, CFG, TXT, CSV, and Lua files under `output/non-graphical-files`. Binary CryXML is converted during extraction.

## Performance

StarBreaker's archive extractor uses all configured CPU workers. Category discovery, enrichment, individual-file generation, and alias generation also use parallel C# workers. `workerCount` defaults to all 32 logical processors. `memoryUsePercent` defaults to 70; the program calculates that ceiling from currently available physical RAM and reports it during `doctor`.

The final compatibility pass parses every required JSON file, checks its root type, rejects empty required datasets, and verifies all individual-record directories before reporting `COMPLETE`.

## Requirements

- Windows x64
- Star Citizen `Data.p4k`
- Adequate free disk space

The shipped executable is self-contained; the .NET SDK is needed only to modify and rebuild the source.

## Attribution

StarBreaker is developed by diogotr7 and contributors and distributed under the MIT License: https://github.com/diogotr7/StarBreaker

Star Citizen game data and trademarks belong to their respective Cloud Imperium Games and Roberts Space Industries rights holders. This is an unofficial data extraction tool.
