using Xunit; using Mazesta.Core.Input;
namespace Mazesta.Core.Tests;

public class KeyCodesTests
{
    [Theory]
    [InlineData(0x41, 0x1E, false, "KeyA")] [InlineData(0x50, 0x19, false, "KeyP")] [InlineData(0x4D, 0x32, false, "KeyM")] [InlineData(0x30, 0x0B, false, "Digit0")] [InlineData(0x31, 0x02, false, "Digit1")]
    [InlineData(0x74, 0x3F, false, "F5")] [InlineData(0x7B, 0x58, false, "F12")] [InlineData(0x5B, 0x5B, true, "MetaLeft")] [InlineData(0x5D, 0x5D, true, "ContextMenu")]
    [InlineData(0x0D, 0x1C, false, "Enter")] [InlineData(0x0D, 0x1C, true, "NumpadEnter")] [InlineData(0xA3, 0x1D, true, "ControlRight")] [InlineData(0xA5, 0x38, true, "AltRight")]
    [InlineData(0x26, 0x48, true, "ArrowUp")] [InlineData(0x26, 0x48, false, "Numpad8")] [InlineData(0x6F, 0x35, true, "NumpadDivide")] [InlineData(0xA1, 0x36, true, "ShiftRight")]
    [InlineData(0x13, 0x45, false, "Pause")] [InlineData(0x90, 0x45, true, "NumLock")] [InlineData(0x2C, 0x37, true, "PrintScreen")] [InlineData(0xAF, 0x30, true, "AudioVolumeUp")]
    public void A_key_is_named_as_the_page_names_it(int vk, int scan, bool extended, string code) => Assert.Equal(code, KeyCodes.Of((uint)vk, (uint)scan, extended));

    // the shift Windows makes up around the navigation keys and Print Screen, and a code no key has
    [Theory] [InlineData(0xA0, 0x22A, false)] [InlineData(0x10, 0x2A, true)] [InlineData(0xFF, 0x7F, false)]
    public void What_is_not_a_key_has_no_name(int vk, int scan, bool extended) => Assert.Null(KeyCodes.Of((uint)vk, (uint)scan, extended));
}
