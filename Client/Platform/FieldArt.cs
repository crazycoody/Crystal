using Client.Platform.Drawing;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirGraphics;
using SkiaSharp;
using static System.MathF;

namespace Client;

// Use the same cell order, movement, objects and action clock as the sprite renderer.
// This artwork keeps the client usable when only a server database has been supplied.
internal sealed class FieldArt : IDisposable
{
    internal static readonly FieldArt Instance = new();
    SKCanvas canvas => DXManager.Device.Canvas;
    readonly SKPaint pen = new() { IsAntialias = true };
    readonly SKTypeface font = SKFontManager.Default.MatchCharacter('晶') ?? SKTypeface.Default;
    const uint Gold = 0xfff4d49d, Ice = 0xff75ead9, Ivory = 0xfff4f2e7, Muted = 0xffa7bdc3, Ink = 0xed0a171d;
    readonly FloorGaps gaps = new();
    SKBitmap overview;
    int previewId = -1;

    public void Dispose()
    {
        pen.Dispose();
        font.Dispose();
        overview?.Dispose();
        gaps.Dispose();
        terrain.Dispose();
        foreach (var image in npcImages.Values) image?.Dispose();
    }

    static string Preview(string group, int id)
    {
        if (Program.Database == null) return null;
        var file = Path.Combine(Program.Database,"Envir","Previews",group,id + ".bmp");
        return File.Exists(file) ? file : null;
    }

    public void Ground(MapControl map)
    {
        var origin = MapControl.ToMouseLocation(Point.Empty);
        using var restore = new SKAutoCanvasRestore(canvas, true);
        if (Libraries.MapLibs.Any(lib => lib?.HasImages == true))
        {
            // Match DrawFloor's legacy horizontal sprite offset, including mid-step.
            origin.X -= MapControl.OffSetX;
            if (!gaps.Clip(canvas, map.M2CellInfo, origin, Settings.ScreenWidth, Settings.ScreenHeight)) return;
        }
        if (previewId != map.MiniMap)
        {
            previewId = map.MiniMap;
            overview?.Dispose();
            overview = Preview("Minimaps", previewId) is { } file ? SKBitmap.Decode(file) : null;
        }

        terrain.Draw(canvas,map.M2CellInfo,overview,map.Lights,origin,
            Settings.ScreenWidth,Settings.ScreenHeight);
        Halo(MapControl.OffSetX*48+24,MapControl.OffSetY*32+16,320,0x1936c9a6);
    }

    public void Actor(MapObject actor)
    {
        if (!Program.TestArtwork || actor is not (PlayerObject or NPCObject or MonsterObject)) return;
        actor.BodyFallbackActive = !actor.HasBodyFrame;
        if (!actor.BodyFallbackActive || actor.Hidden && actor != GameScene.User) return;
        var at = actor.DrawLocation;
        canvas.Save();
        canvas.Translate(at.X + 24, at.Y + 21);
        Oval(0,4,17,6,0x77040c13);
        if (actor == MapObject.TargetObject || actor == MapObject.MouseObject || actor == GameScene.User)
            Oval(0,3,20,8,actor == GameScene.User ? Ice : Gold,1.5f);
        if (actor is NPCObject npc)
        {
            canvas.Save();
            if (actor.Direction is MirDirection.Left or MirDirection.UpLeft or MirDirection.DownLeft) canvas.Scale(-1,1);
            bool shown = PreviewNpc(npc.Image);
            canvas.Restore();
            if (!shown) HeroArt.Draw(canvas,pen,MirClass.Warrior,actor);
        }
        else if (actor is PlayerObject player)
        {
            HeroArt.Draw(canvas,pen,player.Class,actor);
        }
        else if (actor is MonsterObject monster)
        {
            if (CreatureArt.TryDraw(canvas, pen, monster))
            {
                canvas.Restore();
                return;
            }
            if (monster.BaseImage is Monster.Guard or Monster.TaoistGuard or Monster.KatanaGuard
                or Monster.ArcherGuard or Monster.ArcherGuard2 or Monster.ArcherGuard3)
            {
                var job = monster.BaseImage switch
                {
                    Monster.TaoistGuard => MirClass.Taoist,
                    Monster.Guard or Monster.KatanaGuard => MirClass.Warrior,
                    _ => MirClass.Archer
                };
                HeroArt.Draw(canvas,pen,job,actor);
                canvas.Restore();
                return;
            }
            if (actor.Dead) canvas.Scale(1,.19f);
            if (actor.Direction is MirDirection.Left or MirDirection.UpLeft or MirDirection.DownLeft) canvas.Scale(-1,1);
            if (monster.Name == "Quartz") TargetDummy();
            else
            {
                canvas.Translate(0,1.4f*Sin((CMain.Time%8000)/410f+actor.ObjectID));
                Poly(0xff362e46,-16,-5,-11,-23,-18,-34,-4,-29,0,-37,10,-25,17,-31,12,-14,15,-4,5,-9,-1,0,-9,-11);
                Poly(0xff93566d,-15,-31,-2,-24,2,-14,-8,-19);
                Poly(0xff6d465c,15,-30,8,-15,-1,-10,1,-23);
                Diamond(0,-18,4,0xffffc97a);
                Line(-8,-22,-4,-20,0xffffd897,2);
                Line(5,-20,9,-22,0xffffd897,2);
            }
        }
        canvas.Restore();
    }

    public void NpcLabel(MapObject npc)
    {
        var at = npc.DrawLocation;
        string label = JevText.NpcName(npc.Name);
        float y = Max(15, at.Y-53);
        if (npc is NPCObject { QuestIcon: not QuestIcon.None } giver)
        {
            bool available = giver.QuestIcon is QuestIcon.ExclamationYellow or QuestIcon.ExclamationGreen or QuestIcon.ExclamationBlue;
            label = (available ? "!   " : "?   ") + label;
            Box(at.X-33,y-14,114,19,Ink,6);
        }
        Text(label, at.X+25, y+1, 11, 0xff071319,true);
        Text(label, at.X+24, y, 11, Gold,true);
    }

    public void Notifications(GameScene scene)
    {
        int total = scene.OutputMessages.Count;
        if (total == 0 || scene.Controls.Any(c => c.Visible && c.Modal)) return;
        bool npc = scene.NPCDialog.Visible;
        // Keep transaction receipts clear of the NPC's title, shop and backpack.
        int left = npc ? Settings.ScreenWidth - 372 : 16;
        int bottom = npc ? Settings.ScreenHeight-537 : Settings.ScreenHeight-120;
        int rows = Math.Min(total,npc ? 2 : 10);
        if (npc && (bottom < 213 || scene.QuestListDialog.Visible)) return;
        for (int i = 0; i < rows; i++)
        {
            var label = scene.OutputLines[total-i-1];
            if (!label.Visible) continue;
            int y = bottom-22*(i+1);
            label.Location = new Point(left+8,y+1);
            Box(left,y,Min(Settings.ScreenWidth-left-8,label.Size.Width+18),21,Ink,4);
            label.Draw();
        }
    }

    public void Hud(GameScene scene)
    {
        var me = GameScene.User;
        var map = scene.MapControl;
        if (me?.Stats == null || map == null) return;
        int w = Settings.ScreenWidth, h = Settings.ScreenHeight;
        if (scene.MiniMapDialog.Visible)
        {
            Box(w-134,7,128,151,Ink,8);
            if (overview != null)
            {
                float x = me.CurrentLocation.X * overview.Width / (float)map.Width;
                float y = me.CurrentLocation.Y * overview.Height / (float)map.Height;
                float left = Math.Clamp(x-54,0,Max(0,overview.Width-108));
                float top = Math.Clamp(y-54,0,Max(0,overview.Height-108));
                canvas.DrawBitmap(overview, new SKRect(left,top,left+108,top+108),new SKRect(w-118,23,w-10,131));
                Diamond(w-118 + x-left, 23+y-top, 4, Ice);
            }
        }
        Box(16,16,254,101,Ink,9);
        Box(16,16,254,101,0x80658782,9,1);
        Diamond(38,39,8,Professions.Accent(me.Class));
        Text(me.Name,55,44,17,Ivory);
        Text($"{Professions.Name(me.Class)}   Lv.{me.Level}",158,43,13,Gold);
        void Gauge(float y, int amount, int total, uint color, string title)
        {
            Text(title,31,y+4,11,Muted);
            Box(55,y-4,118,7,0xff294049,3);
            Box(55,y-4,118*Math.Clamp(amount/(float)Math.Max(1,total),0,1),7,color,3);
            Text($"{amount} / {total}",183,y+4,12,Ivory);
        }
        Gauge(63,me.HP,me.Stats[Stat.HP],0xffeb866d,"血");
        Gauge(82,me.MP,me.Stats[Stat.MP],Ice,"法");
        double xp = me.MaxExperience > 0 ? Math.Clamp((double)me.Experience / me.MaxExperience, 0, 1) : 0;
        Text("经",31,105,11,Muted);
        Box(55,97,118,7,0xff294049,3);
        if (xp > 0) Box(55,97,Max(1,(float)(118*xp)),7,Gold,3);
        Text($"{xp:P2}",183,105,12,Gold);
        Box(16,h-115,350,99,0xc00a171d,8);
        if (Program.Local)
        {
            Box(16,126,254,49,0xe10a171d,8);
            bool training = MapControl.ObjectsList.Any(o => o is MonsterObject && o.Name == "Quartz");
            string area = Path.GetFileNameWithoutExtension(map.FileName) switch
            {
                "0" => "比奇省", "1" => "沃玛森林", "2" => "毒蛇山谷", "3" => "盟重省",
                "4" => "基龙城", "11" => "道馆", _ => JevText.Translate(map.Title)
            };
            Text($"{area}   /   {(training ? "战斗练习" : "探索")}",31,146,13,Gold);
            string hint = map.PickupDestination is { } at ? $"前往拾取    {at.X}, {at.Y}    ·    点击空地取消" :
                training ? "点击木桩练习普通攻击和技能" :
                $"{HelpArt.Binding(KeybindOptions.Bigmap)}  查看地图与附近人物    {HelpArt.Binding(KeybindOptions.Quests)}  任务";
            DialogArt.Label(hint,31,164,12,Muted,maxWidth:226);
            if (!scene.CharacterDialog.Visible && me.GetMagic(Professions.FirstSkill(me.Class)) is { } skill && skill.Key is >= 1 and <= 16)
            {
                bool toggle = skill.Spell is Spell.HalfMoon or Spell.DoubleSlash;
                bool active = skill.Spell == Spell.HalfMoon ? me.HalfMoon : me.DoubleSlash;
                string state = toggle ? (active ? "开启" : "关闭") : $"MP {skill.BaseCost + skill.LevelCost * skill.Level}";
                string binding = SkillArt.Binding(skill.Key);
                Box(16,184,254,33,Ink,7);
                Diamond(33,200,5,Professions.Accent(me.Class));
                DialogArt.Label($"{binding}   {Professions.Skill(skill.Spell,skill.Name)}    {state}",
                    46,205,13,active ? Ice : Ivory,maxWidth:214);
            }
        }
        int keyY = h - (w < 1000 ? 113 : 49);
        static string Shortcut(KeybindOptions main, KeybindOptions alt) =>
            HelpArt.Binding(CMain.InputKeys.GetKey(alt).Length > 0 ? alt : main);
        var keys = $"{Shortcut(KeybindOptions.Equipment,KeybindOptions.Equipment2)} 角色   " +
            $"{Shortcut(KeybindOptions.Skills,KeybindOptions.Skills2)} 技能   " +
            $"{Shortcut(KeybindOptions.Inventory,KeybindOptions.Inventory2)} 背包   " +
            $"{HelpArt.Binding(KeybindOptions.Bigmap)} 地图   {HelpArt.Binding(KeybindOptions.Quests)} 任务";
        Box(w/2-136,keyY,272,33,Ink,7);
        DialogArt.Label(keys,w/2,keyY+22,13,Ivory,true,256);
    }

    SKPaint Paint(uint color, float stroke = 0)
    {
        pen.Color = color;
        pen.Style = stroke > 0 ? SKPaintStyle.Stroke : SKPaintStyle.Fill;
        pen.StrokeWidth = stroke;
        return pen;
    }
    void Box(float x, float y, float width, float height, uint c, float r = 0, float stroke = 0) =>
        canvas.DrawRoundRect(new SKRect(x,y,x+width,y+height), r, r, Paint(c, stroke));
    void Oval(float x, float y, float a, float b, uint c, float stroke = 0) =>
        canvas.DrawOval(x,y,a,b,Paint(c,stroke));
    void Line(float x, float y, float u, float v, uint c, float width = 1) => canvas.DrawLine(x,y,u,v,Paint(c,width));
    void Text(string value, float x, float y, float size, uint c, bool middle = false)
    {
        pen.Typeface = font;
        pen.TextSize = size;
        pen.TextAlign = middle ? SKTextAlign.Center : SKTextAlign.Left;
        canvas.DrawText(value ?? "",x,y,Paint(c));
    }
    void Poly(uint color, params float[] points)
    {
        using var path = new SKPath();
        path.MoveTo(points[0],points[1]);
        for (int i=2; i<points.Length; i+=2) path.LineTo(points[i], points[i+1]);
        path.Close();
        canvas.DrawPath(path,Paint(color));
    }
    void Halo(float x, float y, float r, uint color)
    {
        using var gradient = SKShader.CreateRadialGradient(new SKPoint(x,y),r,
            new SKColor[]{ color, color & 0xffffff }, SKShaderTileMode.Clamp);
        pen.Shader = gradient;
        Oval(x,y,r,r,Ivory);
        pen.Shader = null;
    }
    static uint Fade(uint color, float a) => (color & 0xffffff) | ((uint)(Math.Clamp(a,0,1)*255) << 24);
    void Diamond(float x,float y,float size,uint c)
    {
        Poly(c,x-size,y,x,y-size*1.24f,x+size,y,x,y+size*1.24f);
        Poly(0x55000000,x-size,y,x,y,x,y+size*1.24f);
        Poly(0x66ffffff,x-size,y,x,y,x,y-size*1.24f);
    }

    readonly Dictionary<int, SKBitmap> npcImages = new();
    readonly TerrainArt terrain=new();

    bool PreviewNpc(int image)
    {
        if (!npcImages.TryGetValue(image, out var bitmap))
        {
            if (npcImages.Count >= 160) return false;
            string path = Preview("NPC",image);
            if (path != null)
            {
                using var src = SKBitmap.Decode(path);
                if (src != null && src.Width < 1024 && src.Height < 1024)
                {
                    bitmap = new SKBitmap(src.Width,src.Height);
                    var pixels = src.Pixels;
                    // Some BMP decoders report the fully transparent black border as opaque.
                    for(int i=0;i<pixels.Length;i++)
                        if (pixels[i] == SKColors.Black) pixels[i] = SKColors.Transparent;
                    bitmap.Pixels = pixels;
                }
            }
            npcImages[image] = bitmap;
        }
        if (bitmap==null) return false;
        float scale = Min(1,70f/bitmap.Height);
        float half=bitmap.Width*scale*.5f;
        canvas.DrawBitmap(bitmap,new SKRect(-half,6-bitmap.Height*scale,half,6));
        return true;
    }

    void TargetDummy()
    {
        Line(0,-31,0,2,0xff543318,6);
        Line(-21,-25,20,-25,0xff714727,5);
        Poly(0xff9c6438,-9,-28,9,-28,13,-7,0,-11,-14,-7);
        for(int i=-3;i<=3;i++) Line(i*2,-25,i*4,-7,0xffd1a758,1.5f);
        Line(-10,-18,10,-18,0xff823027,4);
        Oval(0,-33,8,8,0xffd3a96c);
        Poly(0xffa77841,-15,-36,0,-45,14,-36,0,-34);
        Line(-15,-36,14,-36,0xffefd291,1.2f);
        Oval(-3,-32,1,1,Ink);
        Oval(3,-32,1,1,Ink);
        Line(-9,-28,9,-28,0xffa93d2e,4);
    }
}
