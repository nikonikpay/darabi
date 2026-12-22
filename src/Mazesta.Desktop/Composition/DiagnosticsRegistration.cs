using System.IO;
using Mazesta.Core.Time; using Mazesta.Diagnostics; using Mazesta.Diagnostics.Benchmarks; using Mazesta.Diagnostics.Gpu.Benchmarks; using Mazesta.Diagnostics.Cpu; using Mazesta.Diagnostics.Gpu; using Mazesta.Diagnostics.Memory; using Mazesta.Diagnostics.Network; using Mazesta.Diagnostics.Storage; using Mazesta.Diagnostics.Whea;
using Mazesta.Monitoring; using Mazesta.Persistence; using Microsoft.Extensions.DependencyInjection; using Microsoft.Extensions.Logging;
namespace Mazesta.Desktop.Composition;

internal static class DiagnosticsRegistration
{
    /// <summary>
    /// Registers the test engine and every test. The order of the <see cref="ITestExecutor"/> registrations is
    /// the order of the Test Center list, so it runs component by component: CPU, RAM, GPU (the owner's order), storage, network,
    /// then the combined power test that needs both processors, Windows health (sfc, DISM check), then the final SMART re-check.
    /// </summary>
    public static IServiceCollection AddDiagnostics(this IServiceCollection s, AppPaths paths, ILoggerFactory loggers)
    {
        s.AddSingleton(_ => new JsonStore<TestSessionCheckpoint>(Path.Combine(paths.SessionsDir, "test-checkpoint.json"), new SchemaMigrator([new CheckpointV1ToV2()]), TestSessionCheckpoint.CurrentSchemaVersion, loggers.CreateLogger("Diagnostics")));
        s.AddSingleton<IMemoryProbe, Win32MemoryProbe>();
        // What the RAM runs at (speed, and the CL of its profile at that speed): read once when a 3-D scene asks, from the inventory and the modules' SPD, never waited for longer than a few seconds.
        s.AddSingleton<Mazesta.Core.Inventory.MemoryFactsSource>(sp =>
        {
            Mazesta.Core.Inventory.MemoryFacts? facts = null; bool known = false;
            return () =>
            {
                if (known) return facts;
                try
                {
                    var inventory = sp.GetRequiredService<InventoryCache>().GetAsync(); var details = sp.GetRequiredService<HardwareDetailsCache>().GetAsync();
                    if (!Task.WhenAll(inventory, details).Wait(TimeSpan.FromSeconds(10))) return null;
                    facts = Mazesta.Core.Inventory.MemoryFacts.From(inventory.Result, details.Result.Spd); known = true;
                }
                catch (Exception e) when (e is AggregateException or InvalidOperationException) { }
                return facts;
            };
        });
        s.AddSingleton<IHardwareErrorSource, WheaErrorSource>();
        s.AddSingleton<IStorageEventSource, StorageEventSource>();

        s.AddSingleton<ITestExecutor, CpuStressExecutor>();   // the matrix, integer and hashing loads, once three tests, are its stages
        s.AddSingleton<ITestExecutor>(new CpuCoreCycleExecutor());
        s.AddSingleton<ITestExecutor, LinpackExecutor>();
        s.AddSingleton<ITestExecutor, CpuVectorStressExecutor>();
        s.AddSingleton<ITestExecutor, CpuFftExecutor>();
        s.AddSingleton<ITestExecutor>(sp => new CpuRenderExecutor(allThreads: true, sp.GetService<Mazesta.Core.Inventory.MemoryFactsSource>()));   // the render benchmark's work as a test: every tile drawn twice and compared
        s.AddSingleton<ITestExecutor>(sp => new CpuRenderExecutor(allThreads: false, sp.GetService<Mazesta.Core.Inventory.MemoryFactsSource>()));
        s.AddSingleton<ITestExecutor>(sp => Mazesta.Diagnostics.Gpu.Cfd.CpuCfdExecutor.Blast(sp.GetRequiredService<IMemoryProbe>(), sp.GetService<Mazesta.Core.Inventory.MemoryFactsSource>()));   // the simulations, solved repeatedly and compared bit for bit
        s.AddSingleton<ITestExecutor>(sp => Mazesta.Diagnostics.Gpu.Cfd.CpuCfdExecutor.Water(sp.GetRequiredService<IMemoryProbe>(), sp.GetService<Mazesta.Core.Inventory.MemoryFactsSource>()));
        s.AddSingleton<ITestExecutor>(sp => CpuCycle.Standard(sp.GetRequiredService<IMemoryProbe>()));
        s.AddSingleton<ITestExecutor, MemoryPatternExecutor>();
        s.AddSingleton<ITestExecutor, MemorySequenceExecutor>();
        s.AddSingleton<ITestExecutor, MemoryBitFadeExecutor>();
        s.AddSingleton<ITestExecutor>(sp => new MemoryCycleExecutor(sp.GetRequiredService<IMemoryProbe>(), new ProcessMemoryWorkerHost()));
        s.AddSingleton<ITestExecutor>(new GpuStressExecutor(GpuStressProfile.Steady));
        s.AddSingleton<ITestExecutor>(new GpuStressExecutor(GpuStressProfile.Variable));
        s.AddSingleton<ITestExecutor>(new GpuStressExecutor(GpuStressProfile.Pulse));
        s.AddSingleton<ITestExecutor, Mazesta.Diagnostics.Gpu.Scene.ShamsehThermalExecutor>();   // gpu.thermal: the star's fur scene, at the card's power limit
        s.AddSingleton<ITestExecutor, GpuVramExecutor>();
        s.AddSingleton<ITestExecutor, GpuRenderExecutor>();
        s.AddSingleton<ITestExecutor, GpuAiExecutor>();
        s.AddSingleton<ITestExecutor>(new GpuVideoExecutor(Mazesta.Diagnostics.Gpu.Benchmarks.VideoWork.Decode));
        s.AddSingleton<ITestExecutor>(new GpuVideoExecutor(Mazesta.Diagnostics.Gpu.Benchmarks.VideoWork.Encode));
        s.AddSingleton<ITestExecutor, Mazesta.Diagnostics.Gpu.Scene.GpuSceneExecutor>();
        s.AddSingleton<ITestExecutor>(sp => GpuCycle.Standard(sp.GetService<Mazesta.Core.Inventory.MemoryFactsSource>()));
        s.AddSingleton<ITestExecutor, StorageSequentialExecutor>();
        s.AddSingleton<ITestExecutor, StorageSustainedExecutor>();
        s.AddSingleton<ITestExecutor, StorageRandom4kExecutor>();
        s.AddSingleton<ITestExecutor, StorageDailyExecutor>();
        s.AddSingleton<ITestExecutor, StorageSurfaceExecutor>();
        s.AddSingleton<ITestExecutor>(sp => new PowerExecutor(new CpuVectorStressExecutor(ThreadPriority.BelowNormal), new GpuStressExecutor(GpuStressProfile.Steady),
            // On every thread the RAM's half pushed the processor's own load aside (107 W on a 3950X, 142 W without it) and starved the card.
            new MemorySequenceExecutor(sp.GetRequiredService<Mazesta.Diagnostics.Memory.IMemoryProbe>(), Math.Max(1, Environment.ProcessorCount / 4))));
        s.AddSingleton<ITestExecutor>(_ => new DailyUseExecutor());   // the whole machine through a working day's changes of state, after the full-load tests
        s.AddSingleton<Mazesta.Diagnostics.Windows.ICommandRunner, Mazesta.Diagnostics.Windows.ProcessCommandRunner>();
        s.AddSingleton<Mazesta.Core.Gaming.IServiceControl, Mazesta.Diagnostics.Windows.WindowsServiceControl>();
        s.AddSingleton<ITestExecutor, Mazesta.Diagnostics.Windows.SfcExecutor>();
        s.AddSingleton<ITestExecutor, Mazesta.Diagnostics.Windows.DismScanExecutor>();
        // The network's tests come after every part of the machine itself (they measure the line and the router as much as the computer).
        s.AddSingleton<ITestExecutor, LanExecutor>();
        s.AddSingleton<ITestExecutor, NetworkLatencyExecutor>();
        s.AddSingleton<ITestExecutor>(_ => new Diagnostics.Network.InternetSpeedExecutor());
        s.AddSingleton<Mazesta.Core.Providers.INvmeHealthSource>(sp => new Mazesta.Hardware.Details.NvmeHealthReader(sp.GetRequiredService<Mazesta.Hardware.Wmi.IWmiQuery>()));
        s.AddSingleton<Mazesta.Core.Providers.IDriveHealthProvider>(sp => new Mazesta.Hardware.Wmi.WmiDriveHealthProvider(sp.GetRequiredService<Mazesta.Hardware.Wmi.IWmiQuery>()));
        s.AddSingleton<ITestExecutor, SmartCheckExecutor>();   // last: the final SMART re-check sees what the tests did to the drives (spec 4.2, item 11)

        // Benchmarks page order: CPU (single thread, then all threads), memory, the GPU workloads, storage, then the internet link.
        s.AddSingleton<IBenchmark>(new CpuBenchmark(allThreads: false));
        s.AddSingleton<IBenchmark>(new CpuBenchmark(allThreads: true));
        s.AddSingleton<IBenchmark>(sp => new CpuRenderBenchmark(allThreads: false, sp.GetService<Mazesta.Core.Inventory.MemoryFactsSource>()));   // the processor as a renderer: the garden path-traced, progressively
        s.AddSingleton<IBenchmark>(sp => new CpuRenderBenchmark(allThreads: true, sp.GetService<Mazesta.Core.Inventory.MemoryFactsSource>()));
        s.AddSingleton<IBenchmark, SevenZipBenchmark>();
        s.AddSingleton<IBenchmark>(sp => Mazesta.Diagnostics.Gpu.Cfd.CfdSceneBenchmark.Blast(sp.GetRequiredService<IMemoryProbe>(), sp.GetService<Mazesta.Core.Inventory.MemoryFactsSource>()));   // heavy simulations, one row each
        s.AddSingleton<IBenchmark>(sp => Mazesta.Diagnostics.Gpu.Cfd.CfdSceneBenchmark.Water(sp.GetRequiredService<IMemoryProbe>(), sp.GetService<Mazesta.Core.Inventory.MemoryFactsSource>()));
        s.AddSingleton<IBenchmark, MemoryBenchmark>();
        s.AddSingleton<IBenchmark, GpuSceneBenchmark>();
        s.AddSingleton<IBenchmark, GpuFurBenchmark>();   // the temperature test's star: frame rate and its steadiness at the power limit
        s.AddSingleton<IBenchmark, GpuRayTracingBenchmark>();
        s.AddSingleton<IBenchmark, GpuAiBenchmark>();
        s.AddSingleton<IBenchmark, GpuVideoBenchmark>();
        s.AddSingleton<IBenchmark, StorageBenchmark>();
        s.AddSingleton<IBenchmark>(new InternetSpeedBenchmark());
        // Singleton for the same reason as the engine below: a benchmark keeps running, and its result stays, while the page is closed.
        s.AddSingleton<WorkloadGate>();   // one load at a time across tests, benchmarks and GPU tuning
        s.AddSingleton(sp => new BenchmarkRunner(sp.GetRequiredService<IEnumerable<IBenchmark>>(), sp.GetRequiredService<IClock>(), sp.GetRequiredService<PollingEngine>(), sp.GetRequiredService<WorkloadGate>()));

        // Singleton, not per-page: a queue keeps running when the technician navigates away from Test Center
        // and back (TestEngine.RequestCancel's own note) - it must not be recreated per visit.
        s.AddSingleton(sp => new TestEngine(sp.GetRequiredService<IEnumerable<ITestExecutor>>(), sp.GetRequiredService<JsonStore<TestSessionCheckpoint>>(),
            sp.GetRequiredService<IClock>(), sp.GetRequiredService<PollingEngine>(), sp.GetRequiredService<IHardwareErrorSource>(), sp.GetRequiredService<WorkloadGate>(), sp.GetRequiredService<IStorageEventSource>(),
            sp.GetRequiredService<Mazesta.Core.Providers.INvmeHealthSource>()));
        return s;
    }
}
