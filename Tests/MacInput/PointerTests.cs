// SPDX-License-Identifier: MIT
using System.Drawing;
using Client;
using Client.MirControls;
using Client.MirScenes;
using Client.Platform.Input;

internal static class PointerTests
{
    private const MouseButtons Left = MouseButtons.Left, Right = MouseButtons.Right;

    // Mirror the desktop host's move/down, then click/up order without a native window.
    private static void Press(int x, int y, MouseButtons button)
    {
        var e = new MouseEventArgs(button, 1, x, y, 0);
        CMain.CMain_MouseMove(null, e);
        MirScene.ActiveScene.OnMouseDown(e);
    }

    private static void Release(int x, int y, MouseButtons button)
    {
        var e = new MouseEventArgs(button, 1, x, y, 0);
        CMain.MPoint = e.Location;
        try { CMain.CMain_MouseClick(null, e); }
        finally { CMain.CMain_MouseUp(null, e); }
    }

    internal static void Run(Action<bool, string> check)
    {
        var previous = (CMain.Time, CMain.MPoint, GameScene.CanRun, MapControl.MapButtons);
        using var scene = new TestScene();
        MirScene.ActiveScene = scene;
        var trace = new List<string>();
        void Expect(string expected)
        {
            var actual = string.Join(" ", trace);
            check(actual == expected, $"Expected pointer events [{expected}], got [{actual}].");
            trace.Clear();
        }
        MirControl Add(string name, int x)
        {
            var c = new MirControl { Parent = scene, Location = new Point(x, 10), Size = new Size(24, 24) };
            c.MouseDown += (_, _) => trace.Add(name + "-down");
            c.Click += (_, _) => trace.Add(name + "-click");
            c.DoubleClick += (_, _) => trace.Add(name + "-double");
            c.MouseUp += (_, _) => trace.Add(name + "-up");
            return c;
        }
        static void Tap(int x, MouseButtons button = Left)
        {
            Press(x, 15, button);
            Release(x, 15, button);
        }
        try
        {
            scene.Click += (_, _) => trace.Add("scene-click");
            scene.DoubleClick += (_, _) => trace.Add("scene-double");
            var a = Add("A", 10);
            var b = Add("B", 50);
            Tap(15);
            Tap(55);
            Tap(56);
            Expect("A-down A-click A-up B-down B-click B-up B-down B-double B-up");
            Tap(55);
            Tap(55, Right);
            Tap(55, Right);
            Expect("B-down B-click B-up B-down B-click B-up B-down B-double B-up");

            Tap(15);
            CMain.Time += SystemInformation.DoubleClickTime + 1;
            Tap(15);
            CMain.Time += SystemInformation.DoubleClickTime;
            Tap(15);
            Expect("A-down A-click A-up A-down A-click A-up A-down A-double A-up");
            Tap(15);
            CMain.Time--;
            Tap(15);
            Expect("A-down A-click A-up A-down A-click A-up");

            Release(15, 15, Left);
            Press(15, 15, Left);
            Release(15, 15, Right);
            Release(55, 15, Left);
            Expect("A-down A-up");
            Tap(15);
            Expect("A-down A-click A-up");
            Press(55, 15, Left);
            b.Dispose();
            Release(55, 15, Left);
            Add("C", 50);
            Tap(55);
            Expect("B-down C-down C-click C-up");

            Tap(15);
            Press(15, 15, Left);
            using var other = new TestScene();
            other.Click += (_, _) => trace.Add("other-click");
            MirScene.ActiveScene = other;
            Release(15, 15, Left);
            MirScene.ActiveScene = scene;
            Tap(15);
            Expect("A-down A-click A-up A-down A-down A-click A-up");
            Press(15, 15, Left);
            a.Enabled = false;
            Release(15, 15, Left);
            Expect("A-down");
            Tap(100);
            Tap(100);
            Expect("scene-click scene-double");
        }
        finally
        {
            (CMain.Time, CMain.MPoint, GameScene.CanRun, MapControl.MapButtons) = previous;
        }
    }

    internal static void CheckMap(MapControl map, Action<bool, string> check)
    {
        var previous = (CMain.MPoint, MapControl.MouseLocation, GameScene.CanRun, MapControl.MapButtons);
        int clicks = 0;
        void CountRight(object sender, EventArgs args)
        {
            if (args is MouseEventArgs { Button: Right }) clicks++;
        }
        map.Click += CountRight;
        try
        {
            // Click the player's own tile so the real map handler won't start a path.
            int x = MapControl.OffSetX * MapControl.CellWidth, y = MapControl.OffSetY * MapControl.CellHeight;
            for (int i = 0; i < 2; i++)
            {
                Press(x, y, Right);
                check(MapControl.MapButtons == Right, "Right press did not reach the map.");
                Release(x, y, Right);
                check(MapControl.MapButtons == MouseButtons.None && MirControl.ActiveControl == null,
                    "Right release left map input held.");
            }
            check(clicks == 2, "Map click fallback must preserve both right clicks.");
        }
        finally
        {
            map.Click -= CountRight;
            (CMain.MPoint, MapControl.MouseLocation, GameScene.CanRun, MapControl.MapButtons) = previous;
        }
    }
}
