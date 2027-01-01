// SPDX-License-Identifier: GPL-3.0-only
using System.Drawing;
using Client;
using Client.MirControls;
using Client.MirGraphics;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using Client.Platform.Graphics;
using Client.Platform.Input;
using SkiaSharp;

internal static class NpcTests
{
    internal static void Run(Action<bool,string> check)
    {
        using var npc = new NPCDialog { Visible = false };
        void Page(string name, params string[] lines)
        {
            GameScene.NPCTime = 0;
            npc.NewText(lines.ToList());
            npc.Show();
            npc.NameLabel.Text = name;
            DXManager.Device.Clear(ClearFlags.Target, Color.Transparent,0,0);
            npc.Draw();
            if (Environment.GetEnvironmentVariable("CRYSTAL_TEST_FRAMES") is not { Length: >0 } root) return;
            Directory.CreateDirectory(root);
            using var image = DXManager.FrameBuffer.Encode(SKEncodedImageFormat.Png,100);
            using var output = File.Create(Path.Combine(root,name+".png"));
            image.SaveTo(output);
        }
        void Click(MirControl control)
        {
            var r = control.DisplayRectangle;
            CMain.MPoint = new Point(r.X+r.Width/2,r.Y+r.Height/2);
            var e = new MouseEventArgs(MouseButtons.Left,1,CMain.MPoint.X,CMain.MPoint.Y,0);
            npc.OnMouseMove(e);
            if (MirControl.MouseControl != control || !npc.DisplayRectangle.Contains(r))
                throw new InvalidOperationException($"Missing hit area for {control} at {r} inside {npc.DisplayRectangle}");
            control.OnMouseClick(e);
        }
        Page("Merchant","Welcome, traveller.","Available: {Candle/CORAL}", " ", "<View/@BuySell> Store.", " ", "<Close/@exit>");
        check(npc.Size == new Size(610,198) && npc.DisplayRectangle.Bottom == 212, "NPC layout above shop");
        check(npc.TextLabel[1].Text == "Available: Candle" && npc.TextLabel[3].Text == "View Store.", "Inline script text");
        Click(npc.TextButtons.Single(b => NPCDialog.ActionFor(b) == "@BuySell"));
        check(GameScene.NPCTime == CMain.Time+5000,"Call NPC via the inline button");
        Click(npc.TextButtons.Single(b => NPCDialog.ActionFor(b) == "@exit"));
        check(!npc.Visible,"Lowercase exit closes without waiting on the network");
        Page("Transport","Choose a service.","I will use the <Service/@tele> now.", "Maybe next <Time/@exit>");
        Click(npc.TextButtons.Single(b => NPCDialog.ActionFor(b) == "@tele"));
        check(GameScene.NPCTime > CMain.Time, "Mid-line transport link");
        Page("Destinations","Choose your destination."," ","<<BorderVillage/@Border>>", "<<BichonWall/@BichonWall>>",
            "<<SerpentValley/@Serpent>>", "<<MudWall/@MudWall>>", "<<TaoistSchool/@TaoVillage>>", "<<CastleGi/@CastleGi>>");
        check(npc.BigButtons.Count == 6 && npc.BigButtons.All(b => b.Visible) &&
              NPCDialog.ActionFor(npc.BigButtons[2]) == "@Serpent", "Six destinations in server order");
        Click(npc.BigButtons[2]);
        check(GameScene.NPCTime > CMain.Time, "Large destination click");
        Page("Return","<Back/@Main>   <Buy Back/@BuyBack>");
        check(npc.BigButtonDialog.Controls.Count == 0 && npc.BigButtons.Count == 0 &&
              !npc.TextButtons[0].DisplayRectangle.IntersectsWith(npc.TextButtons[1].DisplayRectangle),
            "Replace script page without stale destinations");
        var many = Enumerable.Range(0,130).Select(i => $"<Option {i}/@Test{i}>").ToArray();
        Page("Scroll",many);
        int initial = npc.Controls.Count;
        Click(npc.DownButton);
        check(npc.TextButtons[0].Text == "Option 1","Scroll down one row");
        npc.OnMouseWheel(new MouseEventArgs(MouseButtons.None,0,0,0,-120*140));
        check(npc.TextButtons[^1].Text == "Option 129" && !npc.DownButton.Enabled && initial == npc.Controls.Count,
            "Long page clamps at last row and releases old controls");
        Click(npc.CloseButton);
        check(!npc.Visible,"Close trader");
        var previous = (Client.Program.Database, Client.Program.Local, Settings.Language);
        try
        {
            Client.Program.Database = Path.Combine(previous.Database,"Jev");
            Client.Program.Local = true;
            Settings.Language = "Chinese";
            Page("Merchant  ·  Ruben","Hello traveller, How may I help you?",
                "I see you're holding: {No Torch/CORAL}", "I see you're holding: {No Amulet/CORAL}",
                "<View/@BuySell> Store.", " ", "<Close/@exit>");
            check(npc.TextLabel[0].Text.Contains("旅人") && npc.TextButtons.Single(b => b.Text == "查看商店") is { } view &&
                  NPCDialog.ActionFor(view) == "@BuySell","Local merchant keeps the original script action");
            Page("Teleport  ·  Gilbert","Which place would you like to go?", "My service fee is 2000 gold.",
                "<<BichonWall/@BichonWall>>", "<<SerpentValley/@Serpent>>", "<<MudWall/@MudWall>>",
                "<<TaoistSchool/@TaoVillage>>", "<<CastleGi-Ryoong/@CastleGi>>", "<<WoomyonCamp/@Camp>>");
            check(npc.TextLabel[1].Text == "每次传送收取 2000 金币。" &&
                  NPCDialog.ActionFor(npc.BigButtons[1]) == "@Serpent","Local travel quote and routing");
            foreach (string other in new[] {"My service fee is 2500 gold.", "I see you're holding: {Ring/CORAL}",
                                          "<<SerpentValley/@Different>>"})
                check(NpcArt.Display(other) == other,"Preserve modified Jev scripts");
            const string route = "<<BorderVillage/@Border>>";
            Client.Program.Local = false;
            check(NpcArt.Display(route) == route,"Remote scripts unchanged");
            Client.Program.Local = true;
            Settings.Language = "English";
            check(NpcArt.Display(route) == route,"English unchanged");
            Settings.Language = "Chinese";
            Client.Program.Database = Path.Combine(previous.Database,"Other");
            check(NpcArt.Display(route) == route,"Other databases unchanged");
        }
        finally
        {
            (Client.Program.Database,Client.Program.Local,Settings.Language) = previous;
        }
        GameScene.NPCTime = 0;
        MirControl.MouseControl = null;
    }
}
