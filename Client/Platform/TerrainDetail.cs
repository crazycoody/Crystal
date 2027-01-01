// SPDX-License-Identifier: MIT
using SkiaSharp;
using static System.MathF;

namespace Client;

internal sealed partial class TerrainArt
{
    SKPaint Ink(uint color,float width=0)
    {
        paint.Style=width==0 ? SKPaintStyle.Fill : SKPaintStyle.Stroke;
        paint.StrokeWidth=width;
        paint.Color=color;
        return paint;
    }
    void Box(float x,float y,float w,float h,uint color,float r=0)
    {
        if (r>0) c.DrawRoundRect(new SKRect(x,y,x+w,y+h),r,r,Ink(color));
        else c.DrawRect(x,y,w,h,Ink(color));
    }
    void Dot(float x,float y,float w,float h,uint color,float line=0) => c.DrawOval(x,y,w,h,Ink(color,line));
    void Line(float x,float y,float u,float v,uint color,float line=1) => c.DrawLine(x,y,u,v,Ink(color,line));
    void Poly(uint color,ReadOnlySpan<float> points)
    {
        shape.Rewind();
        shape.MoveTo(points[0],points[1]);
        for(int i=2;i<points.Length;i+=2) shape.LineTo(points[i],points[i+1]);
        shape.Close();
        c.DrawPath(shape,Ink(color));
    }
    void Glow(float x,float y,float size,uint color)
    {
        using var shader=SKShader.CreateRadialGradient(new SKPoint(x,y),size,
            new SKColor[]{color,color&0xffffff},SKShaderTileMode.Clamp);
        paint.Shader=shader;
        Dot(x,y,size,size,0xffffffff);
        paint.Shader=null;
    }

    void FloorDetail(int i,int j,float x,float y,Tile tile)
    {
        uint h=tile.Seed;
        switch(tile.Type)
        {
            case Kind.Void: return;
            case Kind.Water:
                Water(i,j,x,y,h);
                return;
            case Kind.Road:
                for(int row=0;row<2;row++)
                for(int a=0;a<2;a++)
                {
                    uint stone=Hash((int)h,row*2+a);
                    float u=x-24+a*24+row*8,v=y-16+row*16;
                    Box(u,v,23,15,0x441b2022,3);
                    Box(u+1,v,22,13,(stone%2==0 ? 0x6eb89e7cu : 0x679b866e),3);
                    Line(u+3,v+1,u+18,v+1,0x71edce96);
                    if(stone%6==1) Line(u+15,v+1,u+11,v+5,0x573b3130);
                }
                break;
            case Kind.Sand:
                if(h%3!=0)
                {
                    float u=x-9+h%17,v=y-8+(h>>6)%16;
                    for(int k=0;k<3;k++)
                    {
                        float a=u-16+k*3,b=v+k*3;
                        Line(a,b,a+24-k*4,b-4,0x51905533,1.4f);
                        Line(a+2,b-.9f,a+19-k*4,b-4,0x7cffe1a4);
                    }
                }
                break;
            case Kind.Cave:
                if(h%4==0)
                {
                    Line(x-14,y+6,x-6,y-4,0x72201d2d,1.5f);
                    Line(x-6,y-4,x+5,y-3,0x72201d2d,1.5f);
                    Line(x+5,y-3,x+11,y-9,0x72201d2d);
                }
                break;
        }
        if(tile.Blocked) return;
        for(int a=0;a<7;a++)
        {
            uint seed=Hash((int)h,a*31);
            float u=x-23+seed%46,v=y-15+(seed>>7)%31;
            if(tile.Type==Kind.Grass && seed%3==0 || tile.Type==Kind.Dirt && seed%14==0)
            {
                Dot(u,v,4,1.4f,0x5530331f);
                for(int k=-1;k<=1;k++)
                {
                    float length=3+(seed>>(k+5))%5;
                    Line(u+k,v,u+k*3+1,v-length,k<0?0xbaafba5d:0xa72c592b,1.5f);
                }
                if (seed%27==0) Dot(u,v-6,1.7f,1.3f,0xfff4ba59);
            }
            else
            {
                Dot(u,v,1+seed%3,.9f,0x56362c24);
                Line(u-1,v-1,u+1,v-1,tile.Type==Kind.Cave ? 0x506c8299u:0x5be9d59c);
            }
        }
    }

    void Water(int i,int j,float x,float y,uint h)
    {
        Box(x-24,y-16,48,32,0x6f095a71);
        for(int a=0;a<6;a++)
        {
            uint seed=Hash((int)h,a);
            float u=x-21+seed%36,v=y-15+(seed>>5)%30;
            Line(u,v,u+5+seed%9,v-1,seed%3==0 ? 0x72213f57u:0x6499dfd8,1.3f);
        }
        if(h%8==0)
        {
            Dot(x,y,14,4,0x9a8bdbc9,.9f);
            Dot(x,y,8,2,0x9878cfc5,.8f);
        }
        for(int k=0;k<4;k++)
        {
            int dx=(k%2==0 ? k-1 : 0),dy=(k%2==1 ? k-2 : 0);
            if(area[i+dx,j+dy].Type==Kind.Water) continue;
            float u=x+dx*24,v=y+dy*16;
            for(int a=-4;a<=4;a++)
            {
                uint seed=Hash((int)h,a);
                float px=u+a*dy*5.5f-dx*(seed%4),py=v+a*dx*3.5f-dy*(seed%3);
                Dot(px,py,6,4,0x9d4bb3a5);
                Dot(px+dx,py+dy,4,2.7f,0xd9c8ede0);
                Dot(px+dx*3,py+dy*3,4,2,0xc6967543);
                if(seed%9==1)
                    for(int r=-1;r<=1;r++) Line(px+r,py,px+4*r,py-7-seed%7,0xffa8b65c,1.4f);
            }
        }
    }

    void Obstacle(int i,int j,float x,float y,Tile tile)
    {
        uint h=tile.Seed;
        switch(tile.Type)
        {
            case Kind.Void:
            case Kind.Water: return;
            case Kind.Town: Town(i,j,x,y,h); return;
            case Kind.Grass:
            case Kind.Dirt:
                if(h%4!=0) { Tree(x,y,h); return; }
                break;
        }
        bool caveWall=tile.Type==Kind.Cave;
        uint body=caveWall ? 0xff253241u : tile.Type switch
        {
            Kind.Sand=>0xffad6238, Kind.Rock=>0xff764a37, _=>0xff53583b
        };
        int adjacent=0;
        for(int a=-1;a<=1;a++)
        for(int b=-1;b<=1;b++)
            if(area[i+a,j+b].Blocked && area[i+a,j+b].Type!=Kind.Water) adjacent++;
        // Keep cliff interiors in shadow. Only the exposed edge gets a lit face.
        if (adjacent==9)
        {
            uint deep=Mix(body,0xff080e17,caveWall ? 144:83);
            Poly(deep,[x-28,y-19,x+29,y-17,x+25,y+17,x-25,y+18]);
            if (h%3==0)
                Poly(Mix(deep,body,100),[x-23,y-16,x-7,y-6,x+6,y-14,x-3,y+12,x-16,y+13]);
            if (h%5==0) Line(x-16,y+5,x+8,y-8,0x38071117,1.6f);
            return;
        }
        float summit=(h>>6)%27-13f;
        float cut=(h>>10)%13-6f;
        float height=14+h%17;
        if(area[i,j-1].Blocked) height+=9;
        float peak=y-height;
        x+=(h>>15)%9-4f;
        body=Mix(body,h%2==0 ? 0xff0a0e19 : 0xffd9bf97,(int)(h>>11)%39);
        uint shade=Mix(body,0xff060d18,116);
        uint top=Mix(body,caveWall ? 0xff789196 : 0xffefc885,96);
        Dot(x+8,y+7,28,10,0x640e1620);
        Poly(shade,[x-25,y+5,x-26,peak+11,x+summit,peak,x+19,peak+8,x+27,peak+18,x+23,y+8,x+5,y+14,x-15,y+10]);
        Poly(body,[x-24,y+4,x-26,peak+11,x+summit,peak,x+4+cut,peak+12,x+8+cut,y+9,x-16,y+8]);
        Poly(top,[x-26,peak+11,x+summit,peak,x+19,peak+8,x+4+cut,peak+12,x-13,peak+16]);
        Line(x-25,peak+10,x+summit,peak,caveWall?0xff6a8795:0xffc69969,1.3f);
        if(h%2==0)
            Poly(shade,[x-21,peak+15,x-14,y+2,x-9,y-6,x-4,y+9,x-16,y+9]);
        if (caveWall && h%7==2)
        {
            Glow(x,y-11,39,0x9c48e8de);
            for(int a=-1;a<=1;a++)
            {
                float u=x+a*7,v=y-12-(a==0 ? 11 : 0)-Hash(a,(int)h)%13;
                Poly(0xff147980,[u-5,y,u+5*a,v,u+4,y]);
                Poly(0xff81e3ca,[u-5,y,u+5*a,v,u,y]);
                Line(u-4,y-5,u+5*a,v,0xffbffff1);
            }
        }
        else if (caveWall)
        {
            float u=x+12-h%23,v=y-14-(h>>8)%19;
            Poly(0xff131e2f,[u-7,y+8,u,v,u+7,y+11]);
            Poly(0xff38485c,[u-7,y+8,u,v,u-1,y+8]);
            Line(u-6,y+5,u,v,0xff5b7182,.8f);
        }
        else
        {
            Line(x-18,peak+18,x+3+cut,peak+15,0x6fdfad67);
            Line(x-17,peak+20,x+4+cut,peak+18,0x610a1315);
        }
        if(h%2!=0)
        {
            float b=x+cut*2;
            Poly(shade,[b+1,y+5,b+8,y-7,b+17,y-4,b+21,y+4,b+16,y+10]);
            Poly(top,[b+1,y+5,b+8,y-7,b+17,y-4,b+12,y+2]);
        }
    }

    void Tree(float x,float y,uint h)
    {
        float u=x+(int)(h%11)-5,v=y+5;
        Dot(u+11,v+4,32,11,0x8715261b);
        Line(u,v,u-3,v-46,0xff342721,9);
        Line(u-3,v-4,u-5,v-41,0xff96603c,2);
        if(h%3==1)
        {
            for(int a=0;a<4;a++)
            {
                float z=v-9-12*a,r=30-5*a;
                Poly(0xff103b35,[u-r,z-3,u-r*.34f,z-18,u,z-34,u+r,z-3,u+r*.4f,z-5,u+2,z+2]);
                Poly(0xff2c6445,[u-r,z-3,u-r*.34f,z-18,u,z-34,u+2,z-16,u-7,z-7,u-9,z-10]);
                Line(u-r,z-3,u-r*.34f,z-18,0xff84a454,1.6f);
            }
            return;
        }
        uint leaf=h%6==0 ? 0xff858937 : 0xff417041;
        for(int a=0;a<8;a++)
        {
            uint seed=Hash((int)h,a);
            float cx=u+seed%38-19,cy=v-23-a*4+(seed>>8)%7,r=13+seed%6;
            Dot(cx+2,cy+2,r,r*.81f,0xff1a412b);
            Dot(cx,cy-2,r-1,r*.74f,leaf);
            Dot(cx-4,cy-6,r*.64f,r*.37f,Mix(leaf,0xffbad857,98));
            Dot(cx-8,cy-9,4,2.3f,0xbfc0ce65);
        }
    }

    void Town(int i,int j,float x,float y,uint h)
    {
        bool Facade(int k) => area[k,j].Type==Kind.Town && !area[k,j+1].Blocked;
        void Rampart()
        {
            bool cap=area[i,j-1].Type!=Kind.Town;
            bool front=area[i,j+1].Type!=Kind.Town;
            if(front) Dot(x+6,y+13,28,6,0x622c251f);
            Box(x-24,y-17,48,33,0xff252e2e);
            for(int row=0;row<3;row++)
            {
                uint seed=Hash(row,(int)h);
                float level=y-16+row*10;
                uint tone=Mix(0xff4f594f,0xffada784,(int)(seed%100));
                float cut=x-16+row%2*18+seed%10;
                Box(x-24,level,48,9,tone);
                Line(x-24,level,x+23,level,0xff91917c);
                Line(cut,level,cut,level+9,0xff363d39,2);
                if (seed%5==0) Line(cut+3,level+2,cut+6,level+5,0x88413833,1);
            }
            if (cap || front)
            {
                Box(x-24,y-20,48,6,0xff393e3a);
                Box(x-24,y-22,48,5,0xff877e69);
                Line(x-24,y-22,x+23,y-22,0xffc5b390);
                if(h%3==1)
                {
                    Box(x-9,y-32,18,10,0xff544d45,1);
                    Box(x-11,y-33,22,4,0xffa49a79,1);
                    Poly(0xff9c4134,[x-6,y-24,x+6,y-24,x+6,y-1,x,y+4,x-6,y-1]);
                    Line(x,y-16,x,y-8,0xffedc485,2);
                }
            }
            if (h%3==0)
            {
                for(int a=0;a<4;a++)
                {
                    float u=x+9-a*4;
                    Line(u,y-15,u-2,y-6+Hash(a,(int)h)%12,0xff354632,2);
                    Dot(u,y-11,4,2.5f,0xff708144);
                }
            }
        }
        if(!Facade(i)) { Rampart(); return; }
        // Up to four adjacent bases share one continuous eave. Use the
        // absolute cell index so the same roof is drawn by neighboring chunks.
        int column=(i-Margin)&3;
        if(column>0 && Facade(i-1)) return;
        int n=1;
        while(column+n<4 && Facade(i+n)) n++;
        if(n==1)
        {
            if (area[i,j-1].Type==Kind.Town || area[i-1,j].Type==Kind.Town || area[i+1,j].Type==Kind.Town)
                Rampart();
            else if (h%3==1) Tree(x,y,h);
            else Crate(x,y,h);
            return;
        }
        if (n==2 && !area[i,j-1].Blocked)
        {
            // A short shopfront with no building behind it becomes a low market stall.
            Dot(x+29,y+6,48,10,0x6f251e1c);
            Box(x-16,y-15,78,23,0xff643921);
            Box(x-13,y-10,72,15,0xff985936);
            for(int a=0;a<6;a++)
            {
                float u=x-11+a*12;
                Line(u,y-9,u,y+4,0xff542d21);
                Dot(u+3,y-11,4,3,a%2==0?0xffcf8434:0xffe3bb5f);
            }
            Line(x-12,y-21,x-12,y-9,0xff492e21,4);
            Line(x+59,y-21,x+59,y-9,0xff492e21,4);
            for(int k=0;k<9;k++)
            {
                float u=x-21+k*10;
                uint fill=k%2==0 ? h%2==0 ? 0xffa2392au:0xff2c6e6cu : 0xffd9ae73;
                Poly(fill,[u,y-24,u+4,y-38,u+14,y-38,u+10,y-24]);
                Box(u,y-26,10,6,fill,2);
            }
            Line(x-17,y-38,x+73,y-38,0xffe6c483,2);
            return;
        }
        float l=x-23,r=l+48*n-2,v=y+10;
        uint tiles=h%3==0 ? 0xff864537 : 0xff355561;
        Box(l+6,v-4,r-l+7,9,0x871a1616,4);
        Box(l,v-39,r-l,39,0xff4d3029);
        Box(l,v-5,r-l,6,0xff93866e);
        for(int a=0;a<n;a++)
        {
            float u=l+48*a+5;
            Box(u,v-33,35,24,0xff231c1e);
            Box(u+3,v-29,29,16,0xffca8845);
            for(int b=0;b<6;b++) Box(u+4+b*5,v-30,2,17,0xff60352b);
            Line(u+2,v-21,u+33,v-21,0xff703728,2);
            Box(u-7,v-39,6,35,0xff932f21);
            Line(u-6,v-37,u-6,v-6,0xffd87543);
        }
        Poly(0xff171f29,[l-8,v-25,l+8,v-57,r-8,v-57,r+8,v-25,r,v-22,l,v-22]);
        for(int a=0;a<4;a++)
        {
            float u=l+9-a*4,b=r-9+a*4,t=v-56+a*7;
            Box(u,t,b-u,7,tiles);
            Line(u,t+6,b,t+6,0xff1a2c35,2);
            for(float q=u;q<b;q+=9) Line(q,t,q-1,t+4,0x7286a1a2);
        }
        Line(l+3,v-58,r-3,v-58,0xffc49a61,3);
        Line(l-9,v-34,l,v-26,0xffe7bb74,2);
        Line(r+9,v-34,r,v-26,0xffe7bb74,2);
        float lamp=l+4;
        Glow(lamp,v-14,24,0x95ff8723);
        Dot(lamp,v-15,5,7,0xffef481f);
        Box(lamp-3,v-10,6,2,0xffebc872);
        Line(lamp,v-9,lamp,v-4,0xffe2ad39);
    }

    void Crate(float x,float y,uint h)
    {
        float u=x-15,v=y+9;
        Dot(x+3,y+7,22,7,0x82131818);
        Box(u,v-22,32,22,0xff683c26);
        Box(u+2,v-21,23,19,0xffa86936);
        Poly(0xffc79656,[u,v-22,u+7,v-29,u+32,v-29,u+25,v-22]);
        Line(u+2,v-2,u+22,v-20,0xffd89a51,2);
        Line(u+4,v-21,u+4,v,0xff45332a,2);
        Line(u+22,v-21,u+22,v,0xff45332a,2);
        if(h%2==0) Dot(x+7,v-25,5,3,0xffb54729);
    }
}
