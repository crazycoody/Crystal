// SPDX-License-Identifier: MIT
using Client.MirScenes.Dialogs;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirGraphics;
using SkiaSharp;
using static Client.Platform.Graphics.DialogArt;

namespace Client.Platform.Graphics;

// NPCDropDialog still owns item locking, service selection, validation and packets.
internal static class DropArt
{
    internal static void Attach(NPCDropDialog panel)
    {
        Setup(panel,352,104);
        panel.InfoLabel.Visible = false;
        var slot = panel.ItemCell;
        slot.Size = new Size(46,46);
        slot.BeforeDraw += (_,_) => Slot(slot);
        Button(panel.HoldButton,126,59,104,31,"连续确认",() => panel.Hold,Danger);
        Button(panel.ConfirmButton,238,59,99,31,"确认",accent:Gold);
        panel.BeforeDraw += (_,_) =>
        {
            // The original layout changes with the selected service on every frame.
            panel.Location = new Point(Math.Max(0, Settings.ScreenWidth-372),Math.Max(0, Settings.ScreenHeight-531));
            slot.Location = new Point(15,43);
            panel.ConfirmButton.Location = new Point(238,59);
            var p = panel.DisplayLocation;
            Panel(panel);
            string title = panel.PType switch
            {
                PanelType.Sell => "出售物品",
                PanelType.Repair => "修理装备",
                PanelType.SpecialRepair => "特殊修理",
                PanelType.Consign => "物品寄售",
                _ => panel.InfoLabel.Text
            };
            Label(title,p.X+15,p.Y+27,16,Gold);
            var item = slot.Item;
            if (item != null)
            {
                string name = JevText.Translate(item.Info.FriendlyName);
                if (name.Length > 17) name = name[..16] + "…";
                Label($"{name}  × {item.Count}",p.X+117,p.Y+26,13,Text);
                Label(panel.InfoLabel.Text,p.X+75,p.Y+49,12,Ice);
            }
            else
            {
                Label(panel.Hold ? "放入即确认，请留意整组数量" : "选中物品后，点击左侧空格",
                    p.X+75,p.Y+49,12,panel.Hold ? Danger : Muted);
            }
            Label(panel.Hold ? "自动" : "手动",p.X+77,p.Y+80,12,panel.Hold ? Danger : Muted);
        };
    }
}

// Only used when the exact floor frame is unavailable. ItemObject still owns the
// world position and hit test. Leave game state, targeting and packet dispatch alone.
internal static class GroundDropArt
{
    internal static string ItemName(string name)
    {
        int suffix = name.LastIndexOf(" (", StringComparison.Ordinal);
        if (suffix > 0 && name.EndsWith(')') && uint.TryParse(name.AsSpan(suffix + 2, name.Length - suffix - 3), out uint count))
            return $"{JevText.Translate(name[..suffix])} ×{count}";
        return JevText.Translate(name);
    }

    private static List<MapObject> ObjectsAt(Point position)
    {
        var cells = GameScene.Scene?.MapControl?.M2CellInfo;
        return cells != null && (uint)position.X < cells.GetLength(0) && (uint)position.Y < cells.GetLength(1)
            ? cells[position.X, position.Y]?.CellObjects : null;
    }

    // Collapse stacks when idle. Hover uses MapControl's original per-item offsets
    // and must supply a NameLabel even for a pile of identical items.
    internal static string Caption(ItemObject item, string name, int? offset)
    {
        if (offset.HasValue) return name;
        // Keep adjacent nameplates out of the expanded hover stack and action hint.
        var hovered = MapControl.MapLocation;
        if (Math.Abs(hovered.X - item.CurrentLocation.X) <= 2 &&
            Math.Abs(hovered.Y - item.CurrentLocation.Y) <= 1 && hovered != item.CurrentLocation &&
            ObjectsAt(hovered)?.Exists(ob => ob is ItemObject) == true) return null;
        int count = 0;
        var cell = ObjectsAt(item.CurrentLocation);
        if (cell != null)
            foreach (var other in cell)
            {
                if (other is not ItemObject) continue;
                if (count++ == 0 && other != item) return null;
            }
        return count > 1 ? $"{name}  +{count - 1}" : name;
    }

    internal static string PickupHint(bool underfoot)
    {
        if (GameScene.User is not { Dead: false, Fishing: false } || GameScene.Observing) return null;
        bool chinese = Settings.Language == "Chinese";
        string key = underfoot ? CMain.InputKeys.GetKey(KeybindOptions.Pickup) : "";
        if (key.Length > 0) return chinese ? $"左键或 {key} 拾取" : $"Click or {key} to pick up";
        return chinese ? "左键拾取" : "Click to pick up";
    }

    internal static void LabelDrop(ItemObject item, int? offset)
    {
        var label = item.NameLabel;
        int cx = item.DisplayRectangle.X + item.Size.Width / 2;
        int cy = item.DisplayRectangle.Y + item.Size.Height / 2;
        bool underfoot = item.CurrentLocation == GameScene.User.CurrentLocation;
        // If neighboring tiles have drops, stagger their idle labels above and below.
        var cell = item.CurrentLocation;
        bool below = underfoot || (offset == null && (cell.X - GameScene.User.CurrentLocation.X) % 2 == 0 &&
            (ObjectsAt(new Point(cell.X - 1, cell.Y))?.Exists(ob => ob is ItemObject) == true ||
             ObjectsAt(new Point(cell.X + 1, cell.Y))?.Exists(ob => ob is ItemObject) == true));
        int y = below ? cy + 15 - (offset ?? 0) : cy - label.Size.Height - 14 + (offset ?? 0);
        int x = Math.Clamp(cx - label.Size.Width / 2, 7, Math.Max(7, Settings.ScreenWidth - label.Size.Width - 7));
        label.Location = new Point(x, y);
        Box(x - 5, y, label.Size.Width + 10, label.Size.Height, offset != null ? Ink : 0xd7102427, 4);
        label.Draw();
        if (offset != 0 || PickupHint(underfoot) is not { } hint) return;
        int width = Math.Min(246, hint.Length * (Settings.Language == "Chinese" ? 12 : 7) + 14);
        int hintX = Math.Clamp(cx - width / 2, 3, Math.Max(3, Settings.ScreenWidth - width - 3));
        int hintY = below ? cy - 34 : cy + 15;
        Box(hintX, hintY, width, 18, Ink);
        Label(hint, hintX + width / 2, hintY + 13, 11, Ice, true);
    }

    internal static void Draw(ItemObject item, bool gold, ItemType? kind)
    {
        var tile = ObjectsAt(item.CurrentLocation);
        if (tile?.Find(ob => ob is ItemObject) is { } front && front != item) return;
        var canvas = DXManager.Device.Canvas;
        float cx = item.DrawLocation.X + item.Size.Width / 2f;
        float cy = item.DrawLocation.Y + item.Size.Height / 2f;
        bool hover = item.CurrentLocation == MapControl.MapLocation;
        uint color = gold ? Gold : item.NameColour.A == 0 || item.NameColour.ToArgb() == Color.White.ToArgb()
            ? Ice : unchecked((uint)item.NameColour.ToArgb());
        using var paint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.Low };
        using var transform = new SKAutoCanvasRestore(canvas, true);
        canvas.Translate(cx, cy);
        void Oval(float x, float y, float w, float h, uint shade)
        {
            paint.Color = shade;
            canvas.DrawOval(x, y, w, h, paint);
        }
        void Rect(float x, float y, float w, float h, uint shade, float radius = 1) =>
            Box(x, y, w, h, shade, radius);

        Oval(0, 5, 15, 6, 0x99030f12);
        float glow = Settings.Effect ? MathF.Sin((CMain.Time % 1600) * MathF.Tau / 1600 + item.ObjectID % 32) : 0;
        Oval(0, 5, 14 + glow, 5, (color & 0xffffff) | (hover ? 0x99000000u : 0x4a000000u));
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = hover ? 1.6f : 1;
        Oval(0, 5, 15 + glow, 5.5f, color);
        paint.Style = SKPaintStyle.Fill;
        if (gold)
        {
            for (int i = 0; i < 3; i++)
            {
                int x = i == 2 ? 0 : (i == 0 ? -6 : 6);
                int y = 4 - i * 3;
                Oval(x, y, 6, 3, 0xff8f4f1c);
                Oval(x, y - 2, 6, 3, 0xffffb62d);
                Oval(x, y - 3, 5, 2, 0xffffe784);
                Rect(x - 2, y - 4, 4, 2, 0xffbe7026);
            }
        }
        else if (Icon(item.DrawFrame) is { } icon)
        {
            float scale = Math.Min(1.2f, 24f / Math.Max(icon.Width, icon.Height));
            float w = scale * icon.Width, h = scale * icon.Height;
            paint.Color = SKColors.White;
            canvas.DrawBitmap(icon, SKRect.Create(-w / 2, -h / 2 - 2, w, h), paint);
        }
        else if (kind == ItemType.Potion || item.Name.Contains("Drug", StringComparison.OrdinalIgnoreCase))
        {
            Rect(-3, -11, 6, 9, 0xfff5d89e);
            Rect(-4, -9, 8, 2, 0xffc87f40);
            Oval(0, 0, 7, 7, 0xffdeebea);
            Oval(0, 1, 5.5f, 5, item.Name.Contains("(MP)") ? 0xff4b99fa : 0xffe65b48);
            Oval(-3, -2, 1.2f, 2, 0xffffffff);
        }
        else if (kind == ItemType.Weapon)
        {
            using var angle = new SKAutoCanvasRestore(canvas, true);
            canvas.RotateDegrees(43);
            Rect(-1.5f, 4, 3, 8, 0xffb67c4c);
            Rect(-2.5f, -14, 5, 19, 0xff93c9d6);
            Rect(-2, -14, 2, 19, Text);
            Rect(-7, 3, 14, 3, Gold);
            Rect(-2, 10, 4, 3, Gold);
        }
        else
        {
            Rect(-9, -7, 18, 13, 0xff663e24, 3);
            Rect(-9, -8, 18, 7, 0xffc48b51, 2);
            Rect(-7, -8, 2, 13, Gold);
            Rect(5, -8, 2, 13, Gold);
            Rect(-2, -3, 4, 5, color);
        }
        if (Settings.Effect)
        {
            float radius = 2.2f + glow * 1.3f;
            Oval(9, -9, .85f, radius, color);
            Oval(9, -9, radius, .85f, color);
        }
    }
}
