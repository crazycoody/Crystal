// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirNetwork;

namespace Client;

public partial class CMain
{
    private Point previousStep;
    private long movedAt;
    private int walks;

    // Travel via the same map search, path finder and move packets as a player.
    // A new client process must be able to log back in inside the shop.
    private void VerifyRoute(GameScene scene, UserObject me, Action<MirControl> click,
        Action<Keys> key, Action<int> advance)
    {
        var panel = scene.BigMapDialog;
        var map = scene.MapControl;
        bool cave = Program.VerifySession == "cave";
        bool leaving = Program.VerifySession == "leave" || step >= 6;
        string file = Path.GetFileNameWithoutExtension(map.FileName);
        Point destination = leaving ? (cave ? new(304,325) : new(301,623)) :
            (cave ? new(28,21) : new(2,11));
        string expected = leaving ? (cave ? "3" : "0") : (cave ? "D710" : "0141");
        switch (step)
        {
            case 0:
                Network.Received += ObserveWorld;
                if (cave)
                {
                    if (me.Class != MirClass.Archer) throw new InvalidOperationException("Cave probe requires Archer");
                    step = 30;
                    next = Time + 500;
                    return;
                }
                advance(600);
                break;
            case 1:
                if (leaving)
                {
                    if (file != "0141" || me.CurrentLocation != new Point(2,11) ||
                        Program.Profile(me.Class)?.Map != file ||
                        Progress(me,scene) != File.ReadAllText(Path.Combine(Program.VerifyRoot,"enter",me.Class.ToString(),"progress.json")))
                        throw new InvalidOperationException($"Indoor progress not restored in {file}");
                    Console.WriteLine("INDOOR_RESTORE_PASS 0141");
                }
                Snapshot("origin");
                key(Keys.B);
                advance(230);
                break;
            case 2:
            case 6:
                if (!panel.Visible || panel.CurrentRecord?.Index != map.Index) return;
                if (leaving && !cave && panel.CurrentRecord.NPCButtons.Count != 3)
                    throw new InvalidOperationException("Missing interior merchants");
                Snapshot(leaving ? "interior" : "overview");
                panel.SearchTextBox.Text = leaving ? (cave ? "27,22" : "2,12") : (cave ? "305,324" : "302，622");
                previousStep = me.CurrentLocation;
                movedAt = Time;
                walks = 0;
                receivedMap = null;
                click(panel.SearchButton);
                if (!map.AutoPath) throw new InvalidOperationException($"No route in {file} at {me.CurrentLocation}");
                Console.WriteLine($"ROUTE_START {file} {me.CurrentLocation} -> {panel.SearchTextBox.Text} nodes={map.CurrentPath.Count}");
                advance(160);
                break;
            case 3:
            case 7:
                if (panel.Visible)
                {
                    Snapshot(leaving ? "exit-path" : "path");
                    click(panel.CloseButton);
                }
                advance(50);
                break;
            case 4:
            case 8:
                if (previousStep != me.CurrentLocation)
                {
                    previousStep = me.CurrentLocation;
                    movedAt = Time;
                    if (++walks == 3) Snapshot(leaving ? "out" : "walk");
                }
                if (Time - movedAt > 6000)
                    throw new InvalidOperationException($"Route stalled in {file} at {previousStep} auto={map.AutoPath}");
                if (receivedMap == null) return;
                if (!string.Equals(receivedMap,expected,StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(file,expected,StringComparison.OrdinalIgnoreCase) ||
                    !File.Exists(map.FileName) || me.CurrentLocation != destination || me.MapLocation != destination ||
                    map.AutoPath || !map.TerrainOpen(destination) || GameScene.Gold != (cave ? 98000 : 100000))
                    throw new InvalidOperationException($"Unexpected transition {file} {me.CurrentLocation}");
                Console.WriteLine($"WALK_PASS {file} {map.Title} {destination} transitions={transitions} gold={GameScene.Gold}");
                // D710's exit is one step away. Respect the server's 2s MovementDelay.
                advance(cave && !leaving ? 2300 : 450);
                break;
            case 5:
            case 9:
                Snapshot(leaving ? "returned" : "inside");
                if (!cave || leaving) Passed(me);
                else
                {
                    key(Keys.B);
                    advance(250);
                }
                break;
        }
    }
}
