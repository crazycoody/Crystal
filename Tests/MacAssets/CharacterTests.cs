// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using Client;
using Client.MirControls;
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using Client.Platform.Graphics;
using Client.Platform.Input;
using SkiaSharp;

internal static class CharacterTests
{
    internal static void Run(Action<bool,string> check)
    {
        Settings.ScreenWidth = 1024;
        Settings.ScreenHeight = 768;
        var me = GameScene.User = new UserObject
        {
            Name = "Aster", Level = 25, HP = 210, MP = 45, Experience = 10, MaxExperience = 100,
            Stats = new Stats { [Stat.HP] = 280, [Stat.MP] = 65, [Stat.MinDC] = 7, [Stat.MaxDC] = 28 }
        };
        me.Equipment[(int)EquipmentSlot.Weapon] = new UserItem(new ItemInfo { Image = 112, Name = "Sword" });
        using var d = new CharacterDialog(MirGridType.Equipment, me);
        d.Show();
        void Click(MirButton b)
        {
            var r = b.DisplayRectangle;
            var point = new Point(r.X+r.Width/2,r.Y+r.Height/2);
            if (!b.IsMouseOver(point) || !b.Enabled) throw new InvalidOperationException("Button has no active hit area");
            b.OnMouseClick(new MouseEventArgs(MouseButtons.Left,1,point.X,point.Y,0));
        }
        void Draw(string page)
        {
            DXManager.Device.Clear(ClearFlags.Target, Color.Transparent,0,0);
            d.Draw();
            Capture(page);
        }
        void Capture(string page)
        {
            if (Environment.GetEnvironmentVariable("CRYSTAL_TEST_FRAMES") is not {Length:>0} root) return;
            Directory.CreateDirectory(root);
            using var image = DXManager.FrameBuffer.Encode(SKEncodedImageFormat.Png,100);
            using var output = File.Create(Path.Combine(root,page+".png"));
            image.SaveTo(output);
        }
        Draw("equipment");
        check(d.Visible && d.CharacterPage.Visible && d.Grid.Length == 14 &&
              d.Grid[0].Item == me.Equipment[0] && d.Grid.All(c => c.IsMouseOver(c.DisplayLocation)),
              "Equipment slots and backing data");
        check(d.DisplayRectangle.Top >= 160 && d.DisplayRectangle.Bottom < 650 && d.DisplayRectangle.Right < 376,
              "Avoid HUD, chat and skill bar");
        Click(d.StatusButton);
        Draw("attributes");
        check(d.StatusPage.Visible && !d.CharacterPage.Visible && d.HealthLabel.Text == "210/280" &&
              d.DCLabel.Text == "7-28", "Combat stats");
        me.HP = 80;
        d.Draw();
        check(d.HealthLabel.Text == "80/280","Live HP changes");
        Click(d.StateButton);
        Draw("state");
        check(d.StatePage.Visible && !d.StatusPage.Visible && d.ExpPLabel.Text == $"{0.1:0.##%}", "State page");
        Click(d.SkillButton);
        d.Draw();
        check(d.SkillPage.Visible && !d.StatePage.Visible && d.Magics.All(b => !b.Visible), "No invented skills");
        foreach (var (profession,spell) in new[]
        {
            (MirClass.Warrior,Spell.HalfMoon), (MirClass.Wizard,Spell.FireBall), (MirClass.Taoist,Spell.Healing),
            (MirClass.Assassin,Spell.DoubleSlash), (MirClass.Archer,Spell.StraightShot)
        })
        {
            me.Class = profession;
            me.Magics.Clear();
            var learned = new ClientMagic { Spell = spell, Name = spell.ToString(), Key = 1, Level = 1, Need2 = 100 };
            me.Magics.Add(learned);
            d.Draw();
            var row = d.Magics[0];
            check(row.Magic == learned && row.SkillButton.IsMouseOver(row.SkillButton.DisplayLocation) &&
                  row.KeyLabel.Text == "F1" && row.ExpLabel.Text == "0/100", $"{profession} skill binding");
        }
        for (int i=1;i<8;i++)
            me.Magics.Add(new ClientMagic { Spell = Spell.Focus, Name = "Skill "+i, Key = (byte)(i+1) });
        Draw("skills");
        Click(d.NextButton);
        d.Draw();
        check(d.StartIndex == 7 && d.Magics[0].Magic == me.Magics[7] && !d.Magics[1].Visible, "Next skill page");
        Click(d.BackButton);
        d.Draw();
        check(d.StartIndex == 0 && d.Magics[0].Magic == me.Magics[0], "Previous skill page");
        using var panel = new AssignKeyPanel(me.Magics[0],1,new string[16]) { Actor = me };
        CharacterArt.Assignment(panel);
        panel.Draw();
        Click(panel.FKeys[11]);
        d.Draw();
        panel.Draw();
        Capture("assignment");
        check(panel.Key == 12 && panel.SaveButton.IsMouseOver(panel.SaveButton.DisplayLocation), "Select second skill bar");
        Click(panel.NoneButton);
        check(panel.Key == 0 && panel.Magic.Key == 1, "Unbind is pending until save");
        panel.OnKeyDown(new KeyEventArgs(Keys.Escape));
        check(panel.IsDisposed && me.Magics[0].Key == 1, "Escape cancels pending change");
        Click(d.CharacterButton);
        check(d.CharacterPage.Visible && !d.SkillPage.Visible, "Return to equipment");
        Click(d.CloseButton);
        check(!d.Visible,"Character close");
    }
}
