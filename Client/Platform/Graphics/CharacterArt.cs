// SPDX-License-Identifier: MIT
using Client.MirControls;
using Client.MirGraphics;
using Client.MirObjects;
using Client.MirScenes;
using Client.MirScenes.Dialogs;
using SkiaSharp;
using static Client.Platform.Graphics.DialogArt;
using static System.Math;

namespace Client.Platform.Graphics;

// Only the layout is new. CharacterDialog continues to refresh the equipment,
// attributes and seven MagicButtons directly from the player or hero.
internal static class CharacterArt
{
    const int Width = 352, Height = 442, Inner = Width-32;

    internal static void Attach(CharacterDialog d, UserObject actor)
    {
        Setup(d,Width,Height);
        Size screen = Size.Empty;
        void Position()
        {
            var size = new Size(Settings.ScreenWidth,Settings.ScreenHeight);
            if (screen == size) return;
            screen = size;
            d.Location = new Point(16,Clamp(screen.Height-Height-156,10,170));
        }
        Position();
        d.OnMoving += (_,_) => d.Location = new Point(
            Clamp(d.Location.X,0,Max(0,Settings.ScreenWidth-Width)),
            Clamp(d.Location.Y,0,Max(0,Settings.ScreenHeight-Height)));
        d.NameLabel.Visible = d.GuildLabel.Visible = d.ClassImage.Visible = false;
        d.BeforeDraw += (_,_) =>
        {
            Position();
            Panel(d);
            var p = d.DisplayLocation;
            string profession = Professions.Name(actor.Class);
            Caption(d.NameLabel.Text,p.X+16,p.Y+29,160,17,Gold);
            Label($"{profession}   Lv. {actor.Level}",p.X+205,p.Y+28,13,Ice);
        };
        Button(d.CloseButton,310,10,26,24,"×");
        Button(d.CharacterButton,16,44,77,27,"装备",() => d.CharacterPage.Visible);
        Button(d.StatusButton,97,44,77,27,"属性",() => d.StatusPage.Visible);
        Button(d.StateButton,178,44,77,27,"状态",() => d.StatePage.Visible);
        Button(d.SkillButton,259,44,77,27,"技能",() => d.SkillPage.Visible);
        foreach (var page in new[] {d.CharacterPage,d.StatusPage,d.StatePage,d.SkillPage})
        {
            Setup(page,Inner,346);
            page.Location = new Point(16,81);
        }

        Equipment(d);
        Attributes(d.StatusPage,("生命",d.HealthLabel),("魔法",d.ManaLabel),("物防",d.ACLabel),
            ("魔防",d.MACLabel),("物攻",d.DCLabel),("魔攻",d.MCLabel),("道术",d.SCLabel),
            ("暴击率",d.CritRLabel),("暴伤",d.CritDLabel),("攻速",d.AttkSpdLabel),
            ("准确",d.AccLabel),("敏捷",d.AgilLabel),("幸运",d.LuckLabel));
        Attributes(d.StatePage,("经验",d.ExpPLabel),("背包负重",d.BagWLabel),("装备负重",d.WearWLabel),
            ("腕力",d.HandWLabel),("魔法抵抗",d.MagicRLabel),("中毒抵抗",d.PoisonResLabel),
            ("生命恢复",d.HealthRLabel),("魔法恢复",d.ManaRLabel),("中毒恢复",d.PoisonRecLabel),
            ("神圣",d.HolyTLabel),("冰冻",d.FreezeLabel),("毒攻",d.PoisonAtkLabel));
        d.StatusPage.BeforeDraw += (_,_) =>
        {
            var p = d.StatusPage.DisplayLocation;
            Box(p.X+164,p.Y+300,156,44,Well);
            Label("伤害减免",p.X+174,p.Y+317,12,Muted);
            Label($"{actor.Stats[Stat.DamageReductionPercent]}%",p.X+174,p.Y+336,15,Ice);
        };
        d.StatePage.BeforeDraw += (_,_) =>
        {
            var p = d.StatePage.DisplayLocation;
            double ratio = actor.MaxExperience > 0 ? actor.Experience/(double)actor.MaxExperience : 0;
            Caption($"经验值    {actor.Experience:N0} / {actor.MaxExperience:N0}",p.X,p.Y+318,Inner,12,Gold);
            Box(p.X,p.Y+330,Inner,5,Well);
            Box(p.X,p.Y+330,Inner*(float)Clamp(ratio,0,1),5,Ice);
        };
        Skills(d,actor);
    }

    private static void Caption(string value, int x, int baseline, int width, int size, uint color)
    {
        var canvas = DXManager.Device.Canvas;
        canvas.Save();
        canvas.ClipRect(SKRect.Create(x,baseline-size,width,size+6));
        Label(value,x,baseline,size,color);
        canvas.Restore();
    }

    private static void Equipment(CharacterDialog d)
    {
        (EquipmentSlot slot, string title)[] layout =
        [
            (EquipmentSlot.Weapon,"武器"),(EquipmentSlot.Armour,"衣甲"),
            (EquipmentSlot.Helmet,"头盔"),(EquipmentSlot.Necklace,"项链"),
            (EquipmentSlot.BraceletL,"左手镯"),(EquipmentSlot.BraceletR,"右手镯"),
            (EquipmentSlot.RingL,"左戒指"),(EquipmentSlot.RingR,"右戒指"),
            (EquipmentSlot.Belt,"腰带"),(EquipmentSlot.Boots,"靴子"),
            (EquipmentSlot.Amulet,"护身符"),(EquipmentSlot.Stone,"宝石"),
            (EquipmentSlot.Torch,"火把"),(EquipmentSlot.Mount,"坐骑")
        ];
        var stroke = new SKPaint
        {
            Color = 0xff4a6970, IsAntialias = true, Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.4f, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round
        };
        d.Disposing += (_,_) => stroke.Dispose();
        for (int i=0;i<layout.Length;i++)
        {
            var (slot,title) = layout[i];
            var cell = d.Grid[(int)slot];
            var outline = SKPath.ParseSvgPathData(Outline(slot));
            cell.Disposing += (_,_) => outline.Dispose();
            cell.Location = new Point(i%2*164,i/2*45);
            cell.Size = new Size(39,39);
            cell.BeforeDraw += (_,_) =>
            {
                Slot(cell);
                var p = cell.DisplayLocation;
                var item = cell.Item;
                if (item == null)
                {
                    var canvas = DXManager.Device.Canvas;
                    canvas.Save();
                    canvas.Translate(p.X+7.5f,p.Y+7.5f);
                    canvas.DrawPath(outline,stroke);
                    canvas.Restore();
                }
                Label(title,p.X+48,p.Y+15,12,item == null ? Muted : Ice);
                Caption(item?.FriendlyName ?? "未装备",p.X+48,p.Y+33,108,12,item == null ? 0xff70868a : Text);
            };
        }
        d.CharacterPage.BeforeDraw += (_,_) =>
        {
            var p = d.CharacterPage.DisplayLocation;
            Box(p.X,p.Y+316,Inner,1,Edge);
            Caption(string.IsNullOrWhiteSpace(d.GuildLabel.Text) ? "尚未加入行会" : d.GuildLabel.Text,
                p.X,p.Y+339,160,12,Muted);
            Label("双击图标卸下装备",p.X+188,p.Y+339,12,Gold);
        };
    }

    // 24px silhouettes distinguish empty equipment slots without texture data.
    private static string Outline(EquipmentSlot slot) => slot switch
    {
        EquipmentSlot.Weapon => "M7 14 L17 4 L22 2 L20 7 L10 17 M5 12 L12 19 M8 16 L3 21",
        EquipmentSlot.Armour => "M8 3 Q12 10 16 3 L22 7 L20 12 L17 10 L18 21 H6 L7 10 L4 12 L2 7 Z",
        EquipmentSlot.Helmet => "M3 14 V11 A9 9 0 0 1 21 11 V14 L14 15 V21 H10 V15 Z M12 2 V10",
        EquipmentSlot.Necklace => "M3 4 Q3 15 12 15 Q21 15 21 4 M12 15 L9 18 L12 22 L15 18 Z",
        EquipmentSlot.BraceletL or EquipmentSlot.BraceletR => "M4 6 Q12 2 20 6 V18 Q12 22 4 18 Z M4 10 Q12 6 20 10 M4 14 Q12 18 20 14",
        EquipmentSlot.RingL or EquipmentSlot.RingR => "M10 8 A7 7 0 1 0 14 8 M8 5 L12 2 L16 5 L12 10 Z",
        EquipmentSlot.Belt => "M8 9 H2 V16 H8 M16 9 H22 V16 H16 M8 7 H16 V18 H8 Z M12 12 H16",
        EquipmentSlot.Boots => "M6 3 H15 L14 13 L21 17 V21 H5 Z M6 7 H14 M10 12 H14",
        EquipmentSlot.Amulet => "M12 2 A3 3 0 1 0 12.1 2 M12 8 L5 14 L12 22 L19 14 Z M12 13 V16",
        EquipmentSlot.Stone => "M2 9 L7 4 H17 L22 9 L12 21 Z M2 9 H22 M12 21 L8 9 L12 4 L16 9 Z",
        EquipmentSlot.Torch => "M10 14 L12 22 L14 14 M8 13 H16 M9 11 Q5 8 13 2 Q12 6 16 7 L15 11",
        EquipmentSlot.Mount => "M6 21 Q12 16 11 12 L5 15 L3 11 L9 5 V2 L13 5 Q20 6 20 21 Z M10 8 L11 8",
        _ => ""
    };

    private static void Attributes(MirControl page, params (string name, MirLabel value)[] fields)
    {
        foreach (var (_,value) in fields) value.Visible = false;
        page.BeforeDraw += (_,_) =>
        {
            var p = page.DisplayLocation;
            for (int i=0;i<fields.Length;i++)
            {
                int x = p.X + i%2*164, y = p.Y + i/2*50;
                var (name,value) = fields[i];
                Box(x,y,156,44,Well);
                Label(name,x+10,y+17,12,Muted);
                Caption(value.Text,x+10,y+36,136,15,Ice);
            }
        };
    }

    private static void Skills(CharacterDialog d, UserObject actor)
    {
        for (int i=0;i<d.Magics.Length;i++)
        {
            var row = d.Magics[i];
            row.Size = new Size(Inner,37);
            row.Location = new Point(0,22+i*41);
            var button = row.SkillButton;
            Setup(button,Inner,37);
            button.Location = Point.Empty;
            foreach (var child in row.Controls)
                if (child != button) child.Visible = false;
            row.CoolDown.DrawImage = false;
            button.BeforeDraw += (_,_) => DrawSkill(row);
            // The original MagicButton click creates and owns the assignment
            // panel. Style it after construction, leaving the save packet intact.
            button.Click += (_,_) =>
            {
                var panel = GameScene.Scene?.Controls.OfType<AssignKeyPanel>()
                    .LastOrDefault(candidate => candidate.Magic == row.Magic);
                if (panel?.AutoSize == true) Assignment(panel);
            };
        }
        Button(d.BackButton,0,319,76,26,"上一页");
        Button(d.NextButton,244,319,76,26,"下一页");
        d.SkillPage.BeforeDraw += (_,_) =>
        {
            int count = actor.Magics.Count, perPage = d.Magics.Length;
            d.NextButton.Enabled = d.StartIndex+perPage < count;
            d.BackButton.Enabled = d.StartIndex > 0;
            var p = d.SkillPage.DisplayLocation;
            Label($"已学技能  {count}",p.X,p.Y+13,12,Muted);
            Label("点击技能分配快捷键",p.X+209,p.Y+13,12,Muted);
            if (count == 0) Label("尚未学习技能",p.X+160,p.Y+163,14,Muted,true);
            int pages = Max(1,(count+perPage-1)/perPage);
            Label($"{d.StartIndex/perPage+1}  /  {pages}",p.X+160,p.Y+337,13,Gold,true);
        };
    }

    private static void DrawSkill(MagicButton row)
    {
        var m = row.Magic;
        if (m == null) return;
        var p = row.DisplayLocation;
        bool hover = MirControl.MouseControl == row.SkillButton;
        Box(p.X,p.Y,Inner,37,hover ? 0xff23494b : Well);
        Box(p.X+5,p.Y+5,31,27,0xff23494b);
        Label($"Lv.{m.Level}",p.X+20,p.Y+23,11,Ice,true);
        Caption(Professions.Skill(m.Spell,row.NameLabel.Text),p.X+45,p.Y+15,174,13,Text);
        string progress = m.Level >= 3 ? "已满级" : $"熟练度  {row.ExpLabel.Text}";
        Label(progress,p.X+45,p.Y+30,11,Muted);
        Label(SkillArt.Binding(m.Key),p.X+231,p.Y+23,13,hover ? Ice : Gold,maxWidth:84);
        long remaining = m.CastTime + m.Delay - CMain.Time;
        if (remaining > 0 && m.Delay > 0)
            Box(p.X,p.Y+35,Inner*Clamp(remaining/(float)m.Delay,0,1),2,Ice);
    }

    internal static void Assignment(AssignKeyPanel panel)
    {
        Setup(panel,536,235);
        panel.MagicImage.Visible = panel.TitleLabel.Visible = false;
        panel.Location = new Point((Settings.ScreenWidth-536)/2,(Settings.ScreenHeight-235)/2);
        for (int i=0;i<panel.FKeys.Length;i++)
        {
            var key = panel.FKeys[i];
            int number = panel.KeyOffset+i;
            key.Text = string.Empty;
            Button(key,16+i%8*64,59+i/8*40,57,33,"",() => panel.Key == number);
            key.BeforeDraw += (_,_) =>
            {
                var p = key.DisplayLocation;
                bool hot = panel.Key == number || key == MirControl.MouseControl;
                Label(SkillArt.Binding(number),p.X+28,p.Y+21,13,hot ? Ice : Text,true,53);
            };
            key.Click += (_,_) => panel.Redraw();
        }
        Button(panel.NoneButton,16,186,96,32,"取消绑定",() => panel.Key == 0);
        panel.NoneButton.Click += (_,_) => panel.Redraw();
        Button(panel.SaveButton,424,186,96,32,"保存",() => true);
        var cancel = new MirButton { Parent = panel };
        Button(cancel,320,186,96,32,"返回");
        cancel.Click += (_,_) => panel.Dispose();
        panel.KeyDown += (_,e) =>
        {
            e.Handled = true;
            if (e.KeyCode == Keys.Escape) panel.Dispose();
        };
        panel.BeforeDraw += (_,_) =>
        {
            Box(0,0,Settings.ScreenWidth,Settings.ScreenHeight,0x87051016,0);
            Panel(panel);
            var p = panel.DisplayLocation;
            Caption("技能快捷键   /   "+Professions.Skill(panel.Magic.Spell,panel.Magic.Name),p.X+16,p.Y+33,500,17,Gold);
            var conflict = panel.Key == 0 ? null :
                panel.Actor.Magics.FirstOrDefault(m => m != panel.Magic && m.Key == panel.Key);
            string message = conflict == null ? $"当前选择    {SkillArt.Binding(panel.Key)}" :
                $"{SkillArt.Binding(panel.Key)} 已分配给 {conflict.Name}，保存后将替换";
            Caption(message,p.X+16,p.Y+163,500,13,conflict == null ? Muted : Danger);
        };
    }
}
