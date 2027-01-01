// SPDX-License-Identifier: MIT
using System.Drawing;
using System.IO.Compression;
using Client;
using Client.MirControls;
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirScenes;
using Client.Platform.Input;
using SkiaSharp;

internal static class BigMapTests
{
    // Write only the frames used by this dialog, before Libraries initializes.
    // The distinct solid colours identify which file was rendered.
    internal static void WriteLibraries()
    {
        Directory.CreateDirectory("Data");
        Frame("Title", 820, 760, 500, 51);
        Frame("Prguse2", 1340, 24, 24, 82);
        Frame("MMap", 1, 160, 100, 132);
        Frame("MapLinkIcon", 3, 8, 8, 194);
    }

    private static void Frame(string name, int index, short width, short height, byte red)
    {
        using var writer = new BinaryWriter(File.Create(Path.Combine("Data", name + ".Lib")));
        writer.Write(2);
        writer.Write(index + 1);
        writer.Write(new byte[4 * index]);
        writer.Write(8 + 4 * (index + 1));
        writer.Write(width);
        writer.Write(height);
        writer.Write(new byte[9]); // offsets, shadow and flags
        using var plane = new MemoryStream();
        var pixels = new byte[width * height * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i + 2] = red;
            pixels[i + 3] = 255;
        }
        using (var gzip = new GZipStream(plane, CompressionLevel.Fastest, true)) gzip.Write(pixels);
        writer.Write((int)plane.Length);
        writer.Write(plane.ToArray());
    }

    internal static void Run(Action<bool, string> check, Func<TextBox, bool> enter)
    {
        var previous = (Client.Program.Database, Client.Program.Local);
        try
        {
            Client.Program.Local = true;
            Client.Program.Database = Path.GetFullPath("Jev");
            GameScene.User = new UserObject(123) { Name = "Scout", CurrentLocation = new Point(1, 1) };
            using var scene = new GameScene();
            MirScene.ActiveScene = scene;
            var map = scene.MapControl = new MapControl
            {
                Parent = scene, Index = 42, BigMap = 1, Width = 8, Height = 5, M2CellInfo = new CellInfo[8, 5]
            };
            for (int x = 0; x < map.Width; x++)
            for (int y = 0; y < map.Height; y++) map.M2CellInfo[x, y] = new CellInfo();
            map.PathFinder = new PathFinder(map);
            PointerTests.CheckMap(map, check);

            var info = new ClientMapInfo { Title = "BichonProvince", Width = 8, Height = 5, BigMap = 1 };
            for (int i = 0; i < 24; i++)
                info.NPCs.Add(new ClientNPCInfo
                {
                    ObjectID = (uint)(i + 1), Icon = 3, Location = new Point(5, 3),
                    Name = i switch { 0 => "Merchant_Ruben", 23 => "Assistant_Jane", _ => $"Visitor_{i}" }
                });
            scene.ProcessPacket(new ServerPackets.NewMapInfo { MapIndex = map.Index, Info = info });
            var dialog = scene.BigMapDialog;
            dialog.Show();
            var walk = dialog.WalkToButton;
            check(walk.Visible && !walk.Enabled, "Walk requires an NPC selection.");
            check(dialog.DrawImage && dialog.AutoSize && dialog.Library.HasImages &&
                  dialog.Size == new Size(760, 500) && dialog.SearchButton.Size == new Size(24, 24),
                "Use the library-backed map and search controls.");
            check(dialog.SearchTextBox.Enabled && dialog.CurrentRecord.NPCButtons[0].NameLabel.Text.Contains("鲁本"),
                "The library-backed map accepts localised names immediately.");
            dialog.SearchTextBox.Text = "鲁本";
            dialog.SearchButton.InvokeMouseClick(EventArgs.Empty);
            check(dialog.SelectedNPC?.Info.Name == "Merchant_Ruben", "Localised button search preserves the packet name.");
            dialog.SearchTextBox.Text = "简";
            check(enter(dialog.SearchTextBox.TextBox) && dialog.SelectedNPC?.Info.Name == "Assistant_Jane" &&
                  dialog.SelectedNPC.Visible && dialog.SelectedNPC.NameLabel.Visible &&
                  !dialog.CurrentRecord.NPCButtons[0].Visible, "Enter reveals a matching NPC on the last page.");

            DXManager.FrameBuffer.Erase(SKColors.Transparent);
            dialog.Draw();
            byte Red(MirControl c) => DXManager.FrameBuffer.GetPixel(c.DisplayLocation.X + 1, c.DisplayLocation.Y + 1).Red;
            check(Red(dialog) == 51 && Red(dialog.ViewPort) == 132 && Red(dialog.ViewPort.SelectedNPCIcon) == 194,
                $"Search preserves the supplied dialog, map and marker textures. Got {Red(dialog)}, {Red(dialog.ViewPort)}, {Red(dialog.ViewPort.SelectedNPCIcon)} at {dialog.Location}, {dialog.ViewPort.DisplayLocation}, {dialog.ViewPort.SelectedNPCIcon.DisplayLocation}");
            dialog.SearchTextBox.Text = "Merchant_Ruben";
            dialog.SearchButton.InvokeMouseClick(EventArgs.Empty);
            check(dialog.SelectedNPC?.Info.Name == "Merchant_Ruben" && dialog.SelectedNPC.Visible,
                "Searching the original name scrolls back to the first page.");
            dialog.SearchTextBox.Text = "6，2";
            check(enter(dialog.SearchTextBox.TextBox) && map.AutoPath && map.CurrentPath[^1].Location == new Point(6, 2),
                "Full-width coordinate input routes on the library-backed map.");
            map.AutoPath = false;
            map.Index++;
            dialog.Draw();
            check(!walk.Enabled, "A different map cannot use the previous NPC selection.");
            map.Index--;
            dialog.Draw();
            var bounds = walk.DisplayRectangle;
            check(walk.Visible && walk.Enabled && !dialog.TeleportToButton.Enabled &&
                  dialog.DisplayRectangle.Contains(bounds) && !dialog.Controls.Any(c =>
                      c != walk && c.Visible && c.DisplayRectangle.IntersectsWith(bounds)),
                "Walk is independent of paid teleport and does not cover the map controls.");
            void ClickWalk()
            {
                int x = bounds.X + bounds.Width / 2, y = bounds.Y + bounds.Height / 2;
                CMain.MPoint = new Point(x, y);
                var input = new MouseEventArgs(MouseButtons.Left, 1, x, y, 0);
                dialog.OnMouseMove(input);
                check(MirControl.MouseControl == walk, "The walk button receives the pointer.");
                walk.OnMouseClick(input);
            }
            void BlockNeighbours(bool block)
            {
                for (int x = 4; x <= 6; x++)
                for (int y = 2; y <= 4; y++)
                    map.M2CellInfo[x, y].BackImage = block ? 0x20000000 : 0;
            }
            BlockNeighbours(true);
            ClickWalk();
            var error = scene.Controls.OfType<MirMessageBox>().Single();
            check(error.Label.Text == GameLanguage.ClientTextMap.GetLocalization(ClientTextKeys.CouldNotFindPath) &&
                  dialog.Visible && !map.AutoPath, "An unreachable NPC reports the failure and keeps the map open.");
            error.OKButton.InvokeMouseClick(EventArgs.Empty);
            BlockNeighbours(false);
            ClickWalk();
            var target = info.NPCs[0].Location;
            var end = map.CurrentPath[^1].Location;
            check(map.AutoPath && !dialog.Visible &&
                  Math.Max(Math.Abs(target.X - end.X), Math.Abs(target.Y - end.Y)) == 1,
                "Walking closes the map and stops next to the NPC without teleporting.");
        }
        finally
        {
            GameScene.MapInfoList.Remove(42);
            (Client.Program.Database, Client.Program.Local) = previous;
        }
    }
}
