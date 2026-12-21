using Mazesta.Monitoring; using Xunit;
namespace Mazesta.Monitoring.Tests;

public sealed class GameFactsTests
{
    [Fact] public void Nothing_loaded_names_nothing() => Assert.Equal((null, null), GameFacts.Technologies(["d3d12.dll", "dxgi.dll"]));
    [Fact] public void Each_family_is_named_once_in_a_fixed_order()
        => Assert.Equal(("DLSS / FSR / XeSS", "DLSS FG / FSR FG / XeSS FG"), GameFacts.Technologies(["libxess_fg.dll", "AMD_FidelityFX_Upscaler_DX12.dll", "nvngx_dlss.dll", "nvngx_dlssd.dll", "sl.dlss_g.dll", "amd_fidelityfx_framegeneration_dx12.dll", "libxess.dll"]));
    [Fact] public void An_upscaler_alone_is_not_a_frame_generator() => Assert.Equal(("DLSS", null), GameFacts.Technologies(["nvngx_dlss.dll"]));
}
