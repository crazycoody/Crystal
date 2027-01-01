// SPDX-License-Identifier: MIT
using SkiaSharp;
using static System.MathF;

namespace Client.Platform.Graphics;

// Anchored in map pixels. All phases use the elapsed event time so scrolling,
// skipped draws and an offscreen actor can't restart or desynchronise the effect.
internal static class RevivalArt
{
    private static readonly SKColor Jade = 0xff48efc5, Mint = 0xffc2fff0,
        Amber = 0xffffbd46, Gold = 0xffffedac, White = 0xfffffff3;

    private static float Ease(float t)
    {
        t = Math.Clamp(t,0,1);
        return t*t*(3-2*t);
    }

    internal static void Draw(SKCanvas canvas, float x, float y, long elapsed)
    {
        if (elapsed <= 0 || elapsed >= 2000) return;
        float t = elapsed / 2000f;
        float energy = Ease(t/.09f) * Ease((1-t)/.36f);
        float bloom = Ease((t-.08f)/.22f) * Ease((.77f-t)/.37f);
        float opening = 1-Pow(1-Ease(t/.36f),2);
        using var pen = new SKPaint { IsAntialias=true, BlendMode=SKBlendMode.Screen, StrokeCap=SKStrokeCap.Round };
        using var path = new SKPath();
        using var cool = Halo(Jade);
        using var warm = Halo(Amber);
        int saved = canvas.Save();
        try
        {
            canvas.Translate(x,y);
            Glow(0,0,42+25*opening,17+12*opening,.54f,cool);
            Glow(0,-4,31,14,.32f+bloom*.36f,warm);
            Ground();
            // Separate the side shafts to keep the face and torso visible.
            for (int side=-1;side<=1;side+=2)
            {
                float h = 23+31*opening+15*bloom;
                float dx = side*(16+5*opening);
                Glow(dx,-h*.61f,12,h*.79f,.46f*bloom,cool);
                Glow(dx,-h*.38f,2.3f,h*.64f,.71f*bloom,warm);
                Glow(side*9,-12,5,27,.28f+bloom*.1f,cool);
            }
            Motes();
            Lotus();
        }
        finally { canvas.RestoreToCount(saved); }

        static SKShader Halo(SKColor tint) => SKShader.CreateRadialGradient(SKPoint.Empty,1,
            [tint,tint.WithAlpha(105),tint.WithAlpha(0)], [0,.36f,1],SKShaderTileMode.Clamp);

        void Paint(SKColor color,float intensity,float stroke=0)
        {
            pen.Style=stroke==0 ? SKPaintStyle.Fill : SKPaintStyle.Stroke;
            pen.StrokeWidth=stroke;
            pen.Color=color.WithAlpha((byte)Round(255*Math.Clamp(energy*intensity,0,1)));
        }

        void Glow(float px,float py,float rx,float ry,float strength,SKShader shader)
        {
            if (strength*energy<.003f) return;
            int state=canvas.Save();
            canvas.Translate(px,py);
            canvas.Scale(rx,ry);
            Paint(White,strength);
            pen.Shader=shader;
            canvas.DrawCircle(0,0,1,pen);
            pen.Shader=null;
            canvas.RestoreToCount(state);
        }

        void Star(float px,float py,float radius,float strength,SKColor color)
        {
            path.Rewind();
            path.MoveTo(px,py-radius*1.6f);
            path.QuadTo(px+.15f*radius,py,px+radius,py);
            path.QuadTo(px+.15f*radius,py,px,py+radius*1.6f);
            path.QuadTo(px-.15f*radius,py,px-radius,py);
            path.QuadTo(px-.15f*radius,py,px,py-radius*1.6f);
            path.Close();
            Paint(color,strength);
            canvas.DrawPath(path,pen);
        }

        void Ground()
        {
            float radius=10+opening*29+7*t;
            float drift=t*91;
            int state=canvas.Save();
            canvas.Scale(1,.43f);
            Paint(Jade,.54f,1.8f);
            canvas.DrawCircle(0,0,radius,pen);
            Paint(Gold,.7f,1.5f);
            canvas.DrawCircle(0,0,radius*.73f,pen);
            var orbit=SKRect.Create(-radius-4,-radius-4,2*radius+8,2*radius+8);
            for(int i=0;i<8;i++)
            {
                Paint(i%2==0?Gold:Mint,.86f,1.8f);
                canvas.DrawArc(orbit,drift+45*i,29,false,pen);
            }
            canvas.RotateDegrees(-drift*.67f);
            for(int i=0;i<12;i++)
            {
                float r=radius*.7f;
                path.Rewind();
                path.MoveTo(0,-r);
                path.QuadTo(-r*.4f,-r*.57f,0,-r*.18f);
                path.QuadTo(r*.4f,-r*.57f,0,-r);
                Paint(Mint,.52f,1.25f);
                canvas.DrawPath(path,pen);
                Paint(Gold,.94f,1.45f);
                canvas.DrawLine(0,-radius*.8f,0,-radius*.93f,pen);
                canvas.RotateDegrees(30);
            }
            canvas.RestoreToCount(state);
            for(int i=0;i<4;i++)
            {
                float a=(drift+90*i)*PI/180;
                float px=Cos(a)*(radius+4), py=Sin(a)*(radius+4)*.43f;
                Glow(px,py,9,8,.84f,warm);
                Star(px,py,3.1f,.97f,White);
            }
        }

        void Motes()
        {
            for(int i=0;i<38;i++)
            {
                // Each mote has its own launch delay, lifespan and helical path.
                float time=(t-(i*17%41)*.013f)/(.39f+(i%7)*.037f);
                if (time<=0 || time>=1) continue;
                float alpha=Sin(PI*time);
                float a=i*2.39996f+time*4.6f;
                float radius=(23+(i%5)*5)*(1-.48f*time);
                float px=Cos(a)*radius;
                float py=Sin(a)*radius*.4f-(62+(i%6)*8)*time;
                bool bright=i%3==0;
                var color=bright?Gold:Mint;
                Paint(color,alpha*.55f,1.1f);
                canvas.DrawLine(px,py,px+Sin(a)*radius*.16f,py+3.4f,pen);
                Glow(px,py,bright?7:4,bright?8:6,.51f*alpha,bright?warm:cool);
                if (bright) Star(px,py,2.9f,alpha,White);
                else
                {
                    Paint(color,alpha);
                    canvas.DrawCircle(px,py,1.25f,pen);
                }
            }
        }

        void Lotus()
        {
            float open=Ease((t-.20f)/.31f);
            float alpha=Ease((t-.12f)/.18f)*Ease((.9f-t)/.30f);
            if (alpha<=0) return;
            int state=canvas.Save();
            canvas.Translate(0,-46-21*Ease((t-.12f)/.42f)-13*t);
            Glow(0,-6,30,19,alpha*.48f,cool);
            Glow(0,-9,13,13,alpha*.75f,warm);
            for(int i=-2;i<=2;i++)
            {
                int layer=canvas.Save();
                canvas.RotateDegrees(i*(12+26*open));
                float h=(14+open*8)-Abs(i)*2;
                path.Rewind();
                path.MoveTo(0,0);
                path.QuadTo(-7,-h*.5f,0,-h);
                path.QuadTo(7,-h*.5f,0,0);
                Paint(i==0?Amber:Jade,.48f*alpha);
                canvas.DrawPath(path,pen);
                Paint(i==0?Gold:Mint,.96f*alpha,1.1f);
                canvas.DrawPath(path,pen);
                canvas.RestoreToCount(layer);
            }
            Star(0,-8,5.5f*alpha,alpha,White);
            canvas.RestoreToCount(state);
        }
    }
}
