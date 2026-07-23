using System.Runtime.InteropServices;

namespace Medi0cr3ExtractsV2;

internal sealed class HardwareBudget
{
    public int Workers { get; }
    public long AvailableBytes { get; }
    public long MemoryLimitBytes { get; }

    public HardwareBudget(int workers, int memoryUsePercent)
    {
        Workers = Math.Clamp(workers, 1, Environment.ProcessorCount);
        AvailableBytes = GetAvailablePhysicalMemory();
        MemoryLimitBytes = Math.Max(512L << 20, AvailableBytes * memoryUsePercent / 100);
    }

    public ParallelOptions Parallel(CancellationToken token = default) => new()
    {
        MaxDegreeOfParallelism = Workers,
        CancellationToken = token
    };

    public async ValueTask WaitForMemoryAsync(CancellationToken token)
    {
        while (GC.GetGCMemoryInfo().HeapSizeBytes > MemoryLimitBytes)
        {
            await Task.Delay(50, token);
        }
    }

    private static long GetAvailablePhysicalMemory()
    {
        if (!OperatingSystem.IsWindows()) return GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        var status = new MemoryStatusEx();
        return GlobalMemoryStatusEx(status) ? checked((long)status.AvailPhys) : GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx([In, Out] MemoryStatusEx status);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private sealed class MemoryStatusEx
    {
        public uint Length = (uint)Marshal.SizeOf<MemoryStatusEx>();
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }
}
