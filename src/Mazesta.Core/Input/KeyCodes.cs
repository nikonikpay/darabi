namespace Mazesta.Core.Input;

/// <summary>A key as a low-level keyboard hook reports it (virtual key, scan code, extended bit), named as the page names it (<c>KeyboardEvent.code</c>): the physical key,
/// whatever the keyboard language. Null for what is not a key of the keyboard (the shift Windows makes up around some keys, an unknown code).</summary>
public static class KeyCodes
{
    public static string? Of(uint vk, uint scan, bool extended)
    {
        // These share a scan code with another key, or have none of their own on some keyboards: the virtual key tells them apart.
        switch (vk)
        {
            case 0x13: return "Pause";
            case 0x2C: return "PrintScreen";
            case 0x90: return "NumLock";
            case 0xAD: return "AudioVolumeMute";
            case 0xAE: return "AudioVolumeDown";
            case 0xAF: return "AudioVolumeUp";
            case 0xB0: return "MediaTrackNext";
            case 0xB1: return "MediaTrackPrevious";
            case 0xB2: return "MediaStop";
            case 0xB3: return "MediaPlayPause";
        }
        if (scan > 0xFF) return null;
        if (extended) return scan switch
        {
            0x1C => "NumpadEnter", 0x1D => "ControlRight", 0x35 => "NumpadDivide", 0x36 => "ShiftRight", 0x38 => "AltRight", 0x46 => "Pause",
            0x47 => "Home", 0x48 => "ArrowUp", 0x49 => "PageUp", 0x4B => "ArrowLeft", 0x4D => "ArrowRight", 0x4F => "End", 0x50 => "ArrowDown", 0x51 => "PageDown",
            0x52 => "Insert", 0x53 => "Delete", 0x5B => "MetaLeft", 0x5C => "MetaRight", 0x5D => "ContextMenu",
            _ => null,   // an extended 0x2A is the made-up shift
        };
        return scan switch
        {
            0x01 => "Escape", >= 0x02 and <= 0x0A => "Digit" + (scan - 1), 0x0B => "Digit0", 0x0C => "Minus", 0x0D => "Equal", 0x0E => "Backspace", 0x0F => "Tab",
            >= 0x10 and <= 0x19 => "Key" + "QWERTYUIOP"[(int)scan - 0x10], 0x1A => "BracketLeft", 0x1B => "BracketRight", 0x1C => "Enter", 0x1D => "ControlLeft",
            >= 0x1E and <= 0x26 => "Key" + "ASDFGHJKL"[(int)scan - 0x1E], 0x27 => "Semicolon", 0x28 => "Quote", 0x29 => "Backquote", 0x2A => "ShiftLeft", 0x2B => "Backslash",
            >= 0x2C and <= 0x32 => "Key" + "ZXCVBNM"[(int)scan - 0x2C], 0x33 => "Comma", 0x34 => "Period", 0x35 => "Slash", 0x36 => "ShiftRight", 0x37 => "NumpadMultiply",
            0x38 => "AltLeft", 0x39 => "Space", 0x3A => "CapsLock", >= 0x3B and <= 0x44 => "F" + (scan - 0x3A), 0x45 => "NumLock", 0x46 => "ScrollLock",
            0x47 => "Numpad7", 0x48 => "Numpad8", 0x49 => "Numpad9", 0x4A => "NumpadSubtract", 0x4B => "Numpad4", 0x4C => "Numpad5", 0x4D => "Numpad6", 0x4E => "NumpadAdd",
            0x4F => "Numpad1", 0x50 => "Numpad2", 0x51 => "Numpad3", 0x52 => "Numpad0", 0x53 => "NumpadDecimal", 0x54 => "PrintScreen", 0x56 => "IntlBackslash",
            0x57 => "F11", 0x58 => "F12",
            _ => null,
        };
    }
}
