using Mazesta.Core.Tuning; using Mazesta.Hardware.Amd; using Mazesta.Hardware.Wmi; using Xunit;
namespace Mazesta.Hardware.Tests;

public sealed class AmdTuningProviderTests
{
    private sealed class Fake(params (string Name, string Maker, string Pnp)[] cards) : IWmiQuery
    {
        public IReadOnlyList<IReadOnlyDictionary<string, object?>> Query(string scope, string wql) =>
            [.. cards.Select(c => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?> { ["Name"] = c.Name, ["AdapterCompatibility"] = c.Maker, ["DriverVersion"] = "32.0.1", ["PNPDeviceID"] = c.Pnp })];
    }
    private sealed class Nvidia(string? reason) : IGpuTuningProvider
    {
        public IReadOnlyList<IGpuTuningDevice> Devices => [];
        public string? UnavailableReasonKey => reason; public string? UnavailableDetail => null;
    }
    private static readonly (string, string, string) Radeon = ("AMD Radeon RX 7800 XT", "Advanced Micro Devices, Inc.", @"PCI\VEN_1002&DEV_747E");

    private static (IReadOnlyList<IGpuTuningDevice>, string?) NoDevices() => ([], null);   // never the real ADLX: this PC may have a Radeon
    [Fact] public void A_radeon_with_adrenalin_is_named() { var p = new AmdTuningProvider(new Fake(Radeon), () => true, NoDevices); Assert.Equal("Tuning_Unavailable_Amd", p.UnavailableReasonKey); Assert.Contains("RX 7800 XT", p.UnavailableDetail); }
    private sealed class Odn : IGpuTuningDevice
    {
        public string Id => "amd:odn"; public string Name => "AMD Radeon RX 580"; public GpuTuningLimits Limits => new(0, 100, 0, 0, null, null, null, null, 0, null, null, -300);
        public GpuTelemetry ReadTelemetry() => default; public GpuTuningSettings ReadCurrent() => GpuTuningSettings.Stock; public TuningApplyResult Apply(GpuTuningSettings s) => new([]); public TuningApplyResult Reset() => new([]);
    }
    private static readonly (string, string, string) Rx580 = ("AMD Radeon RX 580 Series", "Advanced Micro Devices, Inc.", @"PCI\VEN_1002&DEV_67DF");
    [Fact] public void Adlx_that_opens_no_card_falls_back_to_overdriven() { var p = new AmdTuningProvider(new Fake(Rx580), () => true, NoDevices, openOdn: () => ([new Odn()], null)); Assert.Single(p.Devices); Assert.Null(p.UnavailableReasonKey); }
    [Fact] public void Adlx_is_tried_first_and_overdriven_is_not_asked_when_it_opens() { bool asked = false; var p = new AmdTuningProvider(new Fake(Radeon), () => true, () => ([new Odn()], null), openOdn: () => { asked = true; return ([], null); }); Assert.Single(p.Devices); Assert.False(asked); }
    [Fact] public void When_neither_opens_the_card_is_named_with_the_adlx_reason() { var p = new AmdTuningProvider(new Fake(Rx580), () => true, () => ([], "the card's driver offers no manual tuning"), openOdn: () => ([], "no card")); Assert.Equal("Tuning_Unavailable_Amd", p.UnavailableReasonKey); Assert.Contains("RX 580", p.UnavailableDetail); }
    [Fact] public void A_radeon_without_adrenalin_says_to_install_it() => Assert.Equal("Tuning_Unavailable_AmdNoDriver", new AmdTuningProvider(new Fake(Radeon), () => false, NoDevices).UnavailableReasonKey);
    [Fact] public void An_nvidia_only_pc_is_not_an_amd_one() { var p = new AmdTuningProvider(new Fake(("RTX 3090", "NVIDIA", @"PCI\VEN_10DE&DEV_2204")), () => true, NoDevices); Assert.False(p.HasAmd); Assert.Null(p.UnavailableReasonKey); }
    [Fact] public void The_page_gets_the_amd_reason_when_nvidia_has_no_card() => Assert.Equal("Tuning_Unavailable_Amd", new CombinedTuningProvider(new Nvidia("Tuning_Unavailable_NoNvidia"), new AmdTuningProvider(new Fake(Radeon), () => true, NoDevices)).UnavailableReasonKey);
    [Fact] public void With_no_amd_card_the_nvidia_reason_stays() => Assert.Equal("Tuning_Unavailable_NoNvidia", new CombinedTuningProvider(new Nvidia("Tuning_Unavailable_NoNvidia"), new AmdTuningProvider(new Fake(), () => true, NoDevices)).UnavailableReasonKey);
}
