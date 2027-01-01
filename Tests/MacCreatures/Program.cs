// SPDX-License-Identifier: GPL-3.0-only
using Client;
using Client.MirObjects;
using Client.MirGraphics;
using System.IO.Compression;
using SkiaSharp;

Monster[] overworld = [
    Monster.Hen, Monster.Deer, Monster.Scarecrow, Monster.HookingCat, Monster.RakingCat, Monster.Yob,
    Monster.Oma, Monster.OmaFighter, Monster.OmaWarrior, Monster.CannibalPlant, Monster.ForestYeti, Monster.SpittingSpider,
    Monster.ChestnutTree, Monster.EbonyTree, Monster.CherryTree, Monster.LargeMushroom, Monster.FrostTiger, Monster.Wolf,
    Monster.RedSnake, Monster.TigerSnake, Monster.SandWorm, Monster.VisceralWorm, Monster.Keratoid, Monster.GiantKeratoid,
    Monster.ShellNipper, Monster.Sheep, Monster.SkyStinger, Monster.BugBat, Monster.CaveBat, Monster.Scorpion
];

int checks = 0;
void Check(bool condition,string message)
{
    if (!condition) throw new InvalidOperationException(message);
    checks++;
}

using var pen = new SKPaint { IsAntialias=true, Color=SKColors.Magenta, Style=SKPaintStyle.Stroke, StrokeWidth=7 };
using var sprite = new SKBitmap(144,128);
using var brush = new SKCanvas(sprite);
brush.Translate(72,87);
var mob = new MonsterObject(2402);
bool Draw(Monster image, MirDirection dir, MirAction action, int index)
{
    mob.BaseImage=image;
    mob.Direction=dir;
    mob.Frame=FrameSet.DefaultMonster[action];
    mob.FrameIndex=index;
    mob.CurrentAction=action;
    mob.Dead=action is MirAction.Dead or MirAction.Die;
    brush.Clear(SKColors.Transparent);
    var matrix=brush.TotalMatrix;
    bool drawn=CreatureArt.TryDraw(brush,pen,mob);
    Check(brush.SaveCount==1 && brush.TotalMatrix.Equals(matrix) && pen.Color==SKColors.Magenta &&
        pen.Style==SKPaintStyle.Stroke && pen.StrokeCap==SKStrokeCap.Butt && pen.StrokeWidth==7,"Drawing state leak");
    return drawn;
}

mob.Name="Quartz";
Check(!Draw(Monster.Scarecrow,MirDirection.Left,MirAction.Standing,0),"Training dummy replaced");
mob.Name="Local";
Check(!Draw(Monster.Guard,MirDirection.Left,MirAction.Standing,0),"Guard replaced");
Check(!Draw(Monster.EvilMir,MirDirection.Left,MirAction.Standing,0),"Unknown species intercepted");
// Keep the original .Lib branch authoritative when a pack is installed.
string file=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".Lib");
try
{
    using(var writer=new BinaryWriter(File.Create(file)))
    {
        writer.Write(2); writer.Write(1); writer.Write(12);
        writer.Write((short)1); writer.Write((short)1); writer.Write(new byte[9]);
        using var bytes=new MemoryStream();
        using(var gzip=new GZipStream(bytes,CompressionLevel.Fastest,true)) gzip.Write(new byte[]{6,78,212,255});
        writer.Write((int)bytes.Length); writer.Write(bytes.ToArray());
    }
    mob.BodyLibrary=new MLibrary(file);
    Check(mob.BodyLibrary.HasReadableSample() && !Draw(Monster.Oma,MirDirection.Left,MirAction.Standing,0),"Library overridden");
}
finally { mob.BodyLibrary=null; File.Delete(file); }
int supported=0;
foreach(var image in Enum.GetValues<Monster>().Distinct())
{
    if(!Draw(image,MirDirection.DownRight,MirAction.Standing,0))
    {
        Check(!overworld.Contains(image),$"Missing regional species {image}");
        continue;
    }
    supported++;
    Check(sprite.Pixels.Count(p=>p.Alpha>128)>120,$"Empty {image}");
    foreach(var dir in Enum.GetValues<MirDirection>())
    {
        Draw(image,dir,MirAction.Standing,0);
        var standing=sprite.Bytes;
        foreach(var (action,index) in new[] {(MirAction.Walking,1),(MirAction.Struck,0),(MirAction.Attack1,3),(MirAction.Dead,0)})
        {
            Draw(image,dir,action,index);
            Check(!standing.SequenceEqual(sprite.Bytes),$"{image} {action} {dir} matches standing");
        }
        var dead=sprite.Bytes;
        Draw(image,dir,MirAction.Die,FrameSet.DefaultMonster[MirAction.Die].Count-1);
        Check(dead.SequenceEqual(sprite.Bytes),$"Death pops for {image} {dir}");
        Draw(image,dir,MirAction.Standing,0);
        Check(standing.SequenceEqual(sprite.Bytes),$"State leaked into {image} {dir}");
    }
}
Console.WriteLine($"Creature checks passed: {checks} ({supported} monster image IDs)");

RevivalTests.Run(args.FirstOrDefault());
if(args.Length==0)return;
Directory.CreateDirectory(args[0]);
using var labels=new SKPaint { Color=0xffbde6e1, IsAntialias=true, TextSize=15, TextAlign=SKTextAlign.Center };
using var panel=new SKPaint { IsAntialias=true };
void Sheet(string file,int cols,int rows,Func<int,int,string> render)
{
    const int w=155,h=160;
    using var sheet=new SKBitmap(w*cols,h*rows);
    using var canvas=new SKCanvas(sheet);
    canvas.Clear(0xff14232c);
    for(int y=0;y<rows;y++)
    for(int x=0;x<cols;x++)
    {
        string caption=render(x,y);
        canvas.Save();
        canvas.Translate(w*x+w/2f,h*y+110);
        if((x+y)%2==0)
        {
            panel.Color=0xff1b3039;
            canvas.DrawRect(-w/2f,-110,w,h,panel);
        }
        panel.Color=0xff0a1822;
        canvas.DrawOval(0,6,30,9,panel);
        canvas.DrawText(caption,0,39,labels);
        canvas.Scale(1.62f);
        panel.Color=SKColors.White;
        panel.FilterQuality=SKFilterQuality.High;
        canvas.DrawBitmap(sprite,-72,-87,panel);
        canvas.Restore();
    }
    using var png=sheet.Encode(SKEncodedImageFormat.Png,100);
    using var output=File.Create(Path.Combine(args[0],file+".png"));
    png.SaveTo(output);
}
Sheet("field",6,5,(x,y)=>{
    var image=overworld[x+6*y];
    Draw(image,MirDirection.DownRight,MirAction.Standing,0);
    return image.ToString();
});
Monster[] gallery=[Monster.Oma, Monster.HookingCat, Monster.ForestYeti, Monster.SpittingSpider, Monster.BugBat, Monster.TigerSnake];
(MirAction Action,int Frame)[] cycle=[
    (MirAction.Standing,0),(MirAction.Walking,1),(MirAction.Attack1,1),(MirAction.Attack1,3),
    (MirAction.Struck,0),(MirAction.Die,5),(MirAction.Dead,0)
];
Sheet("actions",cycle.Length,gallery.Length,(x,y)=>{
    var (action,frame)=cycle[x];
    Draw(gallery[y],MirDirection.DownRight,action,frame);
    return $"{action}  {frame}";
});
