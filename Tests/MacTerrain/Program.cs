// SPDX-License-Identifier: GPL-3.0-only
using System.Diagnostics;
using System.Drawing;
using Client;
using Client.MirObjects;
using SkiaSharp;

const int W=1024,H=768;
using var layer=new TerrainArt();
using var screen=new SKBitmap(W,H);
using var canvas=new SKCanvas(screen);
var output=args.Length>0 ? args[0] : "Build/terrain";
var database=args.Length>1 ? args[1] : "../Crystal.Database/Jev";
Directory.CreateDirectory(output);
int checks=0;
void Check(bool value,string why)
{
    if(!value) throw new InvalidOperationException(why);
    checks++;
}
void Snapshot(string name)
{
    using var bytes=screen.Encode(SKEncodedImageFormat.Png,95);
    using var stream=File.Create(Path.Combine(output,name+".png"));
    bytes.SaveTo(stream);
}

void Verify(CellInfo[,] cells,SKBitmap overview,LightSetting light,int x,int y,string name)
{
    Point origin=new(480-x*48,352-y*32);
    void Draw(int dx=0,int dy=0) =>
        layer.Draw(canvas,cells,overview,light,new Point(origin.X+dx,origin.Y+dy),W,H);
    var timer=Stopwatch.StartNew();
    Draw();
    double initial=timer.Elapsed.TotalMilliseconds;
    var first=screen.Bytes;
    Snapshot(name);
    Check(screen.Pixels.All(p=>p.Alpha==255),"Transparent floor");
    Check(screen.Pixels.Distinct().Take(250).Count()==250,"Missing ground details");
    Draw(-15,-9);
    var shifted=screen.Bytes;
    for(int j=0;j<H-9;j++)
        Check(first.AsSpan(((j+9)*W+15)*4,(W-15)*4).SequenceEqual(shifted.AsSpan(j*W*4,(W-15)*4)),"Subtile scroll altered terrain");
    int start=layer.ChunksBuilt;
    double[] times=new double[96];
    for(int i=0;i<times.Length;i++)
    {
        timer.Restart();
        Draw(-16*i,-10*i);
        times[i]=timer.Elapsed.TotalMilliseconds;
    }
    Array.Sort(times);
    Console.WriteLine($"{name}  cold {initial:F2}ms  median {times[48]:F2}ms  p95 {times[91]:F2}ms  max {times[^1]:F2}ms  chunks +{layer.ChunksBuilt-start}  cached {layer.Cached}");
    Check(layer.Cached<=36,"Unbounded chunk cache");
    Draw();
    Check(first.SequenceEqual(screen.Bytes),"Rebuilt chunk differs after scrolling back");
    int before=layer.ChunksBuilt;
    Draw();
    Check(layer.ChunksBuilt==before,"Rebuilt stationary view");
}

var sample=new CellInfo[54,53];
for(int x=0;x<54;x++)
for(int y=0;y<53;y++)
    sample[x,y]=new CellInfo{BackImage=1451+(x+y)%5,FrontImage=(x+y)%9==0?0x8000:0};
int[] originals=sample.Cast<CellInfo>().Select(i=>i.FrontImage).ToArray();
Verify(sample,null,LightSetting.Normal,25,23,"fallback");
Check(originals.SequenceEqual(sample.Cast<CellInfo>().Select(i=>i.FrontImage)),"Collision changed");
if(!Directory.Exists(database))
{
    Console.WriteLine("Synthetic map passed. Supply the Jev directory as the second argument for regional previews.");
    return;
}
void Region(string file,int id,int x,int y,string name,LightSetting lights=LightSetting.Normal)
{
    var map=new MapReader(Path.Combine(database,"Maps",file+".map"),false);
    using var bitmap=SKBitmap.Decode(Path.Combine(database,"Envir","Previews","Minimaps",id+".bmp"));
    Check(bitmap!=null,"Missing map preview");
    Verify(map.MapCells,bitmap,lights,x,y,name);
}
Region("0",101,288,616,"town");
Region("2",105,500,485,"valley");
Region("3",106,308,105,"desert");
Region("D001",1,114,30,"cave",LightSetting.Night);
Region("0",101,354,30,"coast");
Region("1",102,96,30,"woods");
var store = new MapReader(Path.Combine(database,"Maps","0141.map"),false);
Check(TerrainArt.IsInterior(store.MapCells),"Room with foreground art only");
Check(!TerrainArt.IsInterior(sample),"Small outdoor map classified as an interior");
var before = store.MapCells.Cast<CellInfo>().Select(c => (c.FrontImage, c.BackImage)).ToArray();
Verify(store.MapCells,null,LightSetting.Normal,8,11,"grocer");
Check(before.SequenceEqual(store.MapCells.Cast<CellInfo>().Select(c => (c.FrontImage, c.BackImage))),
    "Interior decoration changed the grid");
Check(!TerrainArt.IsInterior(new CellInfo[128,128]), "Large outdoor map scanned");
if (args.Length>2)
{
    using var audit = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(args[2]));
    int rooms = 0;
    foreach(var record in audit.RootElement.EnumerateArray())
    {
        var tiles = record.GetProperty("Tiles");
        if(tiles.GetProperty("Width").GetInt32()>64 || tiles.GetProperty("Height").GetInt32()>64) continue;
        var file = record.GetProperty("File").GetString();
        bool expected = tiles.GetProperty("Back").GetInt32()==0 && tiles.GetProperty("Middle").GetInt32()==0 &&
            tiles.GetProperty("Front").GetInt32()>0;
        var cells = new MapReader(Path.Combine(database,"Maps",file),false).MapCells;
        Check(TerrainArt.IsInterior(cells)==expected, "Interior classification "+file);
        if (!expected) continue;
        rooms++;
        canvas.Clear(SKColors.Transparent);
        layer.Draw(canvas,cells,null,LightSetting.Normal,new Point(W/2-cells.GetLength(0)*24,H/2-cells.GetLength(1)*16),W,H);
        Check(screen.Pixels.Distinct().Take(100).Count()==100,"Missing room detail "+file);
    }
    Console.WriteLine($"Room render pass: {rooms} object-only maps");
}
Console.WriteLine($"Terrain checks passed: {checks}");
