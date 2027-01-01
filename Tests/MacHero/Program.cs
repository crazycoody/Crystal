// SPDX-License-Identifier: GPL-3.0-only
using Client.MirObjects;
using Client.Platform.Drawing;
using SkiaSharp;

int checks = 0;
void Check(bool condition,string message)
{
    if (!condition) throw new InvalidOperationException(message);
    checks++;
}

var player = new PlayerObject();
var directions = Enum.GetValues<MirDirection>();
var jobs = Enum.GetValues<MirClass>();
using var paint = new SKPaint { IsAntialias = true, StrokeWidth = 7, Color = SKColors.Yellow };
using var sprite = new SKBitmap(132,134);
using var surface = new SKCanvas(sprite);
surface.Translate(66,95);

byte[] Render(MapObject actor,MirClass job)
{
    surface.Clear(SKColors.Transparent);
    HeroArt.Draw(surface,paint,job,actor);
    Check(surface.SaveCount==1 && paint.Color == SKColors.Yellow && paint.StrokeWidth == 7,"Leaked drawing state");
    Check(sprite.GetPixel(0,0).Alpha==0 && sprite.Pixels.Count(x=>x.Alpha>127)>450,"Empty actor");
    return sprite.Bytes;
}

byte[] Frame(MirClass job,MirDirection dir,MirAction action,int index)
{
    player.Class=job;
    player.Direction=dir;
    player.CurrentAction=action;
    player.Frame=FrameSet.Player[action];
    player.FrameIndex=index;
    return Render(player,job);
}

foreach(var job in jobs)
{
    var seen = new List<byte[]>();
    foreach(var dir in directions)
    {
        var image=Frame(job,dir,MirAction.Standing,0);
        Check(seen.All(prev=>!image.SequenceEqual(prev)),$"Duplicate direction {job} {dir}");
        seen.Add(image);
        foreach(var action in new[]{MirAction.Walking,MirAction.Running,MirAction.Struck,MirAction.Die,
            MirAction.Attack1,MirAction.Attack2,MirAction.Attack3,MirAction.Spell,MirAction.AttackRange1})
        {
            byte[] last=null;
            for(int i=0;i<FrameSet.Player[action].Count;i++)
            {
                var current=Frame(job,dir,action,i);
                Check(last==null || !last.SequenceEqual(current),$"Frozen {job} {dir} {action} {i}");
                last=current;
            }
        }
        Check(Frame(job,dir,MirAction.Walking,1).SequenceEqual(Frame(job,dir,MirAction.Walking,1)),"Walking changed between frame ticks");
        Check(!Frame(job,dir,MirAction.Walking,1).SequenceEqual(Frame(job,dir,MirAction.Running,1)),"Walking and running identical");
    }
}

var npc=new NPCObject(9001){Frame=FrameSet.DefaultNPC[MirAction.Standing]};
var guard=new MonsterObject(9002){Frame=FrameSet.DefaultMonster[MirAction.Attack1],CurrentAction=MirAction.Attack1};
Check(!Render(npc,MirClass.Warrior).SequenceEqual(Frame(MirClass.Warrior,MirDirection.Up,MirAction.Standing,0)),"Merchant armed as warrior");
var guardWindup=Render(guard,MirClass.Warrior);
guard.FrameIndex=3;
Check(!guardWindup.SequenceEqual(Render(guard,MirClass.Warrior)),"Guard frame ignored");
byte[] Ranged(Spell spell,int index)
{
    player.Spell=spell;
    return Frame(MirClass.Archer,MirDirection.Right,MirAction.AttackRange2,index);
}
Check(!Ranged(Spell.DoubleShot,5).SequenceEqual(Ranged(Spell.StraightShot,5)),"Double Shot must release the first arrow early");
Check(!Ranged(Spell.DoubleShot,6).SequenceEqual(Ranged(Spell.DelayedExplosion,6)),"Double Shot must load a second arrow");
Check(!Ranged(Spell.StraightShot,7).SequenceEqual(Ranged(Spell.PoisonShot,7)),"Straight Shot must hold until the action ends");
player.Spell=default;
Console.WriteLine($"Hero checks passed: {checks}");

if (args.Length==0) return;
Directory.CreateDirectory(args[0]);
void Sheet(string name,int rows,Action<int,int> draw)
{
    const int w=160,h=163;
    using var sheet = new SKBitmap(w*8,h*rows);
    using var canvas = new SKCanvas(sheet);
    canvas.Clear(0xff12212b);
    using var pen = new SKPaint{ IsAntialias=true };
    for (int y=0;y<rows;y++)
    for (int x=0;x<8;x++)
    {
        draw(x,y);
        canvas.Save();
        canvas.Translate(x*w+w/2,y*h+128);
        canvas.Scale(1.43f);
        if ((x+y)%2==0)
        {
            pen.Color=0xff172b35;
            canvas.DrawRect(-w/2.86f,-128/1.43f,w/1.43f,h/1.43f,pen);
        }
        pen.Color=0xff08131c;
        canvas.DrawOval(0,3,18,6,pen);
        pen.Color=SKColors.White; pen.FilterQuality=SKFilterQuality.High;
        canvas.DrawBitmap(sprite,-66,-95,pen);
        canvas.Restore();
    }
    using var png=sheet.Encode(SKEncodedImageFormat.Png,100);
    using var output=File.Create(Path.Combine(args[0],name+".png"));
    png.SaveTo(output);
}
Sheet("directions",6,(x,y)=>{
    if(y==5) { npc.Direction=directions[x]; Render(npc,MirClass.Warrior); }
    else Frame(jobs[y],directions[x],MirAction.Standing,0);
});
MirAction[] attacks=[MirAction.Attack1,MirAction.Spell,MirAction.Spell,MirAction.Attack2,MirAction.AttackRange1];
Sheet("attacks",5,(x,y)=>{
    var action=attacks[y];
    if (x>=FrameSet.Player[action].Count) Frame(jobs[y],MirDirection.Right,MirAction.Stance,0);
    else Frame(jobs[y],MirDirection.Right,action,x);
});
Sheet("impact",5,(x,y)=>Frame(jobs[y],directions[x],attacks[y],y==4?4:3));
Sheet("motion",5,(x,y)=>{
    MirAction[] moves=[MirAction.Walking,MirAction.Running,MirAction.Struck,MirAction.Die,MirAction.Jump];
    Frame(jobs[y],MirDirection.DownRight,moves[y],x%FrameSet.Player[moves[y]].Count);
});
Sheet("archery",3,(x,y)=>Ranged(y switch { 0=>Spell.DelayedExplosion, 1=>Spell.StraightShot, _=>Spell.DoubleShot },x));
