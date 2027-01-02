using Client.MirControls;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using Client.MirNetwork;
using Client.Platform.Drawing;
using S = ServerPackets;

namespace Client;

// A --verify run always uses a fresh loopback server, never a configured account.
// Drive the same mouse and keyboard dispatch as the desktop window.
public partial class CMain
{
    int step, mana;
    int assetWindowStep;
    long next;
    MouseEventArgs pointer;
    bool loginCaptured, selectCaptured, picked, skillCaptured, flightCaptured, cast, spent, healed;
    int initialHP, hits;
    readonly List<string> slashHits = new();
    int mapSearchStage;
    ulong potionId;
    bool consumed;
    MapObject target;
    readonly HashSet<SkillCue> cues = new();
    MirClass Expected => Program.RequestedClass ?? MirClass.Warrior;
    void Observe(Packet packet)
    {
        switch (packet)
        {
            case S.UseItem item when item.Grid == MirGridType.Inventory && item.UniqueID == potionId:
                if (!item.Success) throw new InvalidOperationException("Potion rejected by local server.");
                consumed = true;
                break;
            case S.Magic m:
                Console.WriteLine($"CAST {m.Spell} id={m.TargetID} ok={m.Cast}");
                cast |= m.Spell == Professions.FirstSkill(Expected) && m.Cast && m.TargetID == target?.ObjectID;
                break;
            case S.DamageIndicator d when d.ObjectID == target?.ObjectID:
                Console.WriteLine($"HIT {d.Type} {d.Damage}");
                if (d.Type == DamageType.Hit && d.Damage < 0)
                {
                    hits++;
                    if (Expected == MirClass.Assassin) slashHits.Add(d.Damage.ToString("#,##0"));
                }
                break;
            case S.HealthChanged h:
                Console.WriteLine($"VITALS hp={h.HP} mp={h.MP}");
                spent |= h.MP < mana;
                healed |= cast && h.HP > initialHP;
                break;
        }
    }
    void Passed(UserObject me)
    {
        Network.Received -= Observe;
        Network.Received -= ObserveWorld;
        Network.Received -= ObserveHunt;
        Network.Received -= ObserveRevival;
        if (Program.VerifySession != null)
            File.WriteAllText(Path.Combine(Program.Verify, "progress.json"), Progress(me, GameScene.Scene));
        if (Program.MetricsOnly && !Program.TestArtwork)
        {
            var map = MirGraphics.Libraries.MapLibs.Select(lib => lib?.DrawnSample()).FirstOrDefault(s => s != null);
            var player = me.BodyLibrary?.DrawnSample();
            var monster = (target as MonsterObject)?.BodyLibrary?.DrawnSample();
            Console.WriteLine($"LIB_DRAW map={map ?? "-"} player={player ?? "-"} monster={monster ?? "-"}");
            if (Program.VerifyAccounts)
            {
                // Normal Jev spawns vary. Do not add a target or move the character to collect samples.
                string Nearby<T>() where T : MapObject => MapControl.ObjectsList.OfType<T>()
                    .Select(actor => actor.BodyLibrary).Distinct()
                    .Select(lib => lib?.DrawnSample()).FirstOrDefault(s => s != null) ?? "-";
                Console.WriteLine($"LIB_NEARBY monster={Nearby<MonsterObject>()} npc={Nearby<NPCObject>()}");
            }
        }
        var sprites = MirGraphics.DXManager.TextureList;
        Console.WriteLine($"SPRITE_CACHE count={sprites.Count} bytes={sprites.Bytes} peak={sprites.PeakBytes} evictions={sprites.Evictions}");
        Program.VerificationPassed = true;
        Environment.ExitCode = 0;
        Console.WriteLine($"ORIGINAL_CLIENT_PASS {me.Name} {me.CurrentLocation} FPS={FPS} bytes={BytesReceived} items={me.Inventory.Count(it => it != null)}");
        Close();
    }
    void Snapshot(string name)
    {
        if (Program.VerifySmoke && name is "scene" or "skill")
        {
            // Ignore the HUD. Check the playfield where the hero and targets
            // should be visible, even on a runner without a physical display.
            var frame = MirGraphics.DXManager.FrameBuffer;
            var colours = new HashSet<uint>();
            for (int y = frame.Height / 2 - 84; y < frame.Height / 2 + 24; y += 2)
                for (int x = frame.Width / 2 - 40; x < frame.Width / 2 + 80; x += 2)
                    colours.Add((uint)frame.GetPixel(x, y));
            if (colours.Count < 32) throw new InvalidDataException($"Blank playfield at {name}");
            Console.WriteLine($"PLAYFIELD_PASS {name} colours={colours.Count}");
        }
        if (Program.MetricsOnly)
        {
            var cache = MirGraphics.DXManager.TextureList;
            Console.WriteLine($"FRAME {name} t={Time} fps={FPS} sprites={cache.Count} bytes={cache.Bytes} peak={cache.PeakBytes}");
            return;
        }
        WriteFrame(Path.Combine(Program.Verify, name + ".png"));
    }

    void FailProbe(string reason)
    {
        timer.Stop();
        Program.VerificationPassed = false;
        Environment.ExitCode = 1;
        Console.Error.WriteLine($"ORIGINAL_CLIENT_FAIL step={step} t={Time} {reason}");
        Close();
    }

    void VerifyFrame()
    {
        if (Program.LastError != null || Time > (Program.VerifyWarehouse || Program.VerifySession is "cave" or "switch" ? 95000 : 45000) || (step >= 30 && Time > next + 6000))
        {
            Snapshot("failed");
            FailProbe(Program.LastError ?? $"Timeout at {MirScene.ActiveScene?.GetType().Name} {GameScene.User?.CurrentLocation} {MirControl.MouseControl?.GetType().Name}");
            return;
        }
        if (Program.VerifyAccounts)
        {
            VerifyNewPlayer();
            return;
        }
        if (Program.VerifySession == "account")
        {
            VerifyAccount();
            return;
        }
        if (Program.VerifySession == "switch")
        {
            VerifySwitch();
            return;
        }
        if (MirScene.ActiveScene is LoginScene login)
        {
            if (!loginCaptured && Program.VerifySession == "revive") Network.Received += ObserveRevival;
            if (!loginCaptured) { Snapshot("login"); loginCaptured = true; }
            if (login.Controls.OfType<LocalRoster>().FirstOrDefault(c => c.Visible) is { } roster)
            {
                if (Expected == MirClass.Warrior && Program.VerifySession == null && assetWindowStep < 3)
                {
                    if (Time < next) return;
                    if (assetWindowStep == 0)
                    {
                        Click(roster.Assets);
                        next = Time + 450;
                    }
                    else if (assetWindowStep == 1)
                    {
                        var popup = Window.OwnedWindows.OfType<AssetWindow>().SingleOrDefault();
                        if (popup == null || !popup.IsVisible || roster.Assets.Enabled)
                            throw new InvalidOperationException("Asset manager did not open from roster.");
                        var size = new Avalonia.PixelSize((int)popup.Bounds.Width, (int)popup.Bounds.Height);
                        using var shot = new Avalonia.Media.Imaging.RenderTargetBitmap(size);
                        shot.Render(popup);
                        if (!Program.MetricsOnly) shot.Save(Path.Combine(Program.Verify, "assets.png"));
                        popup.Close();
                        next = Time + 200;
                    }
                    else
                    {
                        if (!roster.Assets.Enabled || Window.OwnedWindows.OfType<AssetWindow>().Any())
                            throw new InvalidOperationException("Asset manager did not return control to roster.");
                        Console.WriteLine("ASSET_WINDOW_PASS");
                    }
                    assetWindowStep++;
                    return;
                }
                if (!picked)
                {
                    Click(roster.Choices[(int)Expected]);
                    picked = true;
                    next = Time + 160;
                }
                else if (Time >= next)
                {
                    if (roster.Selected != Expected) throw new InvalidOperationException("Roster selection failed");
                    Snapshot("roster");
                    Click(roster.Confirm);
                }
            }
            return;
        }
        if (MirScene.ActiveScene is SelectScene && !selectCaptured)
        {
            Snapshot("select");
            selectCaptured = true;
        }
        if (MirScene.ActiveScene is not GameScene scene || GameScene.User is not { } me ||
            scene.MapControl == null || Time < next) return;

        void Hover(int dx, int dy)
        {
            var at = MapControl.ToMouseLocation(me.CurrentLocation.Add(dx,dy));
            pointer = new MouseEventArgs(MouseButtons.Left,1,at.X+24,at.Y+16,0);
            CMain_MouseMove(this,pointer);
        }
        void Release() => ReleasePointer(pointer);
        void Click(MirControl control)
        {
            var bounds = control.DisplayRectangle;
            pointer = new MouseEventArgs(MouseButtons.Left,1,bounds.X+bounds.Width/2,bounds.Y+bounds.Height/2,0);
            CMain_MouseMove(this,pointer);
            CMain_MouseDown(this,pointer);
            Release();
        }
        void Key(Keys key)
        {
            CMain_KeyDown(this,new KeyEventArgs(key));
            CMain_KeyUp(this,new KeyEventArgs(key));
        }
        void Advance(int delay)
        {
            Console.WriteLine($"STEP {step++} {me.Name} {me.CurrentLocation} {me.CurrentAction} {MirControl.MouseControl?.GetType().Name} {MapObject.MouseObject?.Name} fps={FPS}");
            next = Time + delay;
        }

        if (Program.VerifySession == "revive")
        {
            VerifyRevival(scene, me, Click, Hover, Advance);
            return;
        }
        if (Program.VerifySession == "hunt")
        {
            VerifyHunt(scene, me, Hover, Key, Advance);
            return;
        }
        if (Program.VerifySession is "enter" or "leave" or "cave" && step < 30)
        {
            VerifyRoute(scene,me,Click,Key,Advance);
            return;
        }
        if (step >= 50)
        {
            VerifyQuest(scene, me, Click, Hover, Key, Advance);
            return;
        }
        if (step >= 30)
        {
            VerifyWorld(scene, me, Click, Hover, Advance);
            return;
        }
        if (Program.VerifySession is "buy-used" or "return-used" or "resume" or "reward" or "return-hunt" or "return-revive")
        {
            VerifyRestore(scene,me);
            return;
        }
        Point start = Program.VerifySmoke ? new Point(32,32) : new Point(288,616);
        if (step == 0)
        {
            if (scene.MapControl.Width != (Program.VerifySmoke ? 64 : 700) || me.CurrentLocation != start) return;
            if (Program.VerifySmoke && (Path.GetFileNameWithoutExtension(scene.MapControl.FileName) != "MacWorld" ||
                !File.Exists(scene.MapControl.FileName) || Program.SaveDirectory != null || !Program.TestArtwork))
                throw new InvalidOperationException("Unexpected test fixture or persistent save.");
            if (!picked || me.Class != Expected || !me.HasClassWeapon || me.GetMagic(Professions.FirstSkill(Expected))?.Key != 1)
                throw new InvalidOperationException($"Unexpected profession, weapon or skill for {me.Name} {me.Class} {me.Weapon}");
            Console.WriteLine($"ROSTER_PASS {me.Name} {me.Class} F1={Professions.FirstSkill(me.Class)}");
        }
        if (Expected != MirClass.Warrior && step >= 1 && step < 19)
        {
            switch (step)
            {
                case 1:
                    Snapshot("scene");
                    if (Expected == MirClass.Taoist) Hover(0,0);
                    else if (Expected == MirClass.Assassin) Hover(1,0);
                    else Hover(4,-2);
                    Advance(140);
                    break;
                case 2:
                    target = Expected == MirClass.Taoist ? me : MapObject.MouseObject;
                    if (target != me && target?.Name != "Quartz") return;
                    mana = me.MP;
                    initialHP = me.HP;
                    Network.Received += Observe;
                    Key(Keys.F1);
                    if (Expected == MirClass.Assassin)
                    {
                        if (!me.DoubleSlash) throw new InvalidOperationException("Double Slash did not toggle");
                        CMain_MouseDown(this,pointer);
                        Release();
                    }
                    Advance(0);
                    break;
                case 3:
                    foreach (var effect in me.Effects.Concat(target.Effects).Concat(MapControl.Effects))
                    {
                        if (effect.Accent?.Cue is not { } cue || Time < effect.Start) continue;
                        if (cues.Add(cue)) Console.WriteLine($"EFFECT {cue}");
                        long age = Time - effect.Start;
                        if (!flightCaptured && (cue is SkillCue.FireFlight or SkillCue.ArrowFlight) && age >= 75)
                        {
                            Snapshot("flight");
                            flightCaptured = true;
                        }
                        if (!skillCaptured && (cue switch
                        {
                            SkillCue.HealBloom => age >= 220,
                            SkillCue.FireImpact or SkillCue.ArrowImpact => age >= 100,
                            SkillCue.ReturnCut => age >= 60,
                            _ => false
                        }))
                        {
                            Snapshot("skill");
                            skillCaptured = true;
                        }
                    }
                    if (!spent || !skillCaptured) return;
                    if (Expected == MirClass.Assassin)
                    {
                        if (!cues.Contains(SkillCue.FirstCut) || hits < 2) return;
                        if (Settings.DisplayDamage)
                        {
                            var labels = target.Damages.Select(d => d.DamageLabel)
                                .Where(l => l != null && !l.IsDisposed && slashHits.Contains(l.Text)).ToArray();
                            if (labels.Length < 2) return;
                            var first = labels[0].DisplayRectangle;
                            var second = labels[1].DisplayRectangle;
                            if (!labels.Select(l => l.Text).SequenceEqual(slashHits) || first.IntersectsWith(second) ||
                                !scene.MapControl.DisplayRectangle.Contains(first) || !scene.MapControl.DisplayRectangle.Contains(second))
                                throw new InvalidOperationException("Double Slash labels disagree with server hits or overlap.");
                            Console.WriteLine($"DOUBLE_SLASH_LABELS_PASS {labels[0].Text} {first} {labels[1].Text} {second}");
                        }
                    }
                    else if (!cast || (Expected == MirClass.Taoist ? !healed : hits == 0 || !flightCaptured)) return;
                    Console.WriteLine($"CLASS_SKILL_PASS {me.Class} hits={hits} hp={initialHP}->{me.HP} mp={mana}->{me.MP}");
                    if (!Program.VerifySmoke && Expected is (MirClass.Wizard or MirClass.Archer or MirClass.Taoist))
                    {
                        Network.Received -= Observe;
                        Network.Received += ObserveWorld;
                        step = Expected == MirClass.Taoist ? 50 : 30;
                        next = Time + 420;
                    }
                    else Passed(me);
                    break;
            }
            return;
        }

        var dialog = scene.CharacterDialog;
        switch (step)
        {
            case 0:
                Advance(700);
                break;
            case 1:
                Snapshot("scene");
                Hover(0,-2);
                Advance(80);
                break;
            case 2:
                CMain_MouseDown(this,pointer);
                Advance(0);
                break;
            case 3:
                if (me.CurrentLocation.Y != start.Y - 1) return;
                Release();
                Advance(800);
                break;
            case 4:
                Snapshot("walk");
                Hover(0,2);
                Advance(80);
                break;
            case 5:
                CMain_MouseDown(this,pointer);
                Advance(0);
                break;
            case 6:
                if (me.CurrentLocation.Y != start.Y) return;
                Release();
                Advance(800);
                break;
            case 7:
                Hover(1,0);
                Advance(100);
                break;
            case 8:
                if (MapObject.MouseObject?.Name != "Quartz") return;
                target = MapObject.MouseObject;
                hits = 0;
                Network.Received += Observe;
                CMain_MouseDown(this,pointer);
                Release();
                Advance(0);
                break;
            case 9:
                if (hits < 3) return;
                Network.Received -= Observe;
                Console.WriteLine($"BASIC_ATTACK_PASS hits={hits} target={target.ObjectID}");
                Advance(150);
                break;
            case 10:
                Snapshot("attack");
                Hover(-2,0);
                Advance(80);
                break;
            case 11:
                CMain_MouseDown(this,pointer);
                Release();
                Key(Keys.I);
                Advance(450);
                break;
            case 12:
                if (!scene.InventoryDialog.Visible) return;
                Snapshot("inventory");
                Click(scene.InventoryDialog.CloseButton);
                if (Program.VerifySmoke)
                {
                    if (scene.InventoryDialog.Visible) throw new InvalidOperationException("Inventory did not close.");
                    step = 14;
                    next = Time + 200;
                    break;
                }
                Key(Keys.B);
                Advance(450);
                break;
            case 13:
                var chart = scene.BigMapDialog;
                if (scene.InventoryDialog.Visible || !chart.Visible || chart.CurrentRecord is not { } record) return;
                if (mapSearchStage == 0)
                {
                    Console.WriteLine($"MAP_READY {record.MapInfo.Title} npcs={record.NPCButtons.Count}");
                    chart.SearchTextBox.Text = "鲁本";
                    Click(chart.SearchButton);
                    mapSearchStage++;
                    next = Time + 180;
                    return;
                }
                var expectedNpc = mapSearchStage == 1 ? "Merchant_Ruben" : "Assistant_Jane";
                var expectedPoint = mapSearchStage == 1 ? new Point(288,608) : new Point(284,606);
                if (chart.SelectedNPC is not { Visible: true } match || !chart.ViewPort.SelectedNPCIcon.Visible ||
                    match.Info.Name != expectedNpc || match.Info.Location != expectedPoint)
                    throw new InvalidOperationException($"Map search did not locate {expectedNpc}");
                Console.WriteLine($"MAP_SEARCH_PASS {record.MapInfo.Title} {match.Info.Name} {match.Info.Location}");
                if (mapSearchStage == 1)
                {
                    chart.SearchTextBox.Text = "简";
                    Click(chart.SearchButton);
                    mapSearchStage++;
                    next = Time + 220;
                    return;
                }
                Snapshot("map");
                Click(scene.BigMapDialog.CloseButton);
                Advance(150);
                break;
            case 14:
                if (scene.BigMapDialog.Visible) return;
                Key(Keys.F1);
                if (!me.HalfMoon) throw new InvalidOperationException("F1 failed to enable Half Moon.");
                Hover(1,0);
                Advance(120);
                break;
            case 15:
                if (MapObject.MouseObject?.Name != "Quartz") return;
                mana = me.MP;
                CMain_MouseDown(this,pointer);
                Release();
                Advance(0);
                break;
            case 16:
                if (!me.Effects.Any(e => e is BladeSweep && Time - e.Start >= 175)) return;
                Snapshot("skill");
                Advance(0);
                break;
            case 17:
                if (me.MP >= mana) return;
                Console.WriteLine($"HALF_MOON_PASS MP {mana} -> {me.MP}");
                if (Program.VerifySmoke)
                {
                    Passed(me);
                    break;
                }
                Advance(1400);
                break;
            case 18:
                var slot = scene.SkillBarDialogs[0].Cells[0];
                Click(slot);
                if (me.HalfMoon) throw new InvalidOperationException($"Skill click failed at {slot.DisplayRectangle} on {MirControl.MouseControl?.GetType().Name}.");
                Console.WriteLine("SKILL_CLICK_PASS");
                Key(Keys.C);
                Advance(250);
                break;
            case 19:
                if (!dialog.Visible || !dialog.CharacterPage.Visible || dialog.Grid[(int)EquipmentSlot.Weapon].Item == null) return;
                Snapshot("character");
                Click(dialog.StatusButton);
                Advance(180);
                break;
            case 20:
                if (!dialog.StatusPage.Visible || string.IsNullOrEmpty(dialog.HealthLabel.Text)) return;
                Snapshot("status");
                Click(dialog.StateButton);
                Advance(180);
                break;
            case 21:
                if (!dialog.StatePage.Visible || string.IsNullOrEmpty(dialog.ExpPLabel.Text)) return;
                Snapshot("stats");
                Click(dialog.CloseButton);
                Key(Keys.S);
                Advance(220);
                break;
            case 22:
                if (!dialog.Visible || !dialog.SkillPage.Visible || dialog.Magics[0].Magic != me.Magics[0]) return;
                Snapshot("skills");
                Click(dialog.Magics[0].SkillButton);
                Advance(220);
                break;
            case 23:
                if (scene.Controls.OfType<AssignKeyPanel>().LastOrDefault() is not { } panel) return;
                Click(panel.FKeys[3]);
                Advance(160);
                break;
            case 24:
                if (scene.Controls.OfType<AssignKeyPanel>().LastOrDefault() is not { Key: 4 } editor) return;
                Snapshot("assign");
                Click(editor.SaveButton);
                Advance(250);
                break;
            case 25:
                if (me.Magics[0].Key != 4) return;
                Click(dialog.CloseButton);
                Key(Keys.F4);
                if (dialog.Visible || !me.HalfMoon) throw new InvalidOperationException("F4 skill assignment failed");
                Console.WriteLine("CHARACTER_ASSIGN_PASS F1 -> F4");
                var belt = scene.BeltDialog.Grid[0];
                if (belt.Item?.Info.Name != "(HP)DrugSmall" || belt.Item.Count != 1)
                    throw new InvalidOperationException("Missing starter potion");
                potionId = belt.Item.UniqueID;
                var rect = belt.DisplayRectangle;
                pointer = new MouseEventArgs(MouseButtons.None,0,rect.X+15,rect.Y+15,0);
                CMain_MouseMove(this,pointer);
                Advance(480);
                break;
            case 26:
                if (MirControl.MouseControl != scene.BeltDialog.Grid[0]) return;
                Snapshot("potion");
                Network.Received += Observe;
                Key(Keys.D1);
                if (!scene.BeltDialog.Grid[0].Locked) throw new InvalidOperationException("Quick slot did not request a potion");
                Advance(50);
                break;
            case 27:
                if (!consumed || scene.BeltDialog.Grid[0].Locked || scene.BeltDialog.Grid[0].Item != null ||
                    me.Inventory.Any(it => it?.UniqueID == potionId)) return;
                Snapshot("consumed");
                Console.WriteLine($"POTION_PASS slot=1 id={potionId} count=1->0 unlocked");
                Passed(me);
                break;
        }
    }
}
