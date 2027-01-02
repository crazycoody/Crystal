// SPDX-License-Identifier: MIT
using Client.MirNetwork;
using Client.MirObjects;
using Client.MirScenes;
using System.Text.Json;

namespace Client;

// Compare the original game packets across two independent client/server
// lifetimes. This witness is read only by --verify-session, never by gameplay.
public partial class CMain
{
    private string previousProgress;

    private static string Progress(UserObject me, GameScene scene)
    {
        static object Items(UserItem[] items) => items.Select((item, slot) => item == null ? null :
            new { slot, item.UniqueID, item.ItemIndex, item.Count }).Where(i => i != null);
        return JsonSerializer.Serialize(new
        {
            me.Name, job = me.Class.ToString(), me.Level, me.Experience, GameScene.Gold,
            map = Path.GetFileNameWithoutExtension(scene.MapControl.FileName),
            me.CurrentLocation.X, me.CurrentLocation.Y,
            skills = me.Magics.OrderBy(m => m.Spell).Select(m => new { m.Spell, m.Key, m.Level }),
            bag = Items(me.Inventory), worn = Items(me.Equipment), goods = Items(me.QuestInventory),
            pending = me.CurrentQuests.OrderBy(q => q.Id).Select(q => new { q.Id, q.Completed }),
            completed = me.CompletedQuests.OrderBy(id => id),
            tracking = scene.QuestTrackingDialog.TrackedQuestsIds.OrderBy(id => id)
        });
    }

    private void VerifyRestore(GameScene scene, UserObject me)
    {
        if (step == 0)
        {
            string before = Program.VerifySession switch
            {
                "return-hunt" => "hunt",
                "return-revive" => "revive",
                "resume" or "buy-used" => "play",
                "return-used" => "buy-used",
                _ => "resume"
            };
            string path = Path.Combine(Program.VerifyRoot, before, Expected.ToString(), "progress.json");
            previousProgress = File.ReadAllText(path);
            step = 1;
            next = Time + 600;
            return;
        }

        var profile = Program.Profile(Expected);
        string current = Progress(me, scene);
        if (profile == null || profile.Job != me.Class || profile.Name != me.Name ||
            profile.Level != me.Level || profile.Gold != GameScene.Gold ||
            profile.X != me.CurrentLocation.X || profile.Y != me.CurrentLocation.Y ||
            profile.Map != Path.GetFileNameWithoutExtension(scene.MapControl.FileName) ||
            profile.SkillKey != me.GetMagic(Professions.FirstSkill(me.Class))?.Key ||
            current != previousProgress)
        {
            if (Time < next + 3000) return;
            File.WriteAllText(Path.Combine(Program.Verify, "actual.json"), current);
            throw new InvalidOperationException($"Restored state differs from {profile} or previous progress.json");
        }

        if (Program.VerifySession == "return-hunt")
        {
            if (MapControl.ObjectsList.Any(o => o.Name == "Quartz") ||
                me.Experience != 5 || !me.Inventory.Any(i => i?.ItemIndex == 880 && i.Count == 1))
                throw new InvalidOperationException("Missing hunting progress or training monsters in a normal world.");
            Console.WriteLine("NORMAL_WORLD_PASS restored XP=5 BugShell=1");
        }
        if (Program.VerifySession == "return-revive")
        {
            if (me.Dead || me.HP != 29 || me.MP != 65 || me.CurrentLocation != new Point(288,615))
                throw new InvalidOperationException($"Revival was not persisted {me.HP}/{me.MP} {me.CurrentLocation}");
            Console.WriteLine("REVIVE_RESTORE_PASS hp=29 mp=65");
        }
        Snapshot("restored");
        Console.WriteLine($"RESTORE_PASS {me.Class} map={profile.Map} x={profile.X} y={profile.Y} " +
            $"gold={GameScene.Gold} XP={me.Experience} key={profile.SkillKey} active={me.CurrentQuests.Count} finished={me.CompletedQuests.Count}");
        if (Program.VerifySession is "buy-used" or "return-used")
        {
            if (Expected != MirClass.Wizard) throw new InvalidOperationException("Expected the shop verification profile.");
            Network.Received -= Observe;
            Network.Received += ObserveWorld;
            step = 30;
            next = Time + 200;
            return;
        }
        if (Expected == MirClass.Taoist && Program.VerifySession == "resume")
        {
            if (!me.CurrentQuests.Any(q => q.Id == 1 && q.Completed) ||
                !scene.QuestTrackingDialog.TrackedQuestsIds.Contains(1))
                throw new InvalidOperationException("Missing active delivery or quest tracking");
            experienceBefore = me.Experience;
            potionsBefore = me.Inventory.Where(i => i?.Info.Name == "(HP)DrugSmall").Sum(i => i.Count);
            step = 60;
            next = Time + 200;
            return;
        }
        if (Program.VerifySession == "reward" && (!me.CompletedQuests.Contains(1) || me.Experience != 10))
            throw new InvalidOperationException("Missing delivery reward");
        Passed(me);
    }
}
