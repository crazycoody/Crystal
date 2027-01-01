// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirGraphics;
using Client.MirScenes.Dialogs;
using static Client.Platform.Graphics.DialogArt;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MacQuests")]

namespace Client.Platform.Graphics;

internal static class QuestArt
{
    private const int Width = 366, Height = 552;
    private static string L(string zh, string en) => Settings.Language == "Chinese" ? zh : en;

    internal static void Attach(QuestListDialog dialog, MirButton close, MirButton leave, MirButton help)
    {
        Attach(dialog, dialog.Message, dialog.Reward, close, L("可用任务", "Quests"), 164);
        Button(dialog.PreviousButton, 329, 42, 24, 22, "▲");
        Button(dialog.NextButton, 329, 132, 24, 22, "▼");
        Button(dialog.AcceptButton, 14, 508, 144, 31, L("接取任务", "Accept"), () => true);
        Button(dialog.FinishButton, 14, 508, 144, 31, L("交付任务", "Complete"), () => true, Gold);
        Button(leave, 244, 508, 108, 31, L("离开", "Leave"));
        Button(help, 295, 7, 26, 24, "?");
        dialog.BeforeDraw += (_, _) =>
        {
            var r = dialog.DisplayRectangle;
            int index = dialog.StartIndex + dialog.FindSelectedIndex();
            Label($"{index + 1} / {dialog.Quests.Count}", r.X + 140, r.Y + 26, 13, Muted);
            if (!dialog.AcceptButton.Visible && !dialog.FinishButton.Visible)
                Label(dialog.SelectedQuest?.Taken == true ? L("任务进行中", "In progress") :
                    L("任务栏已满", "Quest log full"), r.X + 18, r.Bottom - 24, 13, Gold);
        };
    }

    internal static void Attach(QuestDetailDialog dialog, MirButton share, MirButton abandon, MirButton close)
    {
        Attach(dialog, dialog.Message, dialog.Reward, close, L("任务详情", "Quest details"), 48);
        Button(share, 14, 508, 136, 31, L("分享任务", "Share"));
        Button(abandon, 216, 508, 136, 31, L("放弃任务", "Abandon"), accent: Danger);
    }

    private static void Attach(MirImageControl panel, QuestMessage body, QuestRewards rewards,
        MirButton close, string title, int top)
    {
        Setup(panel, Width, Height);
        panel.Index = -1;
        panel.Location = new Point(Settings.ScreenWidth - 380, 14);
        panel.BeforeDraw += (_, _) =>
        {
            var r = panel.DisplayRectangle;
            Panel(panel);
            Label(title, r.X + 16, r.Y + 26, 17, Gold);
            Box(r.X + 13, r.Y + top - 4, 310, 350 - top, 0xff08151c);
            Box(r.X + 340, r.Y + top + 20, 2, 302 - top, Edge);
        };
        Button(close, 327, 7, 26, 24, "×");
        body.Location = new Point(18, top);
        body.Size = new Size(300, 346 - top);
        body.PosX = 329;
        body.PosMinY = top + 24;
        body.PosMaxY = 295;
        body.PositionBar.Index = body.PositionBar.HoverIndex = body.PositionBar.PressedIndex = -1;
        Button(body.ScrollUpButton, 329, top, 24, 22, "▲");
        Button(body.ScrollDownButton, 329, 322, 24, 22, "▼");
        Button(body.PositionBar, body.PosX, body.PosMinY, 24, 24, "≡");
        rewards.Location = new Point(13, 353);
        rewards.Size = new Size(340, 145);
    }

    internal static void Row(QuestRow row, int index)
    {
        row.Location = new Point(13, 42 + index * 23);
        row.Size = new Size(310, 21);
        row.IconImage.NotControl = row.SelectedImage.NotControl = true;
        row.NameLabel.Location = new Point(59, 1);
        row.NameLabel.Size = new Size(182, 19);
        row.NameLabel.Font = new Font(Settings.FontName, 9.5f);
        row.NameLabel.OutLine = row.RequirementLabel.OutLine = false;
        row.RequirementLabel.Location = new Point(6, 1);
        row.RequirementLabel.Size = new Size(51, 19);
        row.RequirementLabel.ForeColour = Color.FromArgb(unchecked((int)Muted));
        row.MouseWheel += (_, e) =>
        {
            if (row.Parent is not QuestListDialog panel || e.Delta == 0) return;
            var button = e.Delta > 0 ? panel.PreviousButton : panel.NextButton;
            if (button.Enabled) button.InvokeMouseClick(EventArgs.Empty);
        };
        row.BeforeDraw += (_, _) =>
        {
            var r = row.DisplayRectangle;
            var quest = row.Quest;
            Box(r.X, r.Y, r.Width, r.Height, row.Selected ? 0xff23494b : MirControl.MouseControl == row ? 0xff203c43 : Well);
            if (row.Selected) Box(r.X, r.Y + 2, 2, r.Height - 4, Ice);
            string state = quest.Completed ? L("可交付", "Ready") : quest.Taken ? L("进行中", "Active") : L("可接取", "New");
            Label(state, r.Right - 33, r.Y + 14, 11, quest.Completed ? Gold : quest.Taken ? Muted : Ice, true);
        };
    }

    internal static void Rewards(QuestRewards panel)
    {
        var r = panel.DisplayRectangle;
        var quest = panel.Quest.QuestInfo;
        Box(r.X, r.Y, r.Width, r.Height, Well, 6);
        Label(L("经验 ", "Exp ") + quest.RewardExp.ToString("N0"), r.X + 9, r.Y + 19, 12, Ice);
        Label(L("金币 ", "Gold ") + quest.RewardGold.ToString("N0"), r.X + 119, r.Y + 19, 12, Gold);
        Label(L("元宝 ", "Credit ") + quest.RewardCredit.ToString("N0"), r.X + 226, r.Y + 19, 12, Text);
        Label(L("固定奖励", "Fixed"), r.X + 9, r.Y + 54, 12, Muted);
        Label(L("任选其一", "Pick one"), r.X + 9, r.Y + 98, 12, Muted);
        if (panel.FixedItems[0] == null) Label("—", r.X + 88, r.Y + 54, 13, Muted);
        if (panel.SelectItems[0] == null) Label("—", r.X + 88, r.Y + 98, 13, Muted);
        string name = MirControl.MouseControl is QuestCell cell && cell.Parent == panel ? cell.Item?.FriendlyName :
            panel.SelectedItem?.FriendlyName ?? panel.FixedItems[0]?.Item?.FriendlyName;
        if (name != null) Label(JevText.Translate(name), r.X + 9, r.Bottom - 8, 12, Gold);
    }

    internal static void RewardCell(QuestCell cell)
    {
        var r = cell.DisplayRectangle;
        bool hot = MirControl.MouseControl == cell;
        Box(r.X, r.Y, r.Width, r.Height, cell.Selected ? 0xff23524c : 0xff091820);
        Box(r.X + .5f, r.Y + .5f, r.Width - 1, r.Height - 1, cell.Selected ? Gold : hot ? Ice : Edge, 4, 1);
        var p = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
        var size = Libraries.Items.GetTrueSize(cell.Item.Image);
        if (size.IsEmpty) DialogArt.Cursor(cell.Item.Image, p);
        else Libraries.Items.Draw(cell.Item.Image, p.X - size.Width / 2, p.Y - size.Height / 2);
        if (cell.Count <= 1) return;
        var count = cell.Count.ToString();
        int width = count.Length * 7 + 5;
        Box(r.Right - width, r.Bottom - 13, width, 13, Ink);
        Label(count, r.Right - width * .5f, r.Bottom - 2, 11, Gold, true);
    }
}
