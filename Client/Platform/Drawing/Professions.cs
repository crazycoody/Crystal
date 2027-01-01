// SPDX-License-Identifier: MIT
using Client.MirControls;
using SkiaSharp;
using static System.MathF;

namespace Client.Platform.Drawing;

internal static class Professions
{
    internal static uint Accent(MirClass job) => job switch
    {
        MirClass.Wizard => 0xff77cfff, MirClass.Taoist => 0xff65ebbf,
        MirClass.Assassin => 0xffc99af9, MirClass.Archer => 0xfff2c36a, _ => 0xffff8464
    };
    internal static string Name(MirClass job) => Settings.Language != "Chinese" ? job.ToString() : job switch
    {
        MirClass.Wizard => "法师", MirClass.Taoist => "道士", MirClass.Assassin => "刺客",
        MirClass.Archer => "弓箭手", _ => "战士"
    };
    internal static string Skill(Spell spell, string fallback) => Settings.Language != "Chinese" ? fallback : spell switch
    {
        Spell.FireBall => "火球术", Spell.Healing => "治愈术", Spell.DoubleSlash => "双斩",
        Spell.StraightShot => "直射", Spell.HalfMoon => "半月弯刀", _ => fallback
    };
    internal static Spell FirstSkill(MirClass job) => job switch
    {
        MirClass.Wizard => Spell.FireBall, MirClass.Taoist => Spell.Healing,
        MirClass.Assassin => Spell.DoubleSlash, MirClass.Archer => Spell.StraightShot, _ => Spell.HalfMoon
    };
    internal static string Hint(MirClass job) => Settings.Language == "Chinese" ? job switch
    {
        MirClass.Wizard => "瞄准远处的敌人，施放火球",
        MirClass.Taoist => "指向自己或队友，恢复生命",
        MirClass.Assassin => "开启双斩，贴近目标连续出刀",
        MirClass.Archer => "保持距离，瞄准敌人射击",
        _ => "开启半月弯刀，近身横扫周围敌人"
    } : job switch
    {
        MirClass.Wizard => "Aim at a distant enemy to cast",
        MirClass.Taoist => "Heal yourself or an ally",
        MirClass.Assassin => "Toggle on and attack up close",
        MirClass.Archer => "Aim at an enemy from a distance",
        _ => "Toggle on and strike nearby foes"
    };
}

internal sealed partial class EntryArt
{
    private void Roster(LocalRoster roster, int center)
    {
        int x = center-153, y = h/2 - 254;
        bool persistent = Program.SaveDirectory != null;
        Heading(persistent ? L("选择角色", "Choose a hero") : L("选择职业","Choose a class"),center,y);
        for (int i=0; i<roster.Choices.Length; i++)
        {
            var job = (MirClass)i;
            var skill = Professions.FirstSkill(job);
            var button = roster.Choices[i];
            int top = y + 80 + i*57;
            Place(button,x,top,306,49);
            bool chosen = job == roster.Selected, hot = button == MirControl.MouseControl;
            uint accent = Professions.Accent(job);
            Box(x,top,306,49,chosen ? 0xff213d45 : hot ? 0xff1b3641 : 0xff112832,5);
            Box(x+.5f,top+.5f,305,48,chosen ? accent : hot ? Muted : 0xff24414b,5,1);
            Diamond(x+23,top+24,chosen ? 7 : 4,accent);
            if (Program.Profile(job) is { } profile)
            {
                Text(profile.Name,x+43,top+22,16,chosen ? Ivory : Muted);
                Text($"{Professions.Name(job)}   Lv.{profile.Level}",x+128,top+21,13,chosen ? accent : Muted);
                string area = profile.Map switch
                {
                    "0" => L("比奇省","Bichon"), "1" => L("沃玛森林南部","Woomyon South"),
                    "2" => L("毒蛇山谷","Serpent Valley"), "3" => L("盟重省","Mongchon"),
                    "4" => L("基龙城","Gi-Ryoong"), "11" => L("沃玛森林北部","Woomyon North"),
                    _ => profile.Map
                };
                Text($"{area}   {profile.X}, {profile.Y}",x+43,top+40,12,Muted);
            }
            else
            {
                Text(Professions.Name(job),x+45,top+31,17,chosen ? Ivory : Muted);
                Text(Professions.Skill(skill,skill.ToString()),x+149,top+30,14,chosen ? accent : Muted);
            }
            Text($"0{i+1}",x+270,top+29,12,chosen ? Ivory : 0xff71929c);
        }
        var selected = Program.Profile(roster.Selected);
        var first = Professions.FirstSkill(roster.Selected);
        if (selected != null)
        {
            string skill = $"{SkillArt.Binding(selected.SkillKey)}   {Professions.Skill(first,first.ToString())}";
            pen.Typeface = font;
            pen.TextSize = 14;
            Text(skill,x+4,y+383,14*Min(1,157/Max(1,pen.MeasureText(skill))),Gold);
            Text($"{selected.Gold:N0}  {L("金币","gold")}",x+228,y+383,13,Muted,true);
            Text(Professions.Hint(roster.Selected),x+4,y+404,13,Ivory);
        }
        else Text(Professions.Hint(roster.Selected),x+4,y+391,14,Ivory);
        Button(roster.Confirm,persistent ? L("进入世界","Enter world") : L("进入比奇","Enter Bichon"),x,y+420,220,true,47);
        Button(roster.Quit,L("退出","Exit"),x+230,y+420,76,false,47);
        Text(L("↑  ↓  切换职业     ·     Enter  确认","↑  ↓  Select    ·    Enter  Confirm"),center,y+502,13,Muted,true);
    }

    void Portrait(MirClass job, float x, float y)
    {
        uint color = Professions.Accent(job);
        float t = (CMain.Time % 12000)/12000f;
        Halo(x,y-70,117,Fade(color,.25f));
        for (int i=0;i<34;i++)
        {
            float a=(t*3 + i*.618f)%1, px=x+Sin(i*3.71f+a)*107;
            Oval(px,y-a*167,1.1f,1.5f,Fade(color,Sin(PI*a)*.86f));
        }
        canvas.Save();
        canvas.Translate(x,y);
        canvas.Scale(h/270f);
        HeroArt.Draw(canvas,pen,job,false,0);
        canvas.Restore();
    }
}

// Both the roster and missing-sprite fallback use the player's real profession.
internal static partial class HeroArt
{
    // Only the character selection portrait has no MapObject or server action clock.
    internal static void Draw(SKCanvas c, SKPaint p, MirClass job, bool attack, float stride)
    {
        var action = attack ? MirAction.Attack1 : stride != 0 ? MirAction.Walking : MirAction.Standing;
        var time = attack ? .6f : (CMain.Time%3200)/3200f;
        Render(c,p,job,MirDirection.DownRight,action,time,time,false);
    }

    internal static void Draw(SKCanvas c, SKPaint p, MirClass job, Client.MirObjects.MapObject actor)
    {
        var (frame, index) = actor switch
        {
            Client.MirObjects.PlayerObject player => (player.Frame,player.FrameIndex),
            Client.MirObjects.NPCObject npc => (npc.Frame,npc.FrameIndex),
            Client.MirObjects.MonsterObject monster => (monster.Frame,monster.FrameIndex),
            _ => (null,0)
        };
        int count = Math.Max(1,frame?.Count ?? 1);
        index = Math.Clamp(index,0,count-1);
        var action = actor.Dead && actor.CurrentAction is not (MirAction.Die or MirAction.Revive)
            ? MirAction.Dead : actor.CurrentAction;
        // Repeating gaits omit the duplicate end pose. One-shot actions finish on their last frame.
        float time = count == 1 ? .6f : index/(float)(count-1);
        Render(c,p,job,actor.Direction,action,time,index/(float)count,actor is Client.MirObjects.NPCObject,
            actor is Client.MirObjects.PlayerObject archer ? archer.Spell : default);
    }
}
