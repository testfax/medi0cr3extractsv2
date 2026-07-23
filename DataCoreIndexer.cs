using System.Collections.Concurrent;
using System.Text.Json;

namespace Medi0cr3ExtractsV2;
internal static class DataCoreIndexer
{
    internal sealed record Summary(int RecordCount, int Categories, int VehicleCount);

    public static async Task<Summary> BuildAsync(string recordsRoot, string outputRoot, int workers)
    {
        var files = Directory.EnumerateFiles(recordsRoot, "*.json", SearchOption.AllDirectories).ToArray();
        var categories = new ConcurrentDictionary<string, ConcurrentBag<string>>(StringComparer.OrdinalIgnoreCase);
        var vehicles = new ConcurrentBag<string>(); var processed = 0;
        using var timer = new Timer(_ => Console.Write($"\r[Indexes] {Volatile.Read(ref processed):N0}/{files.Length:N0}   "), null, 250, 500);
        await Parallel.ForEachAsync(files, new ParallelOptions { MaxDegreeOfParallelism = workers }, (file, _) =>
        {
            try
            {
                var relative = Path.GetRelativePath(recordsRoot, file).Replace('\\', '/');
                var category = Category(relative);
                categories.GetOrAdd(category, _ => []).Add(file);
                if (relative.Contains("/entities/spaceships/", StringComparison.OrdinalIgnoreCase) || relative.Contains("/entities/groundvehicles/", StringComparison.OrdinalIgnoreCase)) vehicles.Add(file);
            }
            finally { Interlocked.Increment(ref processed); }
            return ValueTask.CompletedTask;
        });
        timer.Change(Timeout.Infinite, Timeout.Infinite); Console.WriteLine($"\r[Indexes] {files.Length:N0}/{files.Length:N0}");
        var indexRoot = Path.Combine(outputRoot, "indexes"); Directory.CreateDirectory(indexRoot);
        await Parallel.ForEachAsync(categories, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(workers, 8) }, async (pair, _) => await WriteArrayAsync(Path.Combine(indexRoot, Safe(pair.Key) + ".json"), pair.Value));
        return new Summary(files.Length, categories.Count, vehicles.Count);
    }

    private static async Task WriteArrayAsync(string output, IEnumerable<string> files)
    {
        await using var stream = File.Create(output); using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }); writer.WriteStartArray();
        foreach (var file in files.Order(StringComparer.OrdinalIgnoreCase))
        {
            using var doc = JsonDocument.Parse(await File.ReadAllBytesAsync(file));
            doc.RootElement.WriteTo(writer);
            // Utf8JsonWriter otherwise retains an entire multi-gigabyte category
            // index in its pooled buffer before the final flush.
            await writer.FlushAsync();
        }
        writer.WriteEndArray(); await writer.FlushAsync();
    }
    private static string Category(string relative) { var marker = "libs/foundry/records/"; var i = relative.IndexOf(marker, StringComparison.OrdinalIgnoreCase); if (i >= 0) return relative[(i + marker.Length)..].Split('/')[0]; return relative.Split('/')[0]; }
    private static string Safe(string value) => string.Concat(value.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : char.ToLowerInvariant(c)));
}
