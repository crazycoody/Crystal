// SPDX-License-Identifier: MIT
using System.Drawing;
using Client;
using Client.MirControls;
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using Client.Platform.Input;
using S = ServerPackets;

int checks = 0;
void Check(bool ok, string reason)
{
    if (!ok) throw new InvalidOperationException(reason);
    checks++;
}

void Click(MirControl control)
{
    var r = control.DisplayRectangle;
    CMain.MPoint = new Point(r.Left + r.Width / 2, r.Top + r.Height / 2);
    Check(control.Enabled && !r.IsEmpty && control.IsMouseOver(CMain.MPoint), $"Missing hit area for {control}.");
    control.OnMouseClick(new MouseEventArgs(MouseButtons.Left, 1, CMain.MPoint.X, CMain.MPoint.Y, 0));
}

QuestItemReward Prize(int index, string name, RequiredGender gender = RequiredGender.None) =>
    new() { Item = new ItemInfo { Index = index, Name = name, Image = (ushort)index, RequiredGender = gender }, Count = 2 };

void TestQuest()
{
    GameScene.User = new UserObject { Level = 10, Gender = MirGender.Male };
    using var scene = new GameScene();
    MirScene.ActiveScene = scene;
    GameScene.NPCID = 123;
    var giver = new NPCObject(GameScene.NPCID) { Name = "村口信使", Quests = [] };
    for (int i = 1; i <= 7; i++)
    {
        var quest = new ClientQuestInfo
        {
            Index = i, Name = $"村庄来信 {i}", Group = "任务", NPCIndex = giver.ObjectID, FinishNPCIndex = giver.ObjectID,
            MinLevelNeeded = 1, MaxLevelNeeded = 100, ClassNeeded = RequiredClass.None, RewardGold = 200, RewardCredit = 5, RewardExp = 345,
            Description = ["请把{信件/Gold}交给[NPC:234|药铺掌柜]，并将他的答复带回村庄。"],
            TaskDescription = ["取回 [ITEM:116|药草]，途中留意 [MONSTER:11|狼]。"],
            RewardsFixedItem = [Prize(101, "头盔")],
            RewardsSelectItem = [Prize(102, "长裙", RequiredGender.Female), Prize(103, "项链"), Prize(104, "戒指")]
        };
        giver.Quests.Add(quest);
        GameScene.QuestInfoList.Add(quest);
    }
    giver.Quests[1].Description = [new string('晶', 100), .. Enumerable.Range(0, 200).Select(n => $"任务说明 {n}")];
    scene.NPCDialog.Show();
    Click(scene.NPCDialog.QuestButton);
    var panel = scene.QuestListDialog;
    panel.Draw();
    Check(panel.Visible && !panel.DisplayRectangle.IntersectsWith(scene.NPCDialog.DisplayRectangle),
        "Quest window overlaps NPC dialog.");
    Check(panel.DisplayRectangle.Right < Settings.ScreenWidth && panel.DisplayRectangle.Bottom < Settings.ScreenHeight,
        "Quest list exceeds screen.");
    Check(panel.Rows.All(row => row != null && panel.DisplayRectangle.Contains(row.DisplayRectangle)), "Row bounds.");
    Check(panel.Rows[0].Selected && panel.AcceptButton.Visible && !panel.FinishButton.Visible, "Initial selection.");
    Check(panel.Message.Controls.OfType<MirLabel>().Any(l => l.Text == "药铺掌柜" && l.IsMouseOver(l.DisplayLocation)), "NPC link.");
    Check(panel.Message.Controls.OfType<MirLabel>().Any(l => l.Text == "信件" && l.ForeColour.ToArgb() == Color.Gold.ToArgb()),
        "Quest colour markup.");
    Click(panel.Rows[1]);
    var message = panel.Message;
    Check(panel.SelectedQuest.QuestInfo.Index == 2 && message.CurrentLines.Count > 204 && message.PositionBar.Visible,
        "Selection or long text wrapping.");
    var wheel = new MouseEventArgs(MouseButtons.None, 0, 0, 0, -120);
    message.OnMouseWheel(wheel);
    Check(message.TopLine == 1, "Wheel did not advance.");
    Click(message.ScrollUpButton);
    Check(message.TopLine == 0, "Up arrow did not rewind.");
    var thumb = message.PositionBar;
    CMain.MPoint = thumb.DisplayLocation;
    thumb.OnMouseDown(wheel);
    CMain.MPoint = new Point(CMain.MPoint.X, Settings.ScreenHeight);
    thumb.OnMouseMove(wheel);
    thumb.OnMouseUp(wheel);
    Check(message.TopLine == message.CurrentLines.Count - message.LineCount &&
        message.BottomLine == message.CurrentLines.Count, "Scroll to last line with more lines than pixels.");
    Check(message.Controls.Count < 35, "Scrolled labels leaked.");
    Click(panel.Rows[0]);
    Check(message.TopLine == 0 && !message.PositionBar.Visible, "Selection did not reset scroll position.");
    Click(panel.Rows[^1]);
    Click(panel.NextButton);
    panel.Rows[^1].OnMouseWheel(wheel);
    Check(panel.StartIndex == 2 && panel.SelectedQuest.QuestInfo.Index == 7 && !panel.NextButton.Enabled, "Last task.");
    Click(panel.Rows[0]);
    Click(panel.PreviousButton);
    Click(panel.PreviousButton);
    Check(panel.StartIndex == 0 && panel.SelectedQuest.QuestInfo.Index == 1 && !panel.PreviousButton.Enabled, "First task.");
    Click(panel.AcceptButton);
    Check(!panel.SelectedQuest.Taken, "Accept must wait for the server.");
    var progress = new ClientQuestProgress { Id = 1, Taken = true, TaskList = ["已完成 0 / 1"] };
    scene.ProcessPacket(new S.ChangeQuest { QuestState = QuestState.Add, Quest = progress });
    Check(panel.SelectedQuest == progress && !panel.AcceptButton.Visible && !panel.FinishButton.Visible, "Quest in progress.");
    var completed = new ClientQuestProgress { Id = 1, Taken = true, Completed = true, TaskList = ["已完成 1 / 1"] };
    scene.ProcessPacket(new S.ChangeQuest { QuestState = QuestState.Update, Quest = completed });
    panel.Draw();
    Check(panel.FinishButton.Visible && !panel.AcceptButton.Visible, "Missing finish button.");
    Click(panel.FinishButton);
    var warning = scene.Controls.OfType<MirMessageBox>().Single();
    Click(warning.OKButton);
    var reward = panel.Reward;
    Check(reward.FixedItems[0].Fixed && reward.SelectItems[0].Item.Index == 103 && reward.SelectItems[2] == null,
        "Wrong reward filtering.");
    Click(reward.SelectItems[1]);
    Check(reward.SelectedItemIndex == 2 && reward.SelectedItem.Index == 104, "Selection must preserve the server index.");
    var detail = scene.QuestDetailDialog;
    detail.DisplayQuestDetails(completed);
    detail.Draw();
    Check(detail.Visible && detail.Message.CurrentLines.Contains("已完成 1 / 1"), "Progress missing from quest details.");
    Check(!reward.SelectItems[1].IsDisposed && reward.SelectItems[1].Selected &&
        reward.SelectItems[1] != detail.Reward.SelectItems[1], "Rewards shared across dialogs.");
    detail.Hide();
    Click(panel.FinishButton);
    Check(GameScene.User.CurrentQuests.Contains(completed), "Finishing must wait for server confirmation.");

    var diary = scene.QuestLogDialog;
    var tracker = scene.QuestTrackingDialog;
    panel.Hide();
    diary.Show();
    diary.Draw();
    var entry = diary.TaskGroups.Single().Entries.Single();
    Click(entry.EntryButton);
    Check(detail.Visible && detail.Quest == completed && entry.Selected, "Diary entry opens original details");
    var right = new MouseEventArgs(MouseButtons.Right,1,0,0,0);
    entry.EntryButton.OnMouseClick(right);
    Check(tracker.Visible && tracker.TaskLines.Count == 2 && tracker.TrackedQuestsIds.Contains(1), "Track quest");
    var oldLines = tracker.TaskLines.ToArray();
    tracker.DisplayQuests();
    Check(tracker.TaskLines.Count == 2 && oldLines.All(line => line.IsDisposed), "No obsolete task rows");
    entry.EntryButton.OnMouseClick(right);
    Check(!tracker.Visible && !tracker.TaskLines.Any(), "Untrack and clear stale progress");
    for (int id=2;id<=Globals.MaxConcurrentQuests;id++)
    {
        GameScene.User.CurrentQuests.Add(new ClientQuestProgress
        {
            Id = id, Taken = true,
            QuestInfo = new ClientQuestInfo { Index=id, Name=$"日志测试 {id}", Group="任务" }
        });
    }
    diary.DisplayQuests();
    var group = diary.TaskGroups.Single();
    Check(!group.Entries.Last().Visible, "Long logs must be paged");
    for (int n=0;n<25;n++) diary.OnMouseWheel(wheel);
    Check(group.Entries.Last().Visible && diary.DisplayRectangle.Contains(group.Entries.Last().DisplayRectangle),
        "Last task accessible in 800x600");
    for (int n=0;n<25;n++) diary.OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,0,0,120));
    Click(group.ExpandButton);
    Check(!group.Expanded && group.Entries.All(entry => !entry.Visible), "Collapse group");
    Click(group.ExpandButton);
    Check(group.Expanded && group.Entries[0].Visible, "Expand group");
    diary.Dispose();
    Check(GameScene.User.CurrentQuests.Count == Globals.MaxConcurrentQuests, "Closing the log cannot discard active quests");
}

var initial = Environment.CurrentDirectory;
var profile = Directory.CreateTempSubdirectory("crystal-quests-");
try
{
    Environment.CurrentDirectory = profile.FullName;
    Settings.Language = "Chinese";
    Settings.ScreenWidth = 800;
    Settings.ScreenHeight = 600;
    GameLanguage.LoadClientLanguage(Path.Combine(AppContext.BaseDirectory, "Localization", "Chinese.json"), updateFile: false);
    DXManager.Create();
    MirScene.ActiveScene.Dispose();
    TestQuest();
    Console.WriteLine($"PASS MacQuests ({checks} checks)");
}
finally
{
    DXManager.Dispose();
    Environment.CurrentDirectory = initial;
    profile.Delete(true);
}
