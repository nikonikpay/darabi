using Mazesta.Monitoring; using Xunit;
namespace Mazesta.Monitoring.Tests;

public sealed class GameFactsTests
{
    [Fact] public void Nothing_loaded_names_nothing() => Assert.Equal((null, null), GameFacts.Technologies(["d3d12.dll", "dxgi.dll"]));
    [Fact] public void Only_one_upscaler_and_one_generator_is_named_DLSS_first()
        => Assert.Equal(("DLSS", "DLSS FG"), GameFacts.Technologies(["libxess_fg.dll", "AMD_FidelityFX_Upscaler_DX12.dll", "nvngx_dlss.dll", "nvngx_dlssd.dll", "sl.dlss_g.dll", "amd_fidelityfx_framegeneration_dx12.dll", "libxess.dll"]));
    [Fact] public void Without_DLSS_XeSS_beats_FSR() => Assert.Equal(("XeSS", "XeSS FG"), GameFacts.Technologies(["AMD_FidelityFX_Upscaler_DX12.dll", "libxess.dll", "libxess_fg.dll", "amd_fidelityfx_framegeneration_dx12.dll"]));
    [Fact] public void FSR_alone_is_named() => Assert.Equal(("FSR", null), GameFacts.Technologies(["ffx_fsr2_api_dx12_x64.dll"]));
    [Fact] public void An_upscaler_alone_is_not_a_frame_generator() => Assert.Equal(("DLSS", null), GameFacts.Technologies(["nvngx_dlss.dll"]));
    [Fact] public void A_library_that_came_after_the_start_is_the_one_in_use()
        => Assert.Equal(("FSR", "FSR FG"), GameFacts.Choose(["nvngx_dlss.dll", "amd_fidelityfx_framegeneration_dx12.dll", "amd_fidelityfx_upscaler_dx12.dll"], new HashSet<string> { "nvngx_dlss.dll", "amd_fidelityfx_framegeneration_dx12.dll" }));
    [Fact] public void With_nothing_later_and_several_loaded_no_upscaler_is_named()
        => Assert.Equal((null, "FSR FG"), GameFacts.Choose(["nvngx_dlss.dll", "amd_fidelityfx_upscaler_dx12.dll", "amd_fidelityfx_framegeneration_dx12.dll"], new HashSet<string> { "nvngx_dlss.dll", "amd_fidelityfx_upscaler_dx12.dll", "amd_fidelityfx_framegeneration_dx12.dll" }));
}
