// SPDX-License-Identifier: MIT
using System.Runtime.InteropServices;

namespace Client;

internal static class MacDisplay
{
    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    private static extern int CGGetActiveDisplayList(uint maxDisplays, out uint display, out uint count);

    // An online but sleeping display cannot drive Avalonia.Native's refresh timer.
    // Only a successful query with zero active displays should delay window setup.
    internal static bool Ready() => !OperatingSystem.IsMacOS() ||
        WaitForActive(() => CGGetActiveDisplayList(1, out _, out uint count) != 0 || count != 0, 250);

    internal static bool WaitForActive(Func<bool> active, int intervalMs)
    {
        for (int i = 0; i < 20; i++)
        {
            if (active()) return true;
            Thread.Sleep(intervalMs);
        }
        return active();
    }

    internal static int Unavailable(string reason = null)
    {
        Console.Error.WriteLine("MAC_DISPLAY_UNAVAILABLE 请唤醒显示器并解锁 Mac 后重新启动 Crystal。");
        if (reason != null) Console.Error.WriteLine(reason);
        return 1;
    }
}
