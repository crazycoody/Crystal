// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using SkiaSharp;
using static System.MathF;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MacDrawing")]

namespace Client.Platform.Drawing;

// Keep the original control tree, animations, validation and network actions.
// The modern skin and the native editors share the same hit rectangles.
internal sealed partial class EntryArt
{
    private const int PanelWidth = 386;
    private const uint Gold = 0xfff4d49d, Ice = 0xff75ead9, Ivory = 0xfff4f2e7, Muted = 0xffa7bdc3;
    private static readonly SKTypeface font = SKFontManager.Default.MatchCharacter('晶') ?? SKTypeface.Default;
    private static SKBitmap background;
    private readonly SKCanvas canvas;
    private readonly SKPaint pen;
    private readonly int w, h;
    private readonly Graphics graphics;

    private EntryArt(Graphics target, SKPaint paint, int width, int height)
    {
        graphics = target;
        canvas = target.Canvas;
        pen = paint;
        w = width;
        h = height;
    }

    private static string L(string zh, string en) => Settings.Language == "Chinese" ? zh : en;

    // Run before the original scene texture is cached, including on the first
    // frame of a newly created dialog or a shuffled on-screen keyboard.
    internal static void Prepare(MirScene scene)
    {
        if (Program.QuickPlay || scene is not (LoginScene or SelectScene) || scene.IsDisposed) return;
        scene.BackColour = Color.FromArgb(12, 30, 39);
        var backdrop = scene is SelectScene selection ? selection.Background :
            scene.Controls.OfType<MirAnimatedControl>().First();
        backdrop.NotControl = false;
        Place(backdrop, 0, 0, Settings.ScreenWidth, Settings.ScreenHeight);
        foreach (var child in scene.Controls) PrepareControl(child, backdrop);

        if (scene is not SelectScene select) return;
        var create = scene.Controls.OfType<NewCharacterDialog>().FirstOrDefault(c => c.Visible);
        // The original ChrSel animation includes the wizard's additive pass.
        // Only one model should occupy the original display anchor at a time.
        select.CharacterDisplay.Visible = create == null &&
            select.CharacterButtons.Take(select.Characters.Count).Any(c => c.Selected);
        if (create != null)
        {
            Place(create, Settings.ScreenWidth - PanelWidth, 0, PanelWidth, Settings.ScreenHeight);
            var anchor = select.CharacterDisplay.DisplayLocationWithoutOffSet;
            create.CharacterDisplay.Location = new Point(anchor.X - create.DisplayLocation.X,
                anchor.Y - create.DisplayLocation.Y);
        }
    }

    private static void PrepareControl(MirControl control, MirImageControl backdrop)
    {
        if (control is LocalRoster || control.IsDisposed) return;
        // Leave visibility intact. Validation changes the description label and
        // keyboard button text even while the modern skin owns their pixels.
        control.Border = false;
        if (control is MirLabel)
        {
            control.NotControl = true;
            control.DrawControlTexture = false;
        }
        else if (control is MirImageControl image && image != backdrop)
        {
            if (image is MirAnimatedControl) image.NotControl = true;
            else
            {
                image.DrawImage = false;
                if (image.GetType() == typeof(MirImageControl)) image.NotControl = true;
            }
        }
        foreach (var child in control.Controls) PrepareControl(child, backdrop);
    }

    public static void Draw(SKBitmap frame, MirScene scene)
    {
        if (frame == null || scene == null || scene.IsDisposed) return;
        if (scene is not (LoginScene or SelectScene) ||
            (Program.QuickPlay && !Program.TestArtwork && !scene.Controls.Any(c => c is LocalRoster && c.Visible)))
        {
            background?.Dispose();
            background = null;
            return;
        }

        using var target = new Bitmap(frame.Width, frame.Height, frame.RowBytes,
            PixelFormat.Format32bppArgb, frame.GetPixels());
        using var g = Graphics.FromImage(target);
        using var paint = new SKPaint { IsAntialias = true };
        var art = new EntryArt(g, paint, frame.Width, frame.Height);
        art.Render(scene);
        frame.NotifyPixelsChanged();
    }

    private void Render(MirScene scene)
    {
        int left = w - PanelWidth;
        var roster = scene.Controls.OfType<LocalRoster>().FirstOrDefault(c => c.Visible);
        if (Program.TestArtwork && (background == null || background.Width != w || background.Height != h))
        {
            background?.Dispose();
            background = new SKBitmap(w, h, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var image = new Bitmap(w, h, background.RowBytes, PixelFormat.Format32bppArgb, background.GetPixels());
            using var g = Graphics.FromImage(image);
            new EntryArt(g, pen, w, h).Landscape();
        }
        var create = scene.Controls.OfType<NewCharacterDialog>().FirstOrDefault(c => c.Visible);
        if (Program.TestArtwork)
        {
            canvas.DrawBitmap(background, 0, 0);
            var job = roster?.Selected ?? (Program.QuickPlay ? Program.LocalClass : MirClass.Warrior);
            if (scene is SelectScene selection)
            {
                int index = Array.FindIndex(selection.CharacterButtons, c => c.Selected);
                if (index >= 0 && index < selection.Characters.Count) job = selection.Characters[index].Class;
            }
            Portrait(create?.Class ?? job, left * .48f, h * .73f);
        }
        Box(left, 0, PanelWidth, h, 0xff0c1e27);
        Line(left, 0, left, h, 0xff997f58, 2);
        Line(left + 6, 0, left + 6, h, 0x444facad);
        int center = left + PanelWidth / 2;
        string endpoint = !Program.Local ? $"{Settings.IPAddress}   /   {Settings.Port}" :
            Program.Training ? L("练习场  ·  退出后不保存", "Training  ·  No saves") :
            Program.SaveDirectory == null ? L("临时世界  ·  退出后不保存", "Temporary world  ·  No saves") :
            L("本机世界  ·  自动保存", "Local world  ·  Autosave");
        Text(endpoint, center, h - 27, 13, Muted, true);

        if (roster != null)
        {
            Roster(roster, center);
            ToolbarButton(roster.Assets, 22, false);
            ToolbarButton(roster.Display, 172, true);
        }
        else if (create != null) Character(create);
        else if (scene is LoginScene login) Login(login);
        else if (scene is SelectScene select) Select(select);

        var modal = scene.Controls.LastOrDefault(c => c.Visible && c.Modal);
        switch (modal)
        {
            case MirInputBox input: ConfirmInput(input); break;
            case MirMessageBox message when scene is LoginScene && message.Buttons == MirMessageBoxButtons.Cancel:
                Place(message, left, 0, PanelWidth, h);
                Text(message.Label.Text?.ReplaceLineEndings(" "), center, h / 2 + 52, 13, Muted, true);
                Button(message.CancelButton, L("取消连接", "Cancel"), center - 77, h / 2 + 80, 154);
                break;
            case MirMessageBox message: Message(message); break;
        }
    }

    private static void Place(MirControl control, int x, int y, int width, int height)
    {
        if (control is MirImageControl image && image.AutoSize)
        {
            image.NotControl = false;
            image.AutoSize = false;
            // Old labels can still overlap a button at its new position.
            foreach (var child in image.Controls)
                if (child is MirLabel or MirAnimatedControl || child.GetType() == typeof(MirImageControl))
                    child.NotControl = true;
        }
        var parent = control.Parent?.DisplayLocation ?? Point.Empty;
        control.Location = new Point(x - parent.X, y - parent.Y);
        control.Size = new Size(width, height);
    }

    private void ToolbarButton(MirControl button, int x, bool display)
    {
        const int y = 22, width = 140, height = 36;
        Place(button, x, y, width, height);
        bool hot = MirControl.MouseControl == button && button.Enabled;
        var ink = hot ? Ice : Gold;
        Box(x, y, width, height, hot ? 0xff20444cu : 0xd60c1e27u, 6);
        Box(x + .5f, y + .5f, width - 1, height - 1, hot ? Ice : 0xff34515a, 6, 1);
        if (display)
        {
            Box(x + 13, y + 10, 17, 12, ink, 2, 1.5f);
            Line(x + 21, y + 22, x + 21, y + 25, ink);
            Line(x + 16, y + 25, x + 26, y + 25, ink);
        }
        else
        {
            Box(x + 13, y + 11, 8, 5, ink, 1);
            Box(x + 13, y + 14, 17, 11, ink, 2);
            Line(x + 15, y + 16, x + 28, y + 16, 0xff183542);
        }
        Text(display ? L("画面设置", "Display") : L("资源管理", "Assets"), x + 69, y + 23, 14, Ivory, true);
        Text(display ? "F7" : "F6", x + 118, y + 22, 12, Muted, true);
    }

    private void Heading(string title, int x, int y)
    {
        Line(x - 75, y, x - 17, y, 0x668fb6ae);
        Line(x + 17, y, x + 75, y, 0x668fb6ae);
        Diamond(x, y, 7, Gold);
        Text(title, x, y + 49, 26, Ivory, true);
    }

    private void Button(MirControl button, string label, int x, int y, int width, bool primary = false, int height = 36, bool available = true)
    {
        Place(button, x, y, width, height);
        button.NotControl = !available;
        bool enabled = available && button.Enabled;
        bool hot = MirControl.MouseControl == button && enabled;
        bool down = hot && MirControl.ActiveControl == button;
        uint fill = !enabled ? 0xff162d36u : down ? 0xff86beb6u : primary ? (hot ? Ivory : Gold) :
            hot ? 0xff275055u : 0xff142e38u;
        Box(x, y, width, height, fill, 5);
        if (!primary && enabled) Box(x + .5f, y + .5f, width - 1, height - 1, hot ? Ice : 0xff34515a, 5, 1);
        Text(label, x + width / 2, y + height / 2 + 5 + (down ? 1 : 0), height >= 42 ? 16 : 14,
            !enabled ? 0xff749099u : primary || down ? 0xff0e2630u : Ivory, true);
    }

    private void Field(MirTextBox editor, string label, int x, int y, int width, int labelWidth = 0)
    {
        if (label.Length > 0) Text(label, labelWidth > 0 ? x - labelWidth : x, labelWidth > 0 ? y + 23 : y - 9, 14, Muted);
        Box(x, y, width, 36, 0xff06161d, 4);
        var accent = editor.TextBox.Focused ? Gold : editor.BorderColour == Color.Red && editor.Text.Length != 0 ?
            0xfff18474u : 0xff416169u;
        Box(x + .5f, y + .5f, width - 1, 35, accent, 4, 1);
        Place(editor, x + 10, y + 3, width - 20, 30);
        editor.BackColour = Color.FromArgb(6, 22, 29);
        editor.ForeColour = Color.FromArgb(244, 242, 231);
    }

    private void Paragraph(string text, int x, int y, int width, int height)
    {
        const TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
        var bounds = new Rectangle(x, y, width, height);
        for (int size = 15; size >= 12; size--)
        {
            using var face = new Font(Settings.FontName, size, FontStyle.Regular, GraphicsUnit.Pixel);
            if (size > 12 && TextRenderer.MeasureText(graphics, text, face, bounds.Size, flags).Height > height)
                continue;
            TextRenderer.DrawText(graphics, text, face, bounds, Color.FromArgb(197, 222, 223), flags);
            break;
        }
    }

    private void Login(LoginScene scene)
    {
        var backdrop = scene.Controls.OfType<MirAnimatedControl>().First();
        Place(backdrop, 0, 0, w, h);
        var panel = backdrop.Controls.OfType<LoginScene.LoginDialog>().FirstOrDefault();
        int center = w - PanelWidth / 2;
        int x = center - 145, y = h / 2 - 200;
        // Keep credentials off the local loading screen. If the server refuses
        // automatic login, the normal dialog must still be usable.
        bool automatic = Program.QuickPlay && panel != null && !panel.OKButton.Enabled &&
            !string.IsNullOrEmpty(panel.PasswordTextBox.Text);
        if (panel?.Visible == true && !automatic)
        {
            Place(panel, x, y, 290, 424);
            panel.AccountIDTextBox.Visible = true;
            panel.PasswordTextBox.Visible = true;
            bool localAccount = Program.Local && !Program.QuickPlay;
            Heading(localAccount ? L("本机账号登录", "Local sign-in") : L("登录游戏", "Sign in"), center, y);
            if (localAccount)
                Text(L("首次使用请先注册，登录后创建角色。", "Register first, then sign in and create a character."),
                    center, y + 73, 12, Ice, true);
            Field(panel.AccountIDTextBox, L("账号", "Account ID"), x, y + 105, 290);
            Field(panel.PasswordTextBox, L("密码", "Password"), x, y + 181, 290);
            Text($"{Globals.MinAccountIDLength}–{Globals.MaxAccountIDLength}  Aa / 0–9", x + 200, y + 96, 12, Muted);
            Text($"{Globals.MinPasswordLength}–{Globals.MaxPasswordLength}  Aa / 0–9", x + 200, y + 172, 12, Muted);
            Button(panel.OKButton, panel.AccountIDTextBox.Enabled ? L("登  录", "Sign in") : L("登录中…", "Signing in…"), x, y + 244, 290, true, 44);
            Button(panel.AccountButton, L("注册账号", "New account"), x, y + 310, 140);
            Button(panel.PassButton, L("修改密码", "Change password"), x + 150, y + 310, 140);
            Button(panel.ViewKeyButton, L("屏幕键盘", "Keyboard"), x, y + 356, 140);
            Button(panel.CloseButton, L("退出游戏", "Quit"), x + 150, y + 356, 140);
        }
        else if (!backdrop.Controls.Any(c => c.Visible &&
            c is LoginScene.NewAccountDialog or LoginScene.ChangePasswordDialog))
        {
            if (automatic)
            {
                panel.AccountIDTextBox.Visible = false;
                panel.PasswordTextBox.Visible = false;
            }
            Heading(!scene.Enabled ? L("正在读取角色", "Loading characters") :
                L("正在连接服务器", "Connecting"), center, h / 2 - 80);
            for (int i = 0; i < 5; i++)
                Diamond(center - 44 + i * 22, h / 2 + 16, 4, Fade(Ice, .58f + .4f * Cos(CMain.Time / 240f - i)));
        }

        foreach (var child in backdrop.Controls)
        {
            if (!child.Visible) continue;
            if (child is LoginScene.NewAccountDialog account) Account(account);
            if (child is LoginScene.ChangePasswordDialog change) Password(change);
            if (child is LoginScene.InputKeyDialog keys) Keyboard(keys);
        }
    }

    private void Select(SelectScene scene)
    {
        Place(scene.Background, 0, 0, w, h);
        if (scene.Assets != null)
        {
            ToolbarButton(scene.Assets, 22, false);
            ToolbarButton(scene.Display, 172, true);
        }
        int center = w - PanelWidth / 2, x = center - 150, y = h / 2 - 245;
        Heading(L("选择角色", "Choose character"), center, y);
        scene.CreditsButton.Visible = false; // No handler in the original scene.
        scene.LastAccessLabel.NotControl = true;
        scene.ServerLabel.NotControl = true;
        int selected = -1;
        for (int i = 0; i < scene.CharacterButtons.Length; i++)
        {
            var slot = scene.CharacterButtons[i];
            int top = y + 74 + i * 65;
            Place(slot, x, top, 300, 57);
            bool occupied = i < scene.Characters.Count;
            slot.NotControl = !occupied;
            bool active = slot.Selected && occupied;
            bool hot = occupied && MirControl.MouseControl == slot;
            if (active) selected = i;
            Box(x, top, 300, 57, active ? 0xff24454au : hot ? 0xff1b3942u : 0xff112832u, 5);
            Box(x + .5f, top + .5f, 299, 56, active ? Gold : hot ? Ice : 0xff28424au, 5, 1);
            Diamond(x + 26, top + 29, 7, active ? Gold : occupied ? Ice : 0xff35515au);
            if (!occupied)
            {
                Text(L("空位", "Empty slot"), x + 52, top + 34, 14, 0xff739198);
                continue;
            }
            var info = scene.Characters[i];
            pen.Typeface = font;
            pen.TextSize = 17;
            float nameSize = 17 * Min(1, 165 / Max(1, pen.MeasureText(info.Name)));
            Text(info.Name, x + 51, top + 24, nameSize, active ? Gold : Ivory);
            Text(info.Class.ToLocalizedString() + "   /   " + (info.Gender == MirGender.Male ?
                L("男", "Male") : L("女", "Female")), x + 51, top + 44, 13, Muted);
            Text($"Lv. {info.Level}", x + 252, top + 34, 14, active ? Gold : Ice, true);
        }
        if (selected >= 0)
            Text(L("上次登录   ", "Last seen   ") + scene.LastAccessLabel.Text, center, y + 356, 13, Muted, true);
        else Text(scene.Characters.Count == 0 && Program.Local && !Program.QuickPlay
            ? L("请点击下方「创建角色」开始游戏", "Click Create below to make your first character.")
            : L("请先创建或选择角色", "Create or select a character"), center, y + 356, 13, Muted, true);
        bool empty = scene.Characters.Count == 0;
        Button(scene.StartGameButton, L("进入游戏", "Enter world"), x, y + 376, 300, true, 44, selected >= 0);
        Button(scene.NewCharacterButton, L("创建角色", "Create"), x, y + 436, 96, empty,
            available: scene.Characters.Count < scene.CharacterButtons.Length);
        Button(scene.DeleteCharacterButton, L("删除角色", "Delete"), x + 102, y + 436, 96, available: selected >= 0);
        Button(scene.ExitGame, L("退出", "Quit"), x + 204, y + 436, 96);
    }
}
