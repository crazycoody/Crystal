// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirGraphics;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using static Client.Platform.Graphics.DialogArt;
using static System.Math;

namespace Client.Platform.Graphics;

internal static class BigMapArt
{
    internal static MirButton CreateWalkButton(BigMapDialog dialog)
    {
        bool chinese = Settings.Language == "Chinese";
        var walk = new MirButton
        {
            Parent = dialog,
            Enabled = false,
            Hint = chinese ? "步行到本地图选中的人物附近" : "Walk near the selected NPC on this map"
        };
        string text = chinese ? "步行前往" : "Walk to";
        // Title 820 reserves the footer for the teleport button and coordinates.
        // The NPC column starts at x=590 between the title (ends y=26) and row 1 (y=50).
        if (dialog.Library.HasImages) Button(walk, 590, 28, 140, 20, text);
        else Button(walk, 590, 441, 80, 26, text);
        return walk;
    }

    internal static void Attach(BigMapDialog dialog, MirLabel title, MirLabel position)
    {
        Setup(dialog,770,480);
        title.Visible = false;
        position.Location = new Point(480,445);
        position.ForeColour = Color.FromArgb(unchecked((int)Ice));
        Button(dialog.CloseButton,730,10,26,24,"×");
        Button(dialog.SearchButton,186,441,62,26,"搜索");
        Button(dialog.MyLocationButton,353,441,79,26,"我的位置");
        Button(dialog.WorldButton,257,441,86,26,"世界地图");
        dialog.WorldButton.Visible = false;
        Button(dialog.TeleportToButton,678,441,78,26,"传送");
        Button(dialog.ScrollUpButton,741,49,16,15,"▲");
        Button(dialog.ScrollDownButton,741,415,16,15,"▼");
        Button(dialog.ScrollBar,741,64,16,19,"≡");
        dialog.SearchTextBox.Location = new Point(20,444);
        dialog.SearchTextBox.Size = new Size(154,20);
        dialog.SearchTextBox.BackColour = Color.FromArgb(unchecked((int)Well));
        dialog.SearchTextBox.ForeColour = Color.White;
        dialog.SearchTextBox.TextBox.Watermark = "人物、地图或坐标 x,y";
        dialog.SearchButton.Hint = "查找人物或地图，输入坐标可自动寻路";
        dialog.MouseWheel += dialog.BigMap_MouseWheel;
        dialog.BeforeDraw += (_, _) =>
        {
            dialog.Location = new Point((Settings.ScreenWidth-dialog.Size.Width)/2,(Settings.ScreenHeight-dialog.Size.Height)/2);
            // Resolve the packet before drawing the header and its child controls in this frame.
            if (!dialog.WorldMap.Visible && dialog.CurrentRecord == null &&
                GameScene.MapInfoList.TryGetValue(dialog.TargetMapIndex, out var loaded))
                dialog.CurrentRecord = loaded;
            Panel(dialog);
            var p = dialog.DisplayLocation;
            var canvas = DXManager.Device.Canvas;
            canvas.Save();
            canvas.ClipRect(SkiaSharp.SKRect.Create(p.X+12,p.Y+5,184,38));
            Label(dialog.WorldMap.Visible ? "世界地图" : JevText.Translate(dialog.CurrentRecord?.MapInfo.Title) ?? "正在载入地图…",
                p.X+15,p.Y+29,17,Gold);
            canvas.Restore();
            if (!dialog.WorldMap.Visible)
            {
                var here = GameScene.Scene.MapControl;
                string guide = here.AutoPath && here.CurrentPath is { Count: > 0 } path &&
                    dialog.CurrentRecord?.Index == here.Index
                    ? $"寻路至  {path[^1].Location.X}, {path[^1].Location.Y}     ·     剩余 {path.Count} 格"
                    : "点击地图寻路    ·    青色为自身    ·    金色为出口";
                Label(guide, p.X+350,p.Y+28,12,Muted,true);
                Label("地图人物",p.X+592,p.Y+29,14,Ice);
                if (dialog.SelectedNPC is { } npc)
                    Label($"{npc.Info.Location.X}, {npc.Info.Location.Y}",p.X+663,p.Y+28,12,Gold);
                Box(p.X+13,p.Y+441,167,26,Well);
                Box(p.X+13,p.Y+50,570,381,Well);
                if (dialog.CurrentRecord?.NPCButtons.Count == 0)
                    Label("暂无人物",p.X+602,p.Y+74,12,Muted);
            }
        };
    }

    // A short localised name can be shorter than the server's 3-character query.
    // Repeated searches cycle through matching roles in the current map only.
    internal static bool FindLocalNpc(BigMapDialog dialog, string query)
    {
        var rows = dialog.CurrentRecord?.NPCButtons;
        if (rows == null || rows.Count == 0 || string.IsNullOrWhiteSpace(query)) return false;
        int start = rows.IndexOf(dialog.SelectedNPC) + 1;
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[(start+i) % rows.Count];
            if (!row.NameLabel.Text.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                !row.Info.Name.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
            dialog.SetTargetNPC(row.Info.ObjectID);
            return true;
        }
        return false;
    }

    internal static void Row(BigMapNPCRow row)
    {
        row.Size = new Size(146,20);
        row.NameLabel.Visible = false;
        row.BeforeDraw += (_, _) =>
        {
            bool selected = ((BigMapDialog)row.Parent).SelectedNPC == row;
            var r = row.DisplayRectangle;
            if (selected || row == MirControl.MouseControl) Box(r.X,r.Y,r.Width,r.Height,0xff23494b);
            var canvas = DXManager.Device.Canvas;
            canvas.Save();
            canvas.ClipRect(SkiaSharp.SKRect.Create(r.X,r.Y,r.Width,r.Height));
            Label(row.NameLabel.Text,r.X+6,r.Y+15,12,selected ? Gold : Text);
            canvas.Restore();
        };
    }

    // Preserve the original conversion to world coordinates. The image may be
    // smaller than 568x380, so scale it uniformly in either direction.
    internal static Size ViewSize(Size source)
    {
        if (source.Width <= 0 || source.Height <= 0) return Size.Empty;
        float scale = Min(568f/source.Width,380f/source.Height);
        return new Size(Max(1,(int)Round(source.Width*scale)),Max(1,(int)Round(source.Height*scale)));
    }

    internal static void Pin(MirImageControl control, int diameter, uint color)
    {
        if (!control.AutoSize) return;
        Setup(control,diameter,diameter);
        control.BeforeDraw += (_, _) =>
        {
            var p = control.DisplayLocation;
            Marker(new Point(p.X+diameter/2,p.Y+diameter/2),diameter/2f-1,
                MirControl.MouseControl == control ? Text : color);
        };
    }

    internal static void World(WorldMapImage world, List<MirButton> buttons, List<WorldMapIcon> icons)
    {
        Setup(world,745,380);
        world.Location = new Point(12,50);
        int page = 0;
        const int perPage = 40;
        for (int i = 0; i < icons.Count; i++)
        {
            int index = i % perPage;
            var button = buttons[i];
            button.UseOffSet = false;
            button.OnlyDrawWhenActive = false;
            Button(button, index%4*186, index/4*34,180,28,icons[i].Title);
            button.Visible = i < perPage;
        }
        if (icons.Count <= perPage) return;
        var previous = new MirButton { Parent = world };
        var next = new MirButton { Parent = world };
        Button(previous,280,350,80,24,"上一页");
        Button(next,380,350,80,24,"下一页");
        previous.Click += (_,_) => Show(page-1);
        next.Click += (_,_) => Show(page+1);
        void Show(int value)
        {
            page = Clamp(value,0,(icons.Count-1)/perPage);
            for (int i=0; i<buttons.Count; i++) buttons[i].Visible = i/perPage == page;
        }
    }
}
