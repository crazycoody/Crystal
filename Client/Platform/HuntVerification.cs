// SPDX-License-Identifier: MIT
using Client.MirObjects;
using Client.MirScenes;
using Client.MirNetwork;
using S = ServerPackets;

namespace Client;

public partial class CMain
{
    private S.ObjectItem shell;
    private uint huntXP;
    private bool batDied, shellRemoved, gainedShell;
    private Point huntStart;

    private void ObserveHunt(Packet packet)
    {
        switch (packet)
        {
            case S.ObjectDied died when died.ObjectID == target?.ObjectID:
                batDied = true;
                Console.WriteLine($"HUNT_DEATH {died.ObjectID} {died.Location}");
                break;
            case S.GainExperience gain:
                huntXP += gain.Amount;
                Console.WriteLine($"HUNT_XP {gain.Amount}");
                break;
            case S.ObjectItem drop when drop.Name == "BugShell":
                shell = drop;
                Console.WriteLine($"HUNT_DROP {drop.ObjectID} {drop.Name} {drop.Location}");
                break;
            case S.GainedItem gain when gain.Item.ItemIndex == 880 && gain.Item.Count == 1:
                gainedShell = true;
                Console.WriteLine($"HUNT_RECEIVED {gain.Item.UniqueID}");
                break;
            case S.ObjectRemove remove when remove.ObjectID == shell?.ObjectID:
                shellRemoved = true;
                break;
        }
    }

    private void VerifyHunt(GameScene scene, UserObject me, Action<int,int> hover,
        Action<Keys> key, Action<int> advance)
    {
        void Aim(Point location) => hover(location.X - me.CurrentLocation.X, location.Y - me.CurrentLocation.Y);
        switch (step)
        {
            case 0:
                if (me.Class != MirClass.Archer || me.CurrentLocation != new Point(296, 632)) return;
                target = MapControl.ObjectsList.OfType<MonsterObject>().FirstOrDefault(m => m.Name == "BugBat" && !m.Dead);
                if (target == null) return;
                if (me.Experience != 0 || me.Inventory.Any(i => i?.ItemIndex == 880))
                    throw new InvalidOperationException("Hunt check requires a clean profile.");
                huntStart = me.CurrentLocation;
                Network.Received += Observe;
                Network.Received += ObserveHunt;
                Aim(target.CurrentLocation);
                advance(450);
                break;
            case 1:
                if (MapObject.MouseObject != target)
                {
                    Aim(target.CurrentLocation);
                    return;
                }
                Snapshot("target");
                mana = me.MP;
                key(Keys.F1);
                advance(0);
                break;
            case 2:
                if (!flightCaptured && MapControl.Effects.Concat(target.Effects).Concat(me.Effects)
                    .Any(e => e.Accent?.Cue == SkillCue.ArrowFlight && Time >= e.Start + 80))
                {
                    Snapshot("flight");
                    flightCaptured = true;
                }
                if (!cast || !spent || !batDied || huntXP != 5 || me.Experience != 5 || shell == null) return;
                if (MapControl.GetObject(shell.ObjectID) is not ItemObject) return;
                Aim(shell.Location);
                advance(600);
                break;
            case 3:
                if (MapObject.MouseObject?.ObjectID != shell.ObjectID)
                {
                    Aim(shell.Location);
                    return;
                }
                Snapshot("drop");
                if (me.CurrentLocation == shell.Location) throw new InvalidOperationException("No approach required.");
                CMain_MouseDown(this, pointer);
                ReleasePointer(pointer);
                if (!scene.MapControl.AutoPath || scene.MapControl.CurrentPath[^1].Location != shell.Location)
                    throw new InvalidOperationException("Click did not start pickup navigation.");
                advance(200);
                break;
            case 4:
                if (me.CurrentLocation == huntStart) return;
                Snapshot("approach");
                advance(0);
                break;
            case 5:
                if (!shellRemoved || !gainedShell || scene.MapControl.AutoPath || MapControl.GetObject(shell.ObjectID) != null ||
                    me.CurrentLocation != shell.Location || me.MapLocation != shell.Location ||
                    !me.Inventory.Any(i => i?.ItemIndex == 880 && i.Count == 1)) return;
                Snapshot("pickup");
                key(Keys.I);
                advance(300);
                break;
            case 6:
                if (!scene.InventoryDialog.Visible) return;
                Snapshot("bag");
                Console.WriteLine($"HUNT_PASS BugBat xp={huntXP} BugShell=1 start={huntStart} end={me.CurrentLocation}");
                Passed(me);
                break;
        }
    }
}
