using Client.MirControls;
using Client.MirGraphics;
using Client.MirScenes;

namespace Client;

// Both character pickers use the same native tools and shortcut handlers.
internal static class EntryToolbar
{
    internal static (MirControl Assets, MirControl Display) Attach(MirControl owner)
    {
        var assets = new MirControl { Parent = owner };
        var display = new MirControl { Parent = owner };
        bool Available()
        {
            if (owner.IsDisposed || !owner.Visible || !assets.Enabled || !display.Enabled) return false;
            var scene = owner as MirScene ?? owner.Parent as MirScene;
            return scene != null && !scene.Controls.Any(c => c.Visible && c.Modal);
        }

        display.Click += async (_, _) =>
        {
            if (Available() && Program.Form != null) await Program.Form.ShowDisplaySettings(display);
        };
        assets.Click += async (_, _) =>
        {
            if (!Available() || Program.Form == null) return;
            assets.Enabled = false;
            try
            {
                await new AssetWindow { WindowStartupLocation = Avalonia.Controls.WindowStartupLocation.CenterOwner }
                    .ShowDialog(Program.Form.Window);
            }
            catch (Exception ex)
            {
                CMain.SaveError(ex.ToString());
            }
            finally
            {
                if (!assets.IsDisposed) assets.Enabled = true;
            }
        };
        owner.KeyDown += (_, e) =>
        {
            if (e.Handled || e.KeyCode is not (Keys.F6 or Keys.F7) || !Available()) return;
            e.Handled = true;
            (e.KeyCode == Keys.F6 ? assets : display).InvokeMouseClick(EventArgs.Empty);
        };
        return (assets, display);
    }
}

// One local account per profession keeps the existing four-character limit intact.
internal sealed class LocalRoster : MirControl
{
    internal readonly MirControl[] Choices = new MirControl[5];
    internal readonly MirControl Confirm, Quit, Assets, Display;
    private readonly MirAnimatedControl preview;
    private MirClass selected;
    internal MirClass Selected
    {
        get => selected;
        private set
        {
            selected = value;
            if (preview == null) return;
            preview.OffSet = 0;
            preview.Index = SelectScene.FirstCharacterFrame(value, MirGender.Male);
        }
    }

    internal LocalRoster(Action<MirClass> enter, MirClass selected = MirClass.Warrior)
    {
        Size = new Size(Settings.ScreenWidth, Settings.ScreenHeight);
        if (!Program.TestArtwork)
        {
            _ = new MirImageControl { Library = Libraries.Prguse, Index = 65, Parent = this, NotControl = true };
            preview = SelectScene.CreateCharacterDisplay(this);
            preview.NotControl = true;
            preview.Visible = true;
        }
        Selected = selected;
        for (int i = 0; i < Choices.Length; i++)
        {
            var job = (MirClass)i;
            Choices[i] = new MirControl { Parent = this };
            Choices[i].Click += (_,_) => Selected = job;
        }
        Confirm = new MirControl { Parent = this };
        Quit = new MirControl { Parent = this };
        (Assets, Display) = EntryToolbar.Attach(this);
        Quit.Click += (_,_) => Program.Form.Close();
        Confirm.Click += (_,_) =>
        {
            if (!Enabled) return;
            Enabled = Visible = false;
            enter(Selected);
        };
        KeyDown += (_,e) =>
        {
            if (e.Handled || !Visible || !Assets.Enabled || !Display.Enabled) return;
            switch (e.KeyCode)
            {
                case >= Keys.D1 and <= Keys.D5: Selected = (MirClass)(e.KeyCode - Keys.D1); break;
                case Keys.Up: Selected = (MirClass)(((int)Selected + Choices.Length - 1) % Choices.Length); break;
                case Keys.Down: Selected = (MirClass)(((int)Selected + 1) % Choices.Length); break;
                case Keys.Enter: Confirm.InvokeMouseClick(EventArgs.Empty); break;
                default: return;
            }
            e.Handled = true;
        };
    }
}
