using System.Text.Json;

namespace Medi0cr3ExtractsV2;

internal static class Application
{
    public static async Task<int> RunAsync(string[] args)
    {
        var interactive = args.Length == 0;
        var command = args.FirstOrDefault()?.ToLowerInvariant() ?? "interactive";
        try
        {
            var settingsPath = Path.Combine(AppContext.BaseDirectory, "extractor.settings.json");
            if (!File.Exists(settingsPath)) settingsPath = Path.Combine(Environment.CurrentDirectory, "extractor.settings.json");
            var settings = Settings.Load(settingsPath);
            var pipeline = new Pipeline(settings);
            if (command is "help" or "--help" or "-h") { PrintHelp(); return 0; }
            if (command == "doctor") await pipeline.DoctorAsync();
            else if (command == "full") await pipeline.FullAsync();
            else if (command == "resume") await pipeline.ResumeAsync();
            else if (command == "compare-v1")
            {
                if (args.Length < 2) throw new ArgumentException("compare-v1 requires the path to a v1 output directory");
                return await RegressionComparer.CompareAsync(args[1], settings.Output) ? 0 : 1;
            }
            else if (command == "self-test") await SelfTests.RunAsync();
            else if (command == "interactive")
            {
                await pipeline.DoctorAsync();
                if (pipeline.HasExistingExtraction)
                {
                    Console.Write("An existing DataCore extraction was found. Resume enrichment without extracting again? [Y/N]: ");
                    if ((Console.ReadLine() ?? "").Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase)) await pipeline.ResumeAsync(true);
                    else Console.WriteLine("Resume cancelled. Use 'full' to intentionally start over.");
                }
                else
                {
                    Console.Write("All checks passed. Start the complete non-graphical extraction? [Y/N]: ");
                    if ((Console.ReadLine() ?? "").Trim().StartsWith("y", StringComparison.OrdinalIgnoreCase)) await pipeline.FullAsync(true);
                    else Console.WriteLine("Extraction cancelled.");
                }
            }
            else { Console.Error.WriteLine($"Unknown command: {command}"); PrintHelp(); return 2; }
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine($"FAILED: {ex.Message}"); return 1; }
        finally
        {
            if (interactive && !Console.IsInputRedirected) { Console.Write("Press any key to close..."); Console.ReadKey(true); }
        }
    }

    private static void PrintHelp() => Console.WriteLine("medi0cr3extractsv2\n  full              Clean, complete non-graphical export\n  resume            Rebuild outputs from an existing DataCore extraction\n  compare-v1 PATH   Deep-compare output with a v1 output directory\n  doctor            Validate requirements\n  self-test         Run synthetic parser tests");
}

internal sealed class Settings
{
    public string DataP4k { get; set; } = "";
    public string StarBreaker { get; set; } = "tools/StarBreaker/starbreaker.exe";
    public string WorkDirectory { get; set; } = "work";
    public string OutputDirectory { get; set; } = "output";
    public int WorkerCount { get; set; } = 32;
    public int MemoryUsePercent { get; set; } = 70;
    public int MinimumFreeSpaceGb { get; set; } = 100;
    public string Root { get; private set; } = "";
    public string Work => Resolve(WorkDirectory);
    public string Output => Resolve(OutputDirectory);

    public static Settings Load(string path)
    {
        var value = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true, AllowTrailingCommas = true }) ?? throw new InvalidDataException("Invalid settings");
        value.Root = Path.GetDirectoryName(Path.GetFullPath(path))!;
        value.DataP4k = value.ResolveConfigured(value.DataP4k);
        value.StarBreaker = value.ResolveConfigured(value.StarBreaker);
        value.WorkerCount = Math.Clamp(value.WorkerCount <= 0 ? Environment.ProcessorCount : value.WorkerCount, 1, Environment.ProcessorCount);
        value.MemoryUsePercent = Math.Clamp(value.MemoryUsePercent, 25, 90);
        return value;
    }
    private string ResolveConfigured(string value) { value = Environment.ExpandEnvironmentVariables(value); return Path.GetFullPath(Path.IsPathRooted(value) ? value : Path.Combine(Root, value)); }
    private string Resolve(string value) => Path.GetFullPath(Path.Combine(Root, value));
}
