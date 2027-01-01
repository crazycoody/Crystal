// SPDX-License-Identifier: MIT
using Client.MirObjects;
using SkiaSharp;
using static System.MathF;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MacTerrain")]

namespace Client;

// The original map is authoritative. These cached illustrations are only used
// by the portable floor renderer when ground imagery is unavailable.
internal sealed partial class TerrainArt : IDisposable
{
    const int Side=8, W=48, H=32, Width=Side*W, Height=Side*H;
    const int Margin=6, Span=Side+Margin*2;
    readonly Dictionary<(int,int),Chunk> cache = new();
    sealed class Chunk(SKBitmap image)
    {
        internal readonly SKBitmap Image=image;
        internal long Used;
    }
    readonly SKPaint paint = new() { IsAntialias=true, StrokeCap=SKStrokeCap.Round };
    readonly SKPaint smooth = new() { FilterQuality=SKFilterQuality.Low };
    readonly SKPath shape = new();
    readonly SKBitmap grain = new(Width,Height);
    readonly SKBitmap colors = new(Side+2,Side+2);
    readonly SKColor[] samples = new SKColor[(Side+2)*(Side+2)];
    readonly Tile[,] area = new Tile[Span,Span];
    readonly WeakReference<CellInfo[,]> source = new(null);
    SKBitmap preview;
    SKCanvas c;
    long frame;
    bool cave;
    int built;
    internal int ChunksBuilt => built;
    internal int Cached => cache.Count;

    internal TerrainArt()
    {
        var pixels=new SKColor[Width*Height];
        for(int i=0;i<pixels.Length;i++)
        {
            uint v=Hash(i,71);
            pixels[i]=new SKColor((v%2==0?0x00ffedc3u:0x0008111cu)|((v%18)<<24));
        }
        grain.Pixels=pixels;
    }

    void Clear()
    {
        foreach(var value in cache.Values) value.Image.Dispose();
        cache.Clear();
    }
    public void Dispose()
    {
        Clear();
        shape.Dispose();
        paint.Dispose();
        smooth.Dispose();
        grain.Dispose();
        colors.Dispose();
    }

    internal void Draw(SKCanvas target,CellInfo[,] cells,SKBitmap overview,LightSetting lighting,Point origin,int width,int height)
    {
        if (!source.TryGetTarget(out var current) || !ReferenceEquals(cells,current) ||
            !ReferenceEquals(preview,overview) || cave != (lighting==LightSetting.Night))
        {
            Clear();
            source.SetTarget(cells);
            indoor = IsInterior(cells);
            preview=overview;
            cave=lighting==LightSetting.Night;
        }

        frame++;
        int x0=(int)Floor(-origin.X/(float)Width), y0=(int)Floor(-origin.Y/(float)Height);
        int x1=(int)Ceiling((width-origin.X)/(float)Width), y1=(int)Ceiling((height-origin.Y)/(float)Height);
        for(int y=y0;y<y1;y++)
        for(int x=x0;x<x1;x++)
        {
            if (!cache.TryGetValue((x,y),out var chunk))
            {
                chunk=new Chunk(Build(cells,x*Side,y*Side));
                cache.Add((x,y),chunk);
                built++;
            }
            chunk.Used=frame;
            target.DrawBitmap(chunk.Image,x*Width+origin.X,y*Height+origin.Y);
        }

        // Retain a halo around the current viewport. A transition cannot keep
        // an entire map alive, even if the player crosses hundreds of cells.
        int limit=Math.Max(36,(x1-x0+2)*(y1-y0+2));
        while (cache.Count>limit)
        {
            var oldest=cache.MinBy(entry=>entry.Value.Used);
            oldest.Value.Image.Dispose();
            cache.Remove(oldest.Key);
        }
    }

    enum Kind { Void, Grass, Dirt, Road, Sand, Water, Rock, Cave, Town }
    readonly record struct Tile(Kind Type,uint Color,uint Seed,bool Blocked,bool Lamp);

    static uint Hash(int x,int y)
    {
        uint v=unchecked((uint)x*0xb5297a4d + (uint)y*0x68e31da4);
        v^=v>>13;
        v*=0x1b56c4e9;
        return v^(v>>16);
    }

    static bool Solid(CellInfo cell) => (cell.BackImage&0x20000000)!=0 || (cell.FrontImage&0x8000)!=0;
    static int Ground(CellInfo[,] cells,int x,int y) => cells[x&~1,y&~1].BackImage&0x1fffffff;
    static uint Mix(uint a,uint b,int weight)
    {
        uint n=(uint)Math.Clamp(weight,0,256);
        return 0xff000000 | ((((a&0xff00ff)*(256-n)+(b&0xff00ff)*n)>>8)&0xff00ff) |
            ((((a&0x00ff00)*(256-n)+(b&0x00ff00)*n)>>8)&0x00ff00);
    }

    Tile Read(CellInfo[,] cells,int x,int y)
    {
        int w=cells.GetLength(0), h=cells.GetLength(1);
        if((uint)x>=w || (uint)y>=h) return new(Kind.Void,0xff0b141c,0,true,false);
        var cell=cells[x,y];
        var block=cells[x&~1,y&~1];
        int ground=Ground(cells,x,y);
        bool solid=Solid(cell);
        bool classic=block.BackIndex==0;
        var sample=preview?.GetPixel((int)((x+.5)*preview.Width/w),(int)((y+.5)*preview.Height/h)) ?? SKColors.Transparent;
        uint hash=Hash(x,y);
        bool blue=sample.Blue>sample.Green+7 && sample.Blue>sample.Red+12;
        bool green=sample.Green>sample.Red+4;
        // Jev's classic tile bank uses a 2 by 2 base layer. The same bank
        // contains both sea (1801...) and inland brown cliffs (1851...).
        Kind type;
        if (solid && (cell.FishingCell || blue || classic && ground is >=1801 and <=1805)) type=Kind.Water;
        else if (cave || classic && ground is >=1901 and <=1955) type=Kind.Cave;
        else if (classic && ground is >=2301 and <=2349) type=Kind.Sand;
        else if (classic && ground is >=351 and <=355 or >=1851 and <=1855) type=Kind.Rock;
        else if (classic && ground is >=131 and <=144) type=Kind.Road;
        else if (classic && ground is >=301 and <=305) type=green&&!solid ? Kind.Grass : Kind.Road;
        else if (classic && ground is >=1 and <=5) type=Kind.Dirt;
        else if (green || classic && ground is >=951 and <=955 or >=1451 and <=1455 || sample.Alpha==0) type=Kind.Grass;
        else if (sample.Red>178 && sample.Green>145 && sample.Red>sample.Blue+35) type=Kind.Sand;
        else type=Kind.Dirt;

        // Some building fronts are stored on the clear row below the walls.
        // Confine the structure itself to blocked cells, never to that clear row.
        if (solid && type is Kind.Dirt or Kind.Road && BuiltUp(cells,x,y)) type=Kind.Town;
        uint color=type switch
        {
            Kind.Grass=>0xff506a40, Kind.Road=>0xff98866b, Kind.Dirt=>0xff937658,
            Kind.Sand=>0xffc89760, Kind.Cave=>solid?0xff13202du:0xff4b4650u, Kind.Rock=>0xff634e40,
            Kind.Water=>0xff126874, Kind.Town=>0xff3b3834, _=>0xff12202a
        };
        if (sample.Alpha>0 && sample.Red+sample.Green+sample.Blue>38)
            color=Mix(color,(uint)sample,type is Kind.Water or Kind.Cave ? 41:75);
        if (solid && type is Kind.Grass or Kind.Dirt) color=Mix(color,0xff132923,100);
        color=Mix(color,hash%2==0 ? 0xff221a1c : 0xfffde7bd,(int)(hash%17));
        return new(type,color,hash^Hash(cell.MiddleImage,(cell.FrontImage&32767)+cell.FrontIndex),
            solid,cell.Light is >0 and <10 || cell.DoorIndex>0);
    }

    static bool BuiltUp(CellInfo[,] cells,int x,int y)
    {
        int layers=0, clear=0;
        for(int i=Math.Max(0,x-2);i<=Math.Min(x+2,cells.GetLength(0)-1);i++)
        for(int j=Math.Max(0,y-1);j<=Math.Min(y+3,cells.GetLength(1)-1);j++)
        {
            var cell=cells[i,j];
            if (cell.DoorIndex>0 || Ground(cells,i,j) is >=131 and <=144 or >=301 and <=305) return true;
            if (!Solid(cell)) clear++;
            if (cell.FrontIndex>=0 && (cell.FrontImage&32767)>0) layers++;
        }
        return layers>=3 && clear>=4;
    }

    SKBitmap Build(CellInfo[,] cells,int left,int top)
    {
        if (indoor) return BuildInterior(cells, left, top);
        for(int y=0;y<Span;y++)
        for(int x=0;x<Span;x++)
        {
            var tile=Read(cells,left+x-Margin,top+y-Margin);
            area[x,y]=tile;
            if (x>=Margin-1 && x<=Margin+Side && y>=Margin-1 && y<=Margin+Side)
                samples[(y-Margin+1)*(Side+2)+x-Margin+1]=new SKColor(tile.Color);
        }
        colors.Pixels=samples;
        var image=new SKBitmap(Width,Height);
        using var drawing=new SKCanvas(image);
        c=drawing;
        c.DrawBitmap(colors,new SKRect(-W,-H,Width+W,Height+H),smooth);
        for(int y=Margin-1;y<=Margin+Side;y++)
        for(int x=Margin-1;x<=Margin+Side;x++)
        {
            float u=(x-Margin)*W+24,v=(y-Margin)*H+16;
            var tile=area[x,y];
            FloorDetail(x,y,u,v,tile);
        }
        // Overscan keeps shadows and the upper portions of objects from
        // vanishing or popping in when the camera crosses a chunk boundary.
        for(int y=Margin-2;y<=Margin+Side+3;y++)
        for(int x=Margin-4;x<=Margin+Side+1;x++)
        {
            float u=(x-Margin)*W+24,v=(y-Margin)*H+16;
            var tile=area[x,y];
            if (tile.Blocked) Obstacle(x,y,u,v,tile);
            if (tile.Lamp) Glow(u,v-10,56,0x8affb154);
        }
        c.DrawBitmap(grain,0,0);
        c=null;
        return image;
    }
}
