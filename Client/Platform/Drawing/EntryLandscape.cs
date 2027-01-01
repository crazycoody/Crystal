// SPDX-License-Identifier: MIT
using SkiaSharp;
using static System.MathF;

namespace Client.Platform.Drawing;

// The mountain scene is rasterized once per resolution, with no external artwork.
internal sealed partial class EntryArt
{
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

    void Landscape()
    {
        float width = w - PanelWidth, x = width*.48f, y = h*.31f;
        using var grad = SKShader.CreateLinearGradient(new SKPoint(0,0),new SKPoint(0,h),
            new SKColor[]{0xff081826,0xff235563,0xffa7b39c,0xff1c424a,0xff07161d},
            new float[]{0,.34f,.55f,.67f,1},SKShaderTileMode.Clamp);
        pen.Shader = grad;
        Box(0,0,w,h,Ivory);
        pen.Shader = null;
        var rng = new Random(915);
        float R() => rng.NextSingle();
        for (int i=0;i<180;i++) Oval(R()*width,R()*h*.38f,R()+.1f,.8f,0x99ffecca);
        Halo(x,y,230,0x88ffda9b);
        var sun = Math.Min(78, width*.125f);
        Oval(x,y,sun,sun,0xffffedbc);
        Oval(x,y,sun+12,sun+12,0x88ffebae,1);
        Oval(x,y,sun+26,sun+26,0x33ffebae,1);
        for(int i=0;i<60;i++)
        {
            float a = i*PI/30, l = sun + (i%5==0 ? 31:22);
            Line(x+Cos(a)*(sun+19),y+Sin(a)*(sun+19),x+Cos(a)*l,y+Sin(a)*l,0x99ffebae);
        }
        for (int row=0; row<4; row++)
        {
            using var ridge = new SKPath();
            ridge.MoveTo(-10,h*.59f);
            float noise=0;
            for (int i=-10;i<=width+20;i+=4)
            {
                noise = noise*.87f + (R()-.5f)*12;
                float d = Abs(i-x)/width;
                float level = h*(.43f+.045f*row - d*(.32f+.09f*row) + .038f*Sin(i*.025f+row*5) + .024f*Cos(i*.046f)) + noise;
                ridge.LineTo(i, Math.Min(h*.59f,level));
            }
            ridge.LineTo(width+20,h*.59f);
            canvas.DrawPath(ridge,Paint(new uint[]{0xff648787,0xff3d6b73,0xff214d58,0xff123744}[row]));
        }
        for(int i=0;i<460;i++)
        {
            float a=R(), sx=R()*width, sy=h*(.59f+.34f*a*a);
            Line(sx,sy,sx+R()*42,sy,Abs(sx-x)<R()*110 ? 0x65ffe6acu : 0x32599798u);
        }
        for(int side=0;side<2;side++)
        {
            float edge = side==0 ? 0:width;
            int sign = side==0 ? 1:-1;
            Poly(0xff0a202a, edge,h*.53f,edge+sign*width*.31f,h*.69f,
                edge+sign*width*.25f,h*.76f,edge,h*.86f);
            for(int i=0;i<27;i++)
            {
                float u=i/27f, px=edge+sign*width*u*.32f, py=h*(.55f+.145f*u)+R()*15;
                Poly(0xff0a202a,edge,py-10,px+sign*36,py+16,edge,h*.82f);
                float tree=(1-u)*(80+R()*190);
                for(int k=1;k<=8;k++)
                {
                    float cy=py-tree+k*tree*.104f,b=tree*.016f*(k+1);
                    Poly(0xff0a202a,px,cy-tree*.2f,px-b,cy+tree*.09f,px+b,cy+tree*.09f);
                }
            }
        }
        Poly(0xff06151c,0,h*.78f,x-82,h*.73f,x+98,h*.73f,width+10,h*.84f,width+10,h,0,h);
        Text("C R Y S T A L",x,h*.866f,Math.Min(41,width/15),Ivory,true);
        Text("M I R    I I",x,h*.916f,14,Gold,true);
    }
}
