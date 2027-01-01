// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirScenes;
using Client.MirScenes.Dialogs;

namespace Client.Platform.Drawing;

internal sealed partial class EntryArt
{
    private (int, int) Dialog(MirControl panel, string title, int width, int height)
    {
        int x = (w - width) / 2, y = (h - height) / 2;
        Place(panel, x, y, width, height);
        Box(0, 0, w, h, 0xb3061019);
        Box(x, y, width, height, 0xff10252e, 10);
        Box(x + .5f, y + .5f, width - 1, height - 1, 0xff8b795a, 10, 1);
        Diamond(x + 36, y + 34, 6, Gold);
        Text(title, x + 57, y + 41, 21, Ivory);
        Line(x + 28, y + 61, x + width - 28, y + 61, 0xff30505b);
        return (x + 28, y + 80);
    }

    private void Pair(MirButton ok, MirButton cancel, string label, int x, int y)
    {
        Button(cancel, L("取消", "Cancel"), x, y, 140);
        Button(ok, label, x + 156, y, 140, true);
    }

    private void Account(LoginScene.NewAccountDialog panel)
    {
        var (x, y) = Dialog(panel, L("注册账号", "New account"), 520, 574);
        var fields = new (MirTextBox Box, string Label)[]
        {
            (panel.AccountIDTextBox, L("账号", "Account ID")),
            (panel.Password1TextBox, L("密码", "Password")),
            (panel.Password2TextBox, L("确认密码", "Confirm password")),
            (panel.EMailTextBox, L("电子邮箱", "Email")),
            (panel.UserNameTextBox, L("姓名", "Name")),
            (panel.BirthDateTextBox, L("出生日期", "Date of birth")),
            (panel.QuestionTextBox, L("密保问题", "Secret question")),
            (panel.AnswerTextBox, L("密保答案", "Secret answer"))
        };
        for (int i = 0; i < fields.Length; i++)
            Field(fields[i].Box, fields[i].Label, x + 154, y + 44 * i, 310, 154);
        if (panel.Description.Visible) Paragraph(panel.Description.Text, x, y + 356, 464, 70);
        Pair(panel.OKButton, panel.CancelButton, L("注册", "Register"), x + 168, y + 431);
    }

    private void Password(LoginScene.ChangePasswordDialog panel)
    {
        var (x, y) = Dialog(panel, L("修改密码", "Change password"), 480, 336);
        Field(panel.AccountIDTextBox, L("账号", "Account ID"), x + 158, y, 266, 158);
        Field(panel.CurrentPasswordTextBox, L("当前密码", "Current password"), x + 158, y + 46, 266, 158);
        Field(panel.NewPassword1TextBox, L("新密码", "New password"), x + 158, y + 92, 266, 158);
        Field(panel.NewPassword2TextBox, L("确认新密码", "Confirm password"), x + 158, y + 138, 266, 158);
        Pair(panel.OKButton, panel.CancelButton, L("确认修改", "Change"), x + 128, y + 195);
    }

    private void Keyboard(LoginScene.InputKeyDialog panel)
    {
        int x = (w - PanelWidth - 320) / 2, y = h / 2 - 180;
        Place(panel, x, y, 320, 360);
        Box(x, y, 320, 360, 0xf70c2029, 8);
        Text(L("屏幕键盘", "Keyboard"), x + 20, y + 35, 17, Gold);
        Button(panel.KeyEscButton, L("关闭", "Close"), x + 222, y + 12, 80);
        int index = 0;
        foreach (var key in panel.Controls.OfType<MirButton>())
        {
            if (key == panel.KeyEscButton || key == panel.KeyDelButton ||
                key == panel.KeyRandButton || key == panel.KeyEnterButton) continue;
            string text = key.Controls.OfType<MirLabel>().First().Text;
            Button(key, text, x + 18 + index % 6 * 48, y + 60 + index / 6 * 40, 44);
            index++;
        }
        Button(panel.KeyRandButton, L("打乱", "Shuffle"), x + 18, y + 306, 90);
        Button(panel.KeyDelButton, L("退格", "Back"), x + 115, y + 306, 90);
        Button(panel.KeyEnterButton, L("确定", "Enter"), x + 212, y + 306, 90, true);
    }

    private void Character(NewCharacterDialog panel)
    {
        // Use the roster column so the original animated character remains in view.
        Place(panel, w - PanelWidth, 0, PanelWidth, h);
        int center = w - PanelWidth / 2, x = center - 152, y = h / 2 - 270;
        Heading(L("创建角色", "Create character"), center, y);
        Field(panel.NameTextBox, L("角色名称", "Character name"), x, y + 95, 304);
        Button(panel.MaleButton, L("男", "Male"), x, y + 145, 148, panel.Gender == MirGender.Male);
        Button(panel.FemaleButton, L("女", "Female"), x + 156, y + 145, 148, panel.Gender == MirGender.Female);
        MirButton[] buttons = [panel.WarriorButton, panel.WizardButton, panel.TaoistButton, panel.AssassinButton, panel.ArcherButton];
        for (int i = 0; i < buttons.Length; i++)
        {
            int column = i < 3 ? i * 104 : (i - 3) * 156;
            Button(buttons[i], ((MirClass)i).ToLocalizedString(), x + column, y + (i < 3 ? 198 : 242),
                i < 3 ? 96 : 148, panel.Class == (MirClass)i);
        }
        Paragraph(panel.Description.Text, x, y + 298, 304, 175);
        Button(panel.CancelButton, L("取消", "Cancel"), x, y + 486, 112);
        Button(panel.OKButton, L("创建角色", "Create character"), x + 120, y + 486, 184, true);
    }

    private void ConfirmInput(MirInputBox panel)
    {
        var (x, y) = Dialog(panel, L("确认角色", "Confirm character"), 440, 262);
        Paragraph(panel.CaptionLabel.Text, x, y, 384, 46);
        Field(panel.InputTextBox, "", x, y + 56, 384);
        Pair(panel.OKButton, panel.CancelButton, L("确认", "Confirm"), x + 88, y + 120);
    }

    private void Message(MirMessageBox panel)
    {
        using var font = new Font(Settings.FontName, 15, FontStyle.Regular, GraphicsUnit.Pixel);
        int measured = TextRenderer.MeasureText(graphics, panel.Label.Text, font, new Size(394, 0),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
        int area = Math.Clamp(measured, 62, Math.Max(62, h - 193));
        var (x, y) = Dialog(panel, L("提示", "Notice"), 450, area + 153);
        Paragraph(panel.Label.Text, x, y, 394, area);
        int right = x + 394;
        Action(panel.CancelButton, L("取消", "Cancel"));
        Action(panel.NoButton, L("否", "No"));
        Action(panel.YesButton, L("是", "Yes"));
        Action(panel.OKButton, L("确定", "OK"));

        void Action(MirButton button, string label)
        {
            if (button == null || button.IsDisposed) return;
            Button(button, label, right - 118, y + area + 13, 118);
            right -= 130;
        }
    }
}
