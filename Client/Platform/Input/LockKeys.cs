// SPDX-License-Identifier: MIT
using System.Runtime.InteropServices;

namespace Client;

public partial class CMain
{
    // LoginScene's on-screen keyboard needs the current Caps Lock state even
    // if it was toggled before the game gained focus.
    public static bool IsKeyLocked(Keys key)
    {
        if (key != Keys.CapsLock) return false;
        if (OperatingSystem.IsWindows()) return Console.CapsLock;
        const ulong alphaShift = 1UL << 16;
        return OperatingSystem.IsMacOS() && (CGEventSourceFlagsState(0) & alphaShift) != 0;
    }

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern ulong CGEventSourceFlagsState(int state);
}
