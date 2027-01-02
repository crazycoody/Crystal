// SPDX-License-Identifier: GPL-3.0-only
using Client;
using Client.MirControls;
using Client.MirObjects;
using Client.MirScenes;
using Client.Platform.Input;

internal static class GuildScrollTests
{
    static void Drag(MirControl bar, int y)
    {
        var saved = CMain.MPoint;
        var mouse = new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0);
        CMain.MPoint = bar.Location;
        bar.OnMouseDown(mouse);
        CMain.MPoint = new(bar.Location.X, y);
        bar.OnMouseMove(mouse);
        bar.OnMouseUp(mouse);
        CMain.MPoint = saved;
    }

    internal static void Run(Action<bool, string> check)
    {
        GameScene.User = new UserObject(560) { Name = "初行者0" };
        using var scene = new GameScene();
        MirScene.ActiveScene = scene;
        var guild = scene.GuildDialog;
        guild.Visible = true;
        foreach (int lines in new[] { 25, 0, 1, 24, 26, 200 })
        {
            guild.NoticeChange(Enumerable.Range(0, lines).Select(i => $"公告 {i}").ToList());
            int max = Math.Max(0, lines - 25);
            void Expect(int start) => check(guild.NoticeScrollIndex == start &&
                guild.NoticePositionBar.Location.Y is >= 16 and <= 298 &&
                (start != 0 || guild.NoticePositionBar.Location.Y == 16) &&
                (max == 0 || start != max || guild.NoticePositionBar.Location.Y == 298),
                $"Notice with {lines} lines expected index {start}, got {guild.NoticeScrollIndex} at {guild.NoticePositionBar.Location}.");
            Expect(0);
            guild.NoticeDownButton.InvokeMouseClick(EventArgs.Empty);
            Expect(Math.Min(1, max));
            guild.NoticePage.OnMouseWheel(new(MouseButtons.None, 0, 0, 0, -240));
            Expect(Math.Min(3, max));
            Drag(guild.NoticePositionBar, 310);
            Expect(max);
            guild.NoticePage.OnKeyDown(new(Keys.PageUp));
            Expect(Math.Max(0, max - 25));
            guild.NoticePage.OnKeyDown(new(Keys.Home));
            Expect(0);
            guild.NoticePage.OnKeyDown(new(Keys.PageDown));
            Expect(Math.Min(25, max));
            guild.NoticePage.OnKeyDown(new(Keys.End));
            Expect(max);
        }
        guild.NoticeChange(["替换公告"]);
        check(guild.NoticeScrollIndex == 0 && guild.NoticePositionBar.Location.Y == 16,
            "A shorter notice retained the previous scrollbar position.");

        guild.StoragePage.Visible = true;
        void CheckRows(int start)
        {
            var shown = guild.StorageGrid.Where(c => c.Visible).Select(c => c.ItemSlot);
            check(shown.SequenceEqual(Enumerable.Range(start * 8, 64)) &&
                guild.StorageGrid[start * 8].Location.Y == 20,
                $"Guild storage should show rows {start} to {start + 7}, got {guild.StorageIndex}.");
        }
        CheckRows(0);
        for (int i = 1; i <= 6; i++)
        {
            guild.StorageDownButton.InvokeMouseClick(EventArgs.Empty);
            CheckRows(i);
            int y = guild.StoragePositionBar.Location.Y;
            Drag(guild.StoragePositionBar, y);
            CheckRows(i);
        }
        guild.StorageDownButton.InvokeMouseClick(EventArgs.Empty);
        CheckRows(6);
        guild.StoragePage.OnMouseWheel(new(MouseButtons.None, 0, 0, 0, 360));
        CheckRows(3);
        Drag(guild.StoragePositionBar, 0);
        CheckRows(0);
        guild.StorageUpButton.InvokeMouseClick(EventArgs.Empty);
        CheckRows(0);
        Drag(guild.StoragePositionBar, 320);
        CheckRows(6);
    }
}
