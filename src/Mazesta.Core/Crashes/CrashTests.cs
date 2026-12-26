namespace Mazesta.Core.Crashes;

/// <summary>Which of the app's tests exercise what a stop code's usual causes name. A driver, BIOS, program or device cause has no test here,
/// so it gets none: running an unrelated one would look like a check of it.</summary>
public static class CrashTests
{
    public static IReadOnlyList<string> For(IEnumerable<CrashCause> causes) => [.. causes.SelectMany(c => c switch
    {
        CrashCause.Ram => ["memory.pattern"],
        CrashCause.Gpu or CrashCause.GpuDriver => ["gpu.steady", "gpu.vram"],
        CrashCause.Cpu or CrashCause.Overclock => ["cpu.stress", "cpu.singlecore"],
        CrashCause.Heat => ["cpu.stress", "gpu.thermal"],
        CrashCause.Psu => ["power.combined"],
        CrashCause.Storage or CrashCause.StorageCable => ["storage.smart", "storage.sequential"],
        CrashCause.SystemFiles => ["windows.sfc", "windows.dism"],
        _ => Array.Empty<string>(),
    }).Distinct()];
}
