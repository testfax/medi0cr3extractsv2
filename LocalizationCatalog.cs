using System.Collections.Concurrent;

namespace Medi0cr3ExtractsV2;

internal sealed class LocalizationCatalog
{
    private readonly ConcurrentDictionary<string, string> labels;
    private LocalizationCatalog(ConcurrentDictionary<string, string> labels) => this.labels = labels;
    public int Count => labels.Count;
    public IReadOnlyDictionary<string, string> Entries => labels;

    public static async Task<LocalizationCatalog> LoadAsync(string assetsRoot, int workers)
    {
        var labels = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var allFiles = Directory.Exists(assetsRoot) ? Directory.EnumerateFiles(assetsRoot, "*.ini", SearchOption.AllDirectories).ToArray() : [];
        var english = allFiles.Where(IsEnglishLocalization).ToArray();
        var files = english.Length > 0 ? english : allFiles;
        await Parallel.ForEachAsync(files, new ParallelOptions { MaxDegreeOfParallelism = workers }, async (file, token) =>
        {
            var text = System.Text.Encoding.UTF8.GetString(await File.ReadAllBytesAsync(file, token));
            foreach (var line in text.Split('\n'))
            {
                var i = line.IndexOf('=');
                if (i <= 0) continue;
                var key = line[..i].Trim(' ', '\t', '\r', '\n', '\0', '\v');
                var value = line[(i + 1)..].Replace("\\r\\n", "\n").Replace("\\r", "\n").Replace("\\n", "\n").Trim(' ', '\t', '\r', '\n', '\0', '\v');
                if (key.Length > 0) labels.TryAdd(key, value);
            }
        });
        return new LocalizationCatalog(labels);
    }

    private static bool IsEnglishLocalization(string path) => path.Replace('\\', '/').Contains("/Localization/english/", StringComparison.OrdinalIgnoreCase);

    public string? Translate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!value.StartsWith('@')) return value;
        var key = value[1..].Trim();
        if (!labels.TryGetValue(key, out var translated) && !labels.TryGetValue(key + ",P", out translated)) return null;
        translated = translated.Trim(' ', '\t', '\r', '\n', '\0', '\v', '\u00a0');
        return translated is "@LOC_EMPTY" or "@blank_space" ? null : translated;
    }
}
