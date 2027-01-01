// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using Client;
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirScenes;
using Client.Platform.Graphics;

internal static class ActorFrames
{
    internal static void Run(Action<bool,string> check, TempAssets directory)
    {
        // The same library contains a useful image, a hole and a damaged image.
        directory.Library("ActorTest", 2, 10, 26, 2, 4);
        var filename = Path.Combine(directory.Root, "Data", "ActorTest.Lib");
        var bytes = File.ReadAllBytes(filename);
        // Damage frame 4's payload length without changing the index. Keep 2 intact.
        int fourth = BitConverter.ToInt32(bytes, 8 + 4*4);
        BitConverter.GetBytes(bytes.Length + 1).CopyTo(bytes, fourth + 13);
        File.WriteAllBytes(filename, bytes);
        var sparse = new MLibrary(filename);
        var npc = new NPCObject(970001) { Frame = FrameSet.DefaultNPC[MirAction.Standing] };
        var monster = new MonsterObject(970002)
        {
            BaseImage = Monster.Oma, Frame = FrameSet.DefaultMonster[MirAction.Standing]
        };
        var player = new PlayerObject { Frame = FrameSet.Player[MirAction.Standing] };
        var left = Libraries.AWeaponsL;
        var right = Libraries.AWeaponsR;
        var fishing = Libraries.Fishing;
        try
        {
            var actor = new PlayerObject { Armour = -1, Weapon = -1, CurrentAction = MirAction.Standing };
            foreach (var job in new[] { MirClass.Warrior, MirClass.Taoist, MirClass.Wizard, MirClass.Archer })
            {
                actor.Class = job;
                actor.SetLibraries();
                check(actor.BodyLibrary == Libraries.CArmours[0], job + " negative armour uses default.");
            }
            actor.Class = MirClass.Archer;
            actor.Weapon = 200;
            actor.CurrentAction = MirAction.Walking;
            actor.SetLibraries();
            check(actor.BodyLibrary == Libraries.ARArmours[0], "Archer alternate negative armour.");
            actor.Class = MirClass.Assassin;
            actor.Weapon = 101;
            Libraries.AWeaponsL = [sparse, sparse];
            Libraries.AWeaponsR = [sparse];
            actor.SetLibraries();
            check(actor.BodyLibrary == Libraries.AArmours[0] && actor.WeaponLibrary1 == null &&
                actor.WeaponLibrary2 == sparse, "Missing right-hand asset keeps left-hand weapon.");
            (Libraries.AWeaponsL, Libraries.AWeaponsR) = (Libraries.AWeaponsR, Libraries.AWeaponsL);
            actor.SetLibraries();
            check(actor.WeaponLibrary1 == sparse && actor.WeaponLibrary2 == null, "Missing left-hand asset keeps right-hand weapon.");
            Libraries.Fishing = [sparse];
            actor.CurrentAction = MirAction.FishingWait;
            actor.Weapon = 50;
            actor.SetLibraries();
            check(actor.WeaponLibrary1 == null, "Missing second fishing rod.");
        }
        finally
        {
            Libraries.AWeaponsL = left;
            Libraries.AWeaponsR = right;
            Libraries.Fishing = fishing;
        }
        var anchor = new Point(54, 64);
        var torso = new Point(78, 52);
        var native = new Point(47, 36); // (-8,-29) image offset plus one pixel.
        var far = new Point(1000, 1000);

        bool PaintFallback(MapObject actor)
        {
            DXManager.Device.Clear(ClearFlags.Target, Color.Empty, 0, 0);
            FieldArt.Instance.Actor(actor);
            return DXManager.FrameBuffer.Pixels.Any(p => p.Alpha != 0);
        }

        Client.Program.TestArtwork = true;
        try
        {
            foreach (MapObject actor in new MapObject[] { npc, monster, player })
            {
                actor.DrawLocation = anchor;
                actor.CurrentLocation = actor.MapLocation = new Point(7, 9);
                actor.BodyLibrary = sparse;
                string name = actor.GetType().Name;
                actor.DrawFrame = 2;
                check(actor.HasBodyFrame && actor.MouseOver(native) && !actor.MouseOver(torso),
                    name + " native frame pixels and offset");
                check(!PaintFallback(actor) && !actor.BodyFallbackActive, name + " no double draw");
                foreach (int frame in new[] { 1, 4, -1, 9000 })
                {
                    actor.DrawFrame = frame;
                    check(!actor.HasBodyFrame && actor.MouseOver(torso) && !actor.MouseOver(far),
                        name + " partial library hit " + frame);
                    check(PaintFallback(actor) && actor.BodyFallbackActive, name + " partial library draw " + frame);
                }
                actor.Hidden = true;
                check(!PaintFallback(actor) && !actor.MouseOver(torso), name + " hidden fallback");
                actor.Hidden = false;
                actor.DrawFrame = 2;
                check(!PaintFallback(actor) && !actor.BodyFallbackActive && actor.MouseOver(native),
                    name + " returned to valid sprite");
            }
            Client.Program.TestArtwork = false;
            monster.DrawFrame = 1;
            check(!PaintFallback(monster) && !monster.MouseOver(torso), "Normal play never draws or targets placeholder actors");
            monster.DrawFrame = 2;
            check(!PaintFallback(monster) && monster.MouseOver(native), "Normal play keeps real frame hit testing");
            Client.Program.TestArtwork = true;
            player.BodyLibrary = Libraries.CArmours[0];
            player.ArmourOffSet = 808;
            player.DrawFrame = 0;
            check(player.HasBodyFrame && player.MouseOver(native), "Female armour frame offset");
            player.BodyLibrary = sparse;
            player.ArmourOffSet = -416;
            player.DrawFrame = 418;
            check(player.HasBodyFrame && player.MouseOver(native), "Transform frame offset");
            monster.Frame = null;
            check(!monster.HasBodyFrame && PaintFallback(monster), "No active monster action");
            npc.Frames = new FrameSet();
            npc.SelectIdleFrame(true);
            check(npc.Frame?.Count > 0, "Sparse NPC animation table is safe on initial load");
            npc.Frames[MirAction.Standing] = new Frame(2, 0, 0, 0);
            npc.Frames[MirAction.Harvest] = new Frame(2, 1, 0, -1);
            npc.SelectIdleFrame(true);
            check(npc.Frame == FrameSet.DefaultNPC[MirAction.Standing], "Invalid NPC timing");
            foreach (var action in new[] {MirAction.Walking, MirAction.Die, MirAction.Dead, MirAction.Revive})
            {
                monster.CurrentAction = action;
                monster.Frame = null;
                monster.EnsureActionTiming();
                check(monster.Frame == FrameSet.DefaultMonster[action] && !monster.HasBodyFrame,
                    "Missing action uses timing without drawing unrelated art " + action);
            }
            monster.Frame = new Frame(2, 2, -2, 0);
            monster.EnsureActionTiming();
            check(monster.UsingFallbackTiming && monster.Frame.Interval > 0, "Nonpositive interval");
            monster.Frame = new Frame(2, 2, -2, 100);
            monster.EnsureActionTiming();
            check(!monster.UsingFallbackTiming && monster.HasBodyFrame, "Valid action resumes library art");
        }
        finally
        {
            Client.Program.TestArtwork = false;
            foreach (var actor in new MapObject[] { npc, monster })
            {
                MapControl.Objects.Remove(actor.ObjectID);
                MapControl.ObjectsList.Remove(actor);
            }
            DXManager.Device.Clear(ClearFlags.Target, Color.Empty, 0, 0);
        }
    }
}
