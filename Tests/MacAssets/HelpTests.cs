// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using Client;
using Client.MirControls;
using Client.MirGraphics;
using Client.MirScenes.Dialogs;
using Client.Platform.Graphics;
using Client.Platform.Input;
using SkiaSharp;

internal static class HelpTests
{
    internal static void Run(Action<bool,string> check)
    {
        string language = Settings.Language;
        var alternate = CMain.InputKeys.Keylist.Single(k => k.function == KeybindOptions.Inventory2);
        var saved = alternate.Key;
        try
        {
            Settings.Language = "Chinese";
            using var help = new HelpDialog { Visible = false };
            void Draw(string name = null)
            {
                DXManager.Device.Clear(ClearFlags.Target, Color.Transparent,0,0);
                help.Draw();
                if (name == null || Environment.GetEnvironmentVariable("CRYSTAL_TEST_FRAMES") is not { Length: >0 } root) return;
                Directory.CreateDirectory(root);
                using var image = DXManager.FrameBuffer.Encode(SKEncodedImageFormat.Png,100);
                using var output = File.Create(Path.Combine(root,"help-"+name+".png"));
                image.SaveTo(output);
            }
            void Click(MirControl control)
            {
                var r = control.DisplayRectangle;
                CMain.MPoint = new Point(r.X+r.Width/2,r.Y+r.Height/2);
                var e = new MouseEventArgs(MouseButtons.Left,1,CMain.MPoint.X,CMain.MPoint.Y,0);
                help.OnMouseMove(e);
                if (MirControl.MouseControl != control || !help.DisplayRectangle.Contains(r))
                    throw new InvalidOperationException($"Missing help button at {r} inside {help.DisplayRectangle}");
                control.OnMouseClick(e);
            }
            help.DisplayPage(GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.Purchasing));
            Draw("buy");
            check(help.Visible && help.CurrentPage.ImageID == 10 && help.PageLabel.Text == "14 / 45", "Merchant help target");
            Click(help.NextButton);
            Draw();
            check(help.CurrentPage.ImageID == 11, "Advance to selling");
            Click(help.PreviousButton);
            Draw();
            check(help.CurrentPage.ImageID == 10, "Return to purchasing");
            Click(help.Controls.OfType<MirButton>().Single(b => b.Size.Height == 50));
            Draw();
            check(help.CurrentPage.ImageID == HelpArt.Guide(10).Related, "Related guide");
            Click(help.Controls.OfType<MirButton>().First(b => b.Location == new Point(16,64)));
            Draw("keys");
            check(help.CurrentPageNumber == 0, "Chapter index");
            Click(help.PreviousButton);
            Draw();
            check(help.CurrentPageNumber == 44, "Previous wraps");
            Click(help.NextButton);
            Draw();
            check(help.CurrentPageNumber == 0, "Next wraps");
            alternate.Key = Keys.J;
            check(HelpArt.Binding(KeybindOptions.Inventory).Contains('J'), "Help follows alternative key changes");
            for (int page=0;page<45;page++)
            {
                help.DisplayPage(page);
                Draw(page == 1 ? "combat" : null);
                if (page < 3) continue;
                var guide = HelpArt.Guide(page-3);
                var labels = help.Controls.OfType<MirLabel>().Where(l => l.Visible).Select(l => l.Text).ToArray();
                check(guide.Related is >= 0 and < 42 && guide.Related != page-3 &&
                      labels.Contains(guide.First) && labels.Contains(guide.Second), $"Guide text and link at {page}");
            }
            Click(help.CloseButton);
            check(!help.Visible, "Close help");
            help.Toggle();
            check(help.Visible && help.CurrentPageNumber == 44, "Toggle help preserves the current page");
        }
        finally
        {
            Settings.Language = language;
            alternate.Key = saved;
        }
    }
}
