using Mazesta.Core.Hardware;
using Xunit;
namespace Mazesta.Core.Tests;

public class GpuKindTests
{
    [Theory]
    [InlineData("AMD Radeon(TM) Graphics", true)] [InlineData("AMD Radeon 780M Graphics", true)] [InlineData("AMD Radeon(TM) Vega 8 Graphics", true)] [InlineData("AMD Radeon 8060S Graphics", true)]
    [InlineData("Intel(R) UHD Graphics 770", true)] [InlineData("Intel(R) Iris(R) Xe Graphics", true)] [InlineData("Intel(R) Arc(TM) Graphics", true)] [InlineData("Intel(R) Arc(TM) 140V GPU (16GB)", true)]
    [InlineData("AMD Radeon RX 7800 XT", false)] [InlineData("AMD Radeon PRO W7600", false)] [InlineData("Intel(R) Arc(TM) A770 Graphics", false)] [InlineData("Intel(R) Arc(TM) B580 Graphics", false)]
    [InlineData("NVIDIA GeForce RTX 4050 Laptop GPU", false)]
    public void Integrated_graphics_are_told_from_cards_by_name(string name, bool integrated) => Assert.Equal(integrated, GpuKind.Integrated(name, false));

    [Theory]
    [InlineData("NVIDIA GeForce GTX 980 Ti", 6, true)] [InlineData("NVIDIA GeForce GTX 750 Ti", 4, true)] [InlineData("NVIDIA GeForce GT 710", 4, true)] [InlineData("NVIDIA GeForce GTX 960M", 4, true)] [InlineData("NVIDIA GeForce 940MX", 4, true)]
    [InlineData("NVIDIA GeForce GTX TITAN X", 12, true)] [InlineData("NVIDIA Quadro M4000", 8, true)] [InlineData("AMD Radeon (TM) R9 390 Series", 8, true)] [InlineData("AMD Radeon HD 7970", 6, true)]
    [InlineData("NVIDIA GeForce GTX 1050", 2, true)] [InlineData("NVIDIA GeForce GT 1030", 2, true)] [InlineData("NVIDIA GeForce MX150", 2, true)] [InlineData("NVIDIA GeForce GTX 1060 3GB", 3, true)]
    [InlineData("NVIDIA GeForce GTX 1050 Ti", 4, false)] [InlineData("NVIDIA GeForce GTX 1650", 4, false)] [InlineData("NVIDIA GeForce RTX 2060", 6, false)] [InlineData("NVIDIA GeForce RTX 3050", 8, false)]
    [InlineData("NVIDIA RTX A500 Laptop GPU", 4, false)] [InlineData("NVIDIA RTX 500 Ada Generation Laptop GPU", 4, false)] [InlineData("NVIDIA Quadro P2000", 5, false)] [InlineData("NVIDIA TITAN Xp", 12, false)] [InlineData("AMD Radeon RX 580", 8, false)]
    public void The_scene_starts_light_on_old_or_small_cards(string name, int gib, bool light) => Assert.Equal(light, GpuKind.Modest(name, ((ulong)gib << 30) - (64UL << 20)));   // a card reports a little under its size

    [Fact] public void Unified_memory_is_integrated_whatever_the_name() => Assert.True(GpuKind.Integrated("Some GPU", true));
}
