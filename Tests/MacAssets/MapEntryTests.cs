// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using Client;
using Client.MirControls;
using Client.MirObjects;
using Client.MirScenes;
using S = ServerPackets;

internal static class MapEntryTests
{
    internal static void Run(Action<bool, string> check, TempAssets directory)
    {
        var saved = (Client.Program.Local, Client.Program.QuickPlay, Client.Program.Database, Settings.Language);
        try
        {
            Client.Program.Database = directory.Root;
            File.Copy(directory.MapPath, Path.Combine(directory.Root, "Maps", "Arena.map"));
            foreach (var packet in new Packet[]
            {
                new S.UserInformation { ObjectID = 720, Location = new Point(2, 1) },
                new S.MapChanged { MapIndex = 1, FileName = "Arena", Location = new Point(-1, 0) },
                new S.MapChanged { MapIndex = 2, FileName = "Arena", Location = new Point(1, 2) },
                new S.UserLocation { Location = new Point(0, -1) },
                new S.UserAttackMove { Location = new Point(2, 2) }
            })
            {
                MirScene.ActiveScene?.Dispose();
                bool local = Client.Program.Local = packet is S.MapChanged;
                Client.Program.QuickPlay = packet is S.MapChanged { MapIndex: 1 };
                Settings.Language = local ? "Chinese" : "English";
                var scene = new GameScene();
                MirScene.ActiveScene = scene;
                scene.ProcessPacket(new S.MapInformation { MapIndex = 1, FileName = "Arena" });
                var map = scene.MapControl;
                var origin = new Point(1, 1);
                check(map.Width == 2 && map.Height == 2 && map.InBounds(origin), "Use the two-cell map fixture.");
                UserObject player = null;
                if (packet is not S.UserInformation)
                {
                    // For a transfer, the destination fits the previous map. The
                    // client must check the bounds of the newly loaded file.
                    if (packet is S.MapChanged { MapIndex: 2 } transfer)
                    {
                        map.Height = 3;
                        map.M2CellInfo = new CellInfo[map.Width, map.Height];
                        for (int x = 0; x < map.Width; x++)
                        for (int y = 0; y < map.Height; y++)
                            map.M2CellInfo[x, y] = new CellInfo();
                        check(map.InBounds(transfer.Location), "The old map is taller than the destination.");
                    }
                    player = GameScene.User = new UserObject(720) { CurrentLocation = origin, MapLocation = origin };
                    map.AddObject(player);
                    check(map.FindObject(720, 1, 1) == player, "Last valid cell remains usable.");
                    var npc = new NPCObject(721) { MapLocation = new Point(1, map.Height) };
                    map.AddObject(npc);
                    map.SortObject(npc);
                    map.RemoveObject(npc);
                    check(map.FindObject(721, 1, map.Height) == null && map.FindObject(721, 0, 0) == null,
                        "An out-of-bounds NPC does not occupy another cell.");
                }
                scene.ProcessPacket(packet);
                check(scene.IsDisposed && GameScene.User == null && MapControl.Objects.Count == 0 &&
                      MapControl.ObjectsList.Count == 0, "Stop the invalid session and release all map objects.");
                check(player == null || (player.MapLocation == origin && player.CurrentLocation == origin),
                    "Do not change the last good player location.");
                var prompt = (ReconnectScene)MirScene.ActiveScene;
                var box = prompt.Controls.OfType<MirMessageBox>().Single();
                check(box.Label.Text.Contains("Arena.map") && box.Label.Text.Contains("2 × 2") &&
                      box.Label.Text.Contains(Client.Program.QuickPlay ? "返回本机选角页" : local ? "返回登录页" : "Return to sign-in"),
                    "Explain which map failed and where the player can return.");
                prompt.Process();
                check(MirScene.ActiveScene == prompt, "Do not automatically retry with the same map.");
                box.YesButton.InvokeMouseClick(EventArgs.Empty);
                prompt.Process();
                // No drawing: LoginScene.Shown must never start a real connection in this test.
                check(prompt.IsDisposed && MirScene.ActiveScene is LoginScene, "Confirm to return to sign-in.");
            }
        }
        finally
        {
            MirScene.ActiveScene?.Dispose();
            (Client.Program.Local, Client.Program.QuickPlay, Client.Program.Database, Settings.Language) = saved;
        }
    }
}
