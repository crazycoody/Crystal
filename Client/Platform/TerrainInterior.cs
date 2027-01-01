// SPDX-License-Identifier: MIT
using Client.MirObjects;
using SkiaSharp;

namespace Client;

internal sealed partial class TerrainArt
{
    bool indoor;

    // Jev's small shop, house and hall maps store the entire scene in object
    // sprites. Avoid scanning a large outdoor map on the render thread.
    internal static bool IsInterior(CellInfo[,] cells)
    {
        if (cells.GetLength(0)>64 || cells.GetLength(1)>64) return false;
        bool foreground=false;
        for (int x=0;x<cells.GetLength(0);x++)
        for (int y=0;y<cells.GetLength(1);y++)
        {
            var cell=cells[x,y];
            if (cell.MiddleImage>0 || ((x|y)%2==0 && (cell.BackImage&0x1fffffff)>0)) return false;
            foreground |= cell.FrontIndex>=0 && (cell.FrontImage&0x7fff)>0;
        }
        return foreground;
    }

    SKBitmap BuildInterior(CellInfo[,] cells, int left, int top)
    {
        bool Open(int x,int y) => (uint)x<cells.GetLength(0) && (uint)y<cells.GetLength(1) && !Solid(cells[x,y]);
        var image=new SKBitmap(Width,Height);
        using var drawing=new SKCanvas(image);
        c=drawing;
        drawing.Clear(0xff10171e);
        // Planks on walkable ground, raised furnishings only on solid cells.
        // Work in world coordinates for repeatable seams, knots and lamplight.
        for(int y=top;y<top+Side;y++)
        for(int x=left;x<left+Side;x++)
        {
            if(!Open(x,y)) continue;
            float u=(x-left)*W, v=(y-top)*H;
            Box(u,v,W,H,0xff432823);
            for(int row=0;row<3;row++)
            {
                var seed=Hash(x,3*y+row);
                float yy=v+row*11;
                uint tone=Mix(0xff834f35,0xffce9562,(int)(seed%134));
                Box(u,yy,W-1,row==2 ? 9 : 10,tone);
                Line(u+1,yy+1,u+46,yy+1,0x56ffd79a);
                Line(u+3,yy+7,u+23+seed%21,yy+6,0x4b582c22);
                Line(u+seed%16,yy+4,u+37,yy+4,0x26ffcc84);
                if(seed%4==1) Dot(u+12+seed%23,yy+5,4,1.4f,0x6841231e,1);
                Dot(u+3,yy+4,.8f,.8f,0xff532e20);
            }
            if(!Open(x,y-1)) Box(u,v,W,7,0x590e1018);
            if(!Open(x-1,y)) Box(u,v,5,H,0x460e1018);
            if(!Open(x+1,y)) Box(u+W-5,v,5,H,0x460e1018);
        }

        // Use enough overlap to include shelves, floor mats and light from the
        // next chunk. Decorations behind a player never change their hit area.
        for(int y=top-4;y<top+Side+6;y++)
        for(int x=left-3;x<left+Side+3;x++)
        {
            float u=(x-left)*W,v=(y-top)*H;
            var seed=Hash(x,y);
            if(Open(x,y))
            {
                if((x+2*y)%5==0 && (y+1)%4==0 && Open(x-1,y) && Open(x+1,y) &&
                    Open(x-1,y+1) && Open(x,y+1) && Open(x+1,y+1))
                    Mat(u+24,v+32);
                continue;
            }
            bool south=Open(x,y+1), north=Open(x,y-1);
            bool west=Open(x-1,y), east=Open(x+1,y);
            if(south && !north && !(east && west))
            {
                if (seed%5==0) Lattice(u,v+32);
                else Shelf(u,v+32,seed);
                continue;
            }
            if(!north && !south && !east && !west) continue;
            Box(u,v+3,W,29,0xff352225);
            Box(u+1,v+2,46,15,0xff75412f);
            Box(u+2,v+4,44,9,0xff92553b);
            Line(u+2,v+14,u+46,v+14,0xffdc9960,1.5f);
            Box(u+4,v+19,40,9,0xff582f27);
            if(north && !(south || east || west)) continue;
            if(seed%4==0) Crate(u+22,v+7,seed);
            else if(seed%4==1)
            {
                for(int n=0;n<3;n++)
                {
                    Box(u+9+n*3,v+6-n*4,24,5,0xff672e27);
                    Box(u+9+n*3,v+6-n*4,21,3,n==0 ? 0xffcb9b60 : 0xff386464);
                    Box(u+13+n*3,v+6-n*4,13,1,0xfff5d6a3);
                }
            }
            else
            {
                Jar(u+13,v+10,seed);
                Jar(u+30,v+11,seed+1);
            }
        }
        c.DrawBitmap(grain,0,0);
        c=null;
        return image;
    }

    void Lattice(float x,float y)
    {
        Box(x,y-70,48,70,0xff4c2922);
        Box(x+4,y-60,40,38,0xffc79559);
        Box(x+6,y-57,36,33,0xffe7c887);
        for(int n=0;n<4;n++)
        {
            Box(x+8+n*10,y-59,2,36,0xff6b3c27);
            Box(x+4,y-57+n*10,40,2,0xff6b3c27);
        }
        Box(x,y-67,48,4,0xffb47641);
        Box(x,y-22,48,3,0xffa15d31);
        Box(x+6,y-15,36,10,0xff713f2d);
        Glow(x+24,y-42,48,0x60ffd797);
    }

    void Shelf(float x,float y,uint seed)
    {
        Box(x,y-69,48,70,0xff392023);
        Box(x+3,y-61,42,55,0xff58352b);
        for(int row=0;row<3;row++)
        {
            float v=y-43+row*18;
            if((seed+row)%3==0)
            {
                for(int k=0;k<6;k++)
                {
                    uint spine=k%3==0 ? 0xff658782 : k%3==1 ? 0xffaf7042 : 0xff953e31;
                    Box(x+6+k*6,v-13+k%2,5,13,spine);
                    Box(x+7+k*6,v-10,3,4,0xffefd19a);
                }
            }
            else for(int k=0;k<3;k++) Jar(x+11+k*13,v,seed+(uint)k);
            Box(x+1,v,46,4,0xff45211c);
            Box(x+1,v,46,2,0xffb87542);
        }
        Box(x+2,y-66,3,63,0xff925334);
        Box(x,y-70,48,6,0xffac653d);
        Line(x+1,y-69,x+47,y-69,0xfff2be73);
        if(seed%2==0)
        {
            float u=x+5;
            Line(u,y-66,u,y-36,0xffd9974c);
            Dot(u,y-46,7,10,0xffc3351f);
            Dot(u,y-46,4,8,0xffff8029);
            Dot(u,y-46,2,6,0xffffd668);
            Box(u-5,y-56,10,2,0xffedb952);
            Box(u-5,y-37,10,2,0xffedb952);
            Line(u,y-35,u,y-27,0xffff932e,2);
            Glow(u,y-45,60,0xaaff8218);
            Glow(u+5,y+11,85,0x57ffad4e);
        }
    }

    void Jar(float x,float y,uint seed)
    {
        uint body=seed%3==0 ? 0xff80b0a4 : seed%3==1 ? 0xffd9b97d : 0xff9185aa;
        Dot(x+1,y,6,2,0x880d141e);
        Dot(x,y-5,5,6,body);
        Dot(x-2,y-7,1,2,0xaffff7dd);
        Box(x-3,y-12,6,3,0xffab5a30);
        Box(x-4,y-11,8,1,0xfff8cd85);
        Line(x-4,y-3,x+4,y-3,0xff753c34);
    }

    void Mat(float x,float y)
    {
        for(int i=-26;i<27;i+=4) Line(x-63,y+i,x+63,y+i,0xffdeb271,2);
        Box(x-59,y-28,118,56,0xff672427);
        Box(x-56,y-25,112,50,0xffd8a461);
        Box(x-54,y-23,108,46,0xff9b3830);
        Box(x-49,y-19,98,38,0xff80302c);
        for(int i=-1;i<=1;i++)
        {
            float u=x+32*i;
            Poly(0xffd69b57,[u-14,y,u,y-12,u+14,y,u,y+12]);
            Poly(0xff2e5456,[u-10,y,u,y-8,u+10,y,u,y+8]);
            Dot(u,y,3,2,0xffe7b363);
        }
    }
}
