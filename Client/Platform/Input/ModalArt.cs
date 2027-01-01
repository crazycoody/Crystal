// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirGraphics;
using Client.MirScenes;
using static Client.Platform.Graphics.DialogArt;

namespace Client.Platform.Input;

// Keep Crystal's modal control tree and click handlers. Only supply the missing
// skin and hit rectangles. EntryArt already lays out login and selection dialogs.
internal static class ModalArt
{
    private const int Width = 456, Inset = 26, Inner = Width - 2 * Inset;
    private static string L(string zh, string en) => Settings.Language == "Chinese" ? zh : en;

    private static bool NeedsSkin(MirImageControl panel) =>
        panel.Parent is not (LoginScene or SelectScene) &&
        (!panel.Library.HasImages || !Libraries.Title.HasImages);

    private static void Frame(MirImageControl panel, string title, int height)
    {
        Setup(panel, Width, height);
        panel.Location = new Point((Settings.ScreenWidth - Width) / 2, (Settings.ScreenHeight - height) / 2);
        panel.BeforeDraw += (_, _) =>
        {
            Box(0, 0, Settings.ScreenWidth, Settings.ScreenHeight, 0x99051016, 0);
            Panel(panel);
            var p = panel.DisplayLocation;
            Box(p.X + Inset, p.Y + 22, 3, 16, Ice, 1);
            Label(title, p.X + Inset + 15, p.Y + 36, 17, Gold);
            Box(p.X + Inset, p.Y + 57, Inner, 1, Edge, 0);
        };
    }

    private static int Body(MirLabel label, int x = Inset, int y = 75, int width = Inner)
    {
        label.NotControl = true;
        label.AutoSize = label.OutLine = false;
        label.Location = new Point(x, y);
        label.Font = new Font(Settings.FontName, 11f);
        label.DrawFormat = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
        var size = TextRenderer.MeasureText(CMain.Graphics, label.Text, label.Font,
            new Size(width, 0), label.DrawFormat);
        label.Size = new Size(width, Math.Clamp(size.Height, 50, 330));
        return y + label.Size.Height;
    }

    private static void Editor(MirTextBox editor, int x, int y, int width)
    {
        editor.Border = false;
        editor.Location = new Point(x + 10, y + 2);
        editor.Size = new Size(width - 20, 32);
        editor.BackColour = Color.FromArgb(6, 22, 29);
        editor.ForeColour = Color.FromArgb(244, 242, 231);
        editor.BeforeDraw += (_, _) =>
        {
            var p = editor.DisplayLocation;
            var accent = editor.BorderColour == Color.Red ? Danger : editor.TextBox.Focused ? Ice : Edge;
            Box(p.X - 10, p.Y - 2, width, 36, 0xff06161d);
            Box(p.X - 9.5f, p.Y - 1.5f, width - 1, 35, accent, 4, 1);
        };
    }

    private static void Actions(MirImageControl panel, MirButton ok, MirButton cancel, MirButton no = null, bool revive = false)
    {
        int x = Width - Inset;
        Add(cancel, L("取消", "Cancel"));
        Add(no, revive ? L("等待救援", "Wait") : L("否", "No"));
        Add(ok, revive ? L("回城复活", "Revive") : no == null ? L("确定", "OK") : L("是", "Yes"), true);

        void Add(MirButton button, string text, bool primary = false)
        {
            if (button == null) return;
            Button(button, x - 114, panel.Size.Height - 59, 114, 35, text, () => primary && button.Enabled);
            x -= 126;
        }
    }

    internal static void Attach(MirMessageBox panel)
    {
        if (panel.Parent is ReconnectScene reconnect)
        {
            int footer = Body(panel.Label);
            Frame(panel, reconnect.AttemptsExhausted ? L("无法连接", "Unable to connect") :
                L("连接已中断", "Connection lost"), footer + 82);
            Button(panel.NoButton, Width - Inset - 254, footer + 23, 108, 35, L("退出游戏", "Quit"));
            Button(panel.YesButton, Width - Inset - 136, footer + 23, 136, 35, L("重新连接", "Reconnect"), () => true);
            return;
        }
        if (!NeedsSkin(panel)) return;
        int bottom = Body(panel.Label);
        bool revive = panel.Parent is GameScene game && game.RevivePrompt == panel;
        Frame(panel, revive ? L("你已阵亡", "Defeated") : L("提示", "Notice"), bottom + 82);
        Actions(panel, panel.OKButton ?? panel.YesButton, panel.CancelButton, panel.NoButton, revive);
    }

    internal static void Attach(MirInputBox panel)
    {
        if (!NeedsSkin(panel)) return;
        int bottom = Body(panel.CaptionLabel);
        Frame(panel, L("请输入", "Input"), bottom + 128);
        Editor(panel.InputTextBox, Inset, bottom + 10, Inner);
        Actions(panel, panel.OKButton, panel.CancelButton);
    }

    internal static void Attach(MirAmountBox panel)
    {
        if (!NeedsSkin(panel) && Libraries.Prguse2.HasImages) return;
        panel.TitleLabel.Visible = false;
        panel.ItemImage.Location = new Point(Inset, 76);
        panel.ItemImage.Size = new Size(44, 44);
        panel.ItemImage.BeforeDraw += (_, _) =>
        {
            var p = panel.ItemImage.DisplayLocation;
            Box(p.X, p.Y, 44, 44, Well);
            Box(p.X + .5f, p.Y + .5f, 43, 43, Edge, 4, 1);
        };

        int bottom;
        if (panel.InputTextBox != null)
        {
            Editor(panel.InputTextBox, Inset + 60, 80, Inner - 60);
            bottom = 150;
        }
        else bottom = Body(panel.TextLabel, Inset + 60, 88, Inner - 60);

        Frame(panel, panel.TitleLabel.Text, bottom + 82);
        if (panel.InputTextBox != null) panel.BeforeDraw += DrawRange;
        Button(panel.CloseButton, Width - 54, 16, 28, 28, "×");
        Actions(panel, panel.OKButton, panel.CancelButton);

        void DrawRange(object sender, EventArgs e)
        {
            var p = panel.DisplayLocation;
            Label($"{panel.MinAmount:N0}  –  {panel.MaxAmount:N0}", p.X + Inset + 60, p.Y + 141, 13,
                panel.OKButton.Visible ? Muted : Danger);
        }
    }
}
