// SPDX-License-Identifier: GPL-3.0-only
using Client;
using Client.MirControls;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using Client.Platform.Drawing;
using Client.Platform.Input;
using SkiaSharp;

static class EntryTests
{
    internal static void Run(string preview)
    {
        string previous = Environment.CurrentDirectory;
        var temporary = Directory.CreateTempSubdirectory("CrystalDrawing-");
        try
        {
            Environment.CurrentDirectory = temporary.FullName;
            Settings.Language = "Chinese";
            GameLanguage.LoadClientLanguage(Path.Combine(AppContext.BaseDirectory, "Localization", "Chinese.json"), updateFile: false);
            using var frame = new SKBitmap(Settings.ScreenWidth, Settings.ScreenHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
            void Render(MirScene scene, string name)
            {
                EntryArt.Draw(frame, scene);
                Check(frame.GetPixel(100, 100).Alpha == 255, "Opaque background");
                if (preview == null) return;
                Directory.CreateDirectory(preview);
                using var file = File.Create(Path.Combine(preview, name + ".png"));
                frame.Encode(file, SKEncodedImageFormat.Png, 100);
            }

            var saved = LocalProfile.Parse("PROFILE Archer Rowan 9 78000 1 315 82 4");
            Check(saved is { Job: MirClass.Archer, Name: "Rowan", Level: 9, Gold: 78000,
                Map: "1", X: 315, Y: 82, SkillKey: 4 }, "Read server roster without resetting a saved skill");
            foreach (string malformed in new[] { "PROFILE", "PROFILE Mage Aster 7 400 1 21 22 1",
                "PROFILE Warrior Aster 26 400 1 -1 22 1", "PROFILE Archer Rowan 9 78000 1 315 82 17" })
            {
                try { LocalProfile.Parse(malformed); throw new Exception("Invalid profile accepted"); }
                catch (InvalidDataException) { }
            }

            var login = (LoginScene)MirScene.ActiveScene;
            frame.Erase(SKColors.Transparent);
            EntryArt.Draw(frame, login);
            Check(frame.GetPixel(100, 100).Alpha == 0, "Normal login does not paint a substitute landscape");
            Client.Program.TestArtwork = true;
            Render(login, "connecting");
            MirClass? confirmed = null;
            using (var roster = new LocalRoster(job => confirmed = job) { Parent = login })
            {
                Render(login, "roster");
                foreach (var job in Enum.GetValues<MirClass>())
                {
                    var choice = roster.Choices[(int)job];
                    Hit(choice);
                    choice.InvokeMouseClick(EventArgs.Empty);
                    Check(roster.Selected == job && confirmed == null, "Preview before entering");
                    Render(login, "roster-" + job);
                }
                Hit(roster.Quit);
                Hit(roster.Confirm);
                roster.OnKeyDown(new KeyEventArgs(Keys.Down));
                Check(roster.Selected == MirClass.Warrior, "Wrap to first class");
                roster.OnKeyDown(new KeyEventArgs(Keys.Up));
                Check(roster.Selected == MirClass.Archer, "Wrap to last class");
                roster.OnKeyDown(new KeyEventArgs(Keys.D2));
                roster.OnKeyDown(new KeyEventArgs(Keys.Enter));
                Check(confirmed == MirClass.Wizard && !roster.Visible && !roster.Enabled, "Confirm chosen class once");
            }
            var bg = login.Controls.OfType<MirAnimatedControl>().Single();
            var panel = bg.Controls.OfType<LoginScene.LoginDialog>().Single();
            panel.Show();
            Render(login, "login");
            panel.PasswordTextBox.Text = "Mirror2027";
            panel.AccountIDTextBox.Text = "crystal01";
            Check(panel.OKButton.Enabled, "Password-first account entry");
            Client.Program.Local = true;
            panel.OKButton.Enabled = false;
            EntryArt.Draw(frame, login);
            Check(panel.PasswordTextBox.Visible && panel.AccountIDTextBox.Visible, "Local accounts use normal login");
            Client.Program.QuickPlay = true;
            EntryArt.Draw(frame, login);
            Check(!panel.PasswordTextBox.Visible && !panel.AccountIDTextBox.Visible, "Local automatic login privacy");
            panel.OKButton.Enabled = true;
            EntryArt.Draw(frame, login);
            Check(panel.AccountIDTextBox.Visible && panel.PasswordTextBox.Visible, "Retry after a failed login");
            Client.Program.QuickPlay = Client.Program.Local = false;
            Hit(panel.OKButton);
            Hit(panel.ViewKeyButton);
            panel.ViewKeyButton.InvokeMouseClick(EventArgs.Empty);
            Render(login, "keyboard");
            bg.Controls.OfType<LoginScene.InputKeyDialog>().Single().KeyEscButton.InvokeMouseClick(EventArgs.Empty);
            panel.AccountButton.InvokeMouseClick(EventArgs.Empty);
            Render(login, "register");
            var register = bg.Controls.OfType<LoginScene.NewAccountDialog>().Single();
            Hit(register.CancelButton);
            register.CancelButton.InvokeMouseClick(EventArgs.Empty);
            panel.PassButton.InvokeMouseClick(EventArgs.Empty);
            Render(login, "password");
            Hit(bg.Controls.OfType<LoginScene.ChangePasswordDialog>().Single().CancelButton);

            using var select = new SelectScene([
                new SelectInfo { Name = "Aster", Class = MirClass.Warrior, Level = 12, LastAccess = new DateTime(2026, 5, 1) },
                new SelectInfo { Name = "晓月", Class = MirClass.Archer, Gender = MirGender.Female, Level = 45 }
            ]);
            Render(select, "select");
            Hit(select.StartGameButton);
            Hit(select.CharacterButtons[1]);
            select.CharacterButtons[1].InvokeMouseClick(EventArgs.Empty);
            Check(select.CharacterButtons[1].Selected, "Character selection");
            select.NewCharacterButton.InvokeMouseClick(EventArgs.Empty);
            Render(select, "create");
            var create = select.Controls.OfType<NewCharacterDialog>().Single();
            Hit(create.ArcherButton);
            create.ArcherButton.InvokeMouseClick(EventArgs.Empty);
            Check(create.Class == MirClass.Archer, "Class selection");
        }
        finally
        {
            Client.Program.TestArtwork = false;
            Environment.CurrentDirectory = previous;
            temporary.Delete(true);
        }
    }

    private static void Hit(MirControl button)
    {
        var rect = button.DisplayRectangle;
        CMain.MPoint = new System.Drawing.Point(rect.Left + rect.Width / 2, rect.Top + rect.Height / 2);
        Check(rect.Width > 0 && rect.Height > 0 && button.IsMouseOver(CMain.MPoint), "Hit test");
        var root = button;
        while (root.Parent != null) root = root.Parent;
        root.OnMouseMove(new MouseEventArgs(MouseButtons.None, 0, CMain.MPoint.X, CMain.MPoint.Y, 0));
        Check(MirControl.MouseControl == button,
            $"Expected {button.GetType().Name} at {rect}, hit {MirControl.MouseControl?.GetType().Name}.");
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
