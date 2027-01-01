// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirScenes.Dialogs;
using static Client.Platform.Graphics.DialogArt;

namespace Client.Platform.Graphics;

internal static class KeyboardArt
{
    private const int RowHeight = 25, ListTop = 76, ListWidth = 626;
    private static bool Chinese => Settings.Language == "Chinese";

    internal static void Attach(KeyboardLayoutDialog dialog)
    {
        Setup(dialog, 696, 568);
        // MirControl clamps dragging to TrueSize, which otherwise comes from the legacy sprite.
        dialog.Library = dialog.PositionBar.Library = null;
        dialog.Location = new Point((Settings.ScreenWidth - dialog.Size.Width) / 2,
            (Settings.ScreenHeight - dialog.Size.Height) / 2);
        dialog.TitleLabel.Visible = dialog.PageLabel.Visible = false;
        dialog.EnforceButtonLabel.Visible = dialog.EnforceButtonChecked.Visible = false;
        Button(dialog.CloseButton, 650, 10, 26, 26, "×", accent: Danger);
        Button(dialog.EnforceButton, 20, 518, 146, 32, Chinese ? "严格匹配" : "Strict modifiers", () => dialog.Enforce);
        Button(dialog.ResetButton, 536, 518, 140, 32, Chinese ? "恢复默认" : "Reset defaults", accent: Gold);

        const int sliderSize = 22;
        dialog.PosX = 654;
        dialog.PosMinY = ListTop + sliderSize + 4;
        int end = ListTop + RowHeight * dialog.LineCount - sliderSize;
        dialog.PosMaxY = end - sliderSize - 4;
        Button(dialog.ScrollUpButton, dialog.PosX, ListTop, sliderSize, sliderSize, "▲");
        Button(dialog.ScrollDownButton, dialog.PosX, end, sliderSize, sliderSize, "▼");
        Button(dialog.PositionBar, dialog.PosX, dialog.PosMinY, sliderSize, sliderSize, "≡");

        dialog.BeforeDraw += (_, _) =>
        {
            Panel(dialog);
            var p = dialog.DisplayLocation;
            Label(Chinese ? "快捷键设置" : "Keyboard shortcuts", p.X + 20, p.Y + 31, 19, Gold);
            int last = Math.Min(dialog.TotalLines, dialog.TopLine + dialog.LineCount);
            Label($"{dialog.TopLine + 1} – {last}   /   {dialog.TotalLines}", p.X + 578, p.Y + 29, 13, Muted, true);
            Box(p.X + 20, p.Y + 47, ListWidth, 26, Well);
            Label(Chinese ? "操作" : "Action", p.X + 32, p.Y + 65, 13, Muted);
            Label(Chinese ? "默认按键" : "Default", p.X + 373, p.Y + 65, 13, Muted, true);
            Label(Chinese ? "当前按键" : "Current", p.X + 555, p.Y + 65, 13, Ice, true);
            Box(p.X + dialog.PosX + 9, p.Y + dialog.PosMinY, 4, dialog.PosMaxY - dialog.PosMinY + sliderSize, Well, 2);

            string hint = Chinese ? "点击当前按键进行修改，修改后自动保存。"
                : "Click a current shortcut to edit it. Changes save automatically.";
            string status = dialog.StatusText;
            Label(status.Length == 0 ? hint : status, p.X + 22, p.Y + 502, 13,
                dialog.StatusWarning ? Danger : status.Length == 0 ? Muted : Ice, maxWidth: 648);
            string rule = dialog.Enforce
                ? (Chinese ? "已开启 · 必须完全匹配修饰键" : "On · Match the exact modifier keys")
                : (Chinese ? "已关闭 · 允许同时按下其他修饰键" : "Off · Allow extra modifier keys");
            Label(rule, p.X + 179, p.Y + 539, 12, Muted);
        };
    }

    private static string GroupName(string group) => !Chinese ? group : group switch
    {
        "Belt" => "物品快捷栏",
        "Combat" => "战斗",
        "Dialogs" => "界面与窗口",
        "General" => "通用",
        "Skillbar" => "技能快捷栏",
        "Toggle" => "模式切换",
        _ => group
    };

    internal static void Row(KeyboardLayoutDialog dialog, MirControl row, int index)
    {
        row.Size = new Size(ListWidth, RowHeight);
        row.Location = new Point(20, ListTop + index * RowHeight);
        if (row is KeybindHeadingRow heading)
        {
            string group = GroupName(heading.BulletLabel.Text);
            heading.BulletImage.Visible = heading.BulletLabel.Visible = heading.SpacerImage.Visible = false;
            row.BeforeDraw += (_, _) =>
            {
                var p = row.DisplayLocation;
                Box(p.X, p.Y + 1, ListWidth, 23, 0xff1c363c, 3);
                Box(p.X + 1, p.Y + 6, 3, 13, Gold, 1);
                Label(group, p.X + 12, p.Y + 17, 13, Gold);
            };
            return;
        }

        var item = (KeybindRow)row;
        item.BindName.Visible = item.DefaultBind.Visible = false;
        string original = HelpArt.FormatKey(item.DefaultBind.Text);
        string current = HelpArt.FormatKey(CMain.InputKeys.GetKey(item.KeyBind.function));
        string empty = Chinese ? "未绑定" : "Unbound";
        var button = item.CurrentBindButton;
        button.Text = "";
        var conflict = KeyboardLayoutDialog.FindConflict(item.KeyBind);
        if (conflict != null)
            button.Hint = Chinese ? $"与「{conflict.Description}」按键冲突" : $"Shortcut conflict with {conflict.Description}";
        Setup(button, 180, 22);
        button.Location = new Point(445, 1);
        row.BeforeDraw += (_, _) =>
        {
            var p = row.DisplayLocation;
            if (index % 2 == 0) Box(p.X, p.Y, ListWidth, RowHeight, 0x50193239, 2);
            Label(item.BindName.Text, p.X + 12, p.Y + 17, 13, Text, maxWidth: 255);
            Label(original.Length == 0 ? empty : original, p.X + 353, p.Y + 17, 12, Muted, true, 160);
        };
        button.BeforeDraw += (_, _) =>
        {
            var p = button.DisplayLocation;
            bool waiting = dialog.WaitingForBind == item.KeyBind;
            bool active = waiting || MirControl.MouseControl == button;
            uint accent = waiting ? Gold : conflict != null ? Danger : Ice;
            Box(p.X, p.Y, 180, 22, active ? 0xff23494b : Well);
            if (active || conflict != null) Box(p.X + .5f, p.Y + .5f, 179, 21, accent, 4, 1);
            string label = waiting ? (Chinese ? "请按键…" : "Press a key…") : current.Length == 0 ? empty : current;
            Label(label, p.X + 90, p.Y + 15, label.Length > 22 ? 10 : 12,
                active || conflict != null ? accent : current.Length == 0 ? Muted : current == original ? Text : Ice, true, 170);
        };
    }
}
