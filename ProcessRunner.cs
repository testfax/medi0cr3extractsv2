using System.Diagnostics;

namespace Medi0cr3ExtractsV2;
internal sealed class ProcessRunner
{
    public async Task RunAsync(string executable, IEnumerable<string> arguments, string workingDirectory, string label)
    {
        var info = new ProcessStartInfo { FileName = executable, WorkingDirectory = workingDirectory, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        using var process = new Process { StartInfo = info };
        if (!process.Start()) throw new InvalidOperationException($"Could not start {executable}");
        var started = Stopwatch.StartNew(); long lines = 0; string? last = null;
        async Task Pump(StreamReader reader) { while (await reader.ReadLineAsync() is { } line) { Interlocked.Increment(ref lines); if (!string.IsNullOrWhiteSpace(line)) last = line.Trim(); } }
        var stdout = Pump(process.StandardOutput); var stderr = Pump(process.StandardError);
        while (!process.HasExited)
        {
            Console.Write($"\r[{label}] processing; please wait  elapsed {started.Elapsed:hh\\:mm\\:ss}  messages {Interlocked.Read(ref lines):N0}   ");
            await Task.Delay(1000);
        }
        await Task.WhenAll(stdout, stderr, process.WaitForExitAsync()); Console.WriteLine();
        if (process.ExitCode != 0) throw new InvalidOperationException($"{Path.GetFileName(executable)} failed with code {process.ExitCode}: {last}");
        Console.WriteLine($"[{label}] completed in {started.Elapsed:hh\\:mm\\:ss}");
    }
}
