using Client.MirControls;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirScenes.Dialogs;

namespace Client;

public partial class CMain
{
    long experienceBefore;
    int potionsBefore;

    private void VerifyQuest(GameScene scene, UserObject me, Action<MirControl> click,
        Action<int,int> hover, Action<Keys> key, Action<int> advance)
    {
        var npc = scene.NPCDialog;
        var list = scene.QuestListDialog;
        var diary = scene.QuestLogDialog;
        var tracking = scene.QuestTrackingDialog;
        var bag = scene.InventoryDialog;
        int Count(UserItem[] items, string name) => items.Where(i => i?.Info.Name == name).Sum(i => i.Count);
        string person = step >= 60 ? "Jude" : "Jane";
        switch (step)
        {
            case 50:
            case 60:
                var giver = MapControl.ObjectsList.OfType<NPCObject>()
                    .FirstOrDefault(o => o.Name.Contains(person,StringComparison.OrdinalIgnoreCase));
                if (giver == null) return;
                hover(giver.CurrentLocation.X-me.CurrentLocation.X,giver.CurrentLocation.Y-me.CurrentLocation.Y);
                advance(160);
                break;
            case 51:
            case 61:
                if (MapObject.MouseObject is not NPCObject actor || !actor.Name.Contains(person)) return;
                CMain_MouseDown(this,pointer);
                ReleasePointer(pointer);
                advance(300);
                break;
            case 52:
            case 62:
                if (!npc.Visible || !npc.QuestButton.Visible) return;
                click(npc.QuestButton);
                advance(230);
                break;
            case 53:
            case 63:
                if (!list.Visible || list.Rows.FirstOrDefault(r => r?.Quest.QuestInfo.Index == 1) is not { } row) return;
                click(row);
                advance(160);
                break;
            case 54:
                if (list.SelectedQuest?.QuestInfo.Index != 1 || !list.AcceptButton.Visible) return;
                Snapshot("offer");
                experienceBefore = me.Experience;
                potionsBefore = Count(me.Inventory,"(HP)DrugSmall");
                click(list.AcceptButton);
                advance(350);
                break;
            case 55:
                if (!me.CurrentQuests.Any(q => q.Id == 1 && q.Completed) || !tracking.TrackedQuestsIds.Contains(1)
                    || Count(me.QuestInventory,"CannibalLeaves") != 5) return;
                if (npc.Visible) click(npc.CloseButton);
                key(Keys.I);
                advance(220);
                break;
            case 56:
                if (!bag.Visible || npc.Visible) return;
                click(bag.QuestButton);
                advance(200);
                break;
            case 57:
                if (!bag.QuestGrid.Any(c => c.Visible && c.Item?.Info.Name == "CannibalLeaves")) return;
                Snapshot("delivery");
                click(bag.CloseButton);
                key(Keys.Q);
                advance(220);
                break;
            case 58:
                if (!diary.Visible || diary.TaskGroups.SelectMany(g => g.Entries).FirstOrDefault(e => e.Quest.Id == 1) is not { } entry) return;
                click(entry.EntryButton);
                advance(240);
                break;
            case 59:
                if (!scene.QuestDetailDialog.Visible || scene.QuestDetailDialog.Quest?.Id != 1) return;
                Snapshot("journal");
                if (Program.VerifySession == "play")
                {
                    Console.WriteLine("DELIVERY_SAVED_PENDING Jane leaves=5");
                    Passed(me);
                    return;
                }
                key(Keys.Escape);
                advance(220);
                break;
            case 64:
                if (list.SelectedQuest?.QuestInfo.Index != 1 || !list.FinishButton.Visible) return;
                Snapshot("hand-in");
                click(list.FinishButton);
                advance(350);
                break;
            case 65:
                if (me.CurrentQuests.Any(q => q.Id == 1) || !me.CompletedQuests.Contains(1) ||
                    tracking.TrackedQuestsIds.Contains(1) || Count(me.QuestInventory,"CannibalLeaves") != 0 ||
                    Count(me.Inventory,"(HP)DrugSmall") != potionsBefore+1 || me.Experience != experienceBefore+10) return;
                if (npc.Visible) click(npc.CloseButton);
                advance(180);
                break;
            case 66:
                Snapshot("reward");
                Console.WriteLine($"QUEST_PASS Jane -> Jude leaves=5 XP={experienceBefore}->{me.Experience} HP-drug=+1");
                Passed(me);
                break;
        }
    }
}
