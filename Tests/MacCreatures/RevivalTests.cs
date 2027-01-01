// SPDX-License-Identifier: GPL-3.0-only
using Client.Platform.Drawing;
using Client.Platform.Graphics;
using SkiaSharp;

internal static class RevivalTests
{
    internal static void Run(string folder)
    {
        using var image=new SKBitmap(192,176);
        using var canvas=new SKCanvas(image);
        canvas.Translate(2,3);
        int checks=0;
        void Check(bool ok,string message)
        {
            if (!ok) throw new InvalidOperationException(message);
            checks++;
        }

        long Frame(long time,float x=94,float y=124)
        {
            int depth=canvas.SaveCount;
            var matrix=canvas.TotalMatrix;
            var clip=canvas.DeviceClipBounds;
            canvas.Clear(SKColors.Transparent);
            RevivalArt.Draw(canvas,x,y,time);
            Check(canvas.SaveCount==depth && matrix.Equals(canvas.TotalMatrix) && clip.Equals(canvas.DeviceClipBounds),
                $"Revival changed the following draw at {time} ms");
            return image.Pixels.Sum(pixel=>(long)pixel.Alpha);
        }

        foreach(var instant in new[]{long.MinValue,-1,0,2000,2001,long.MaxValue})
            Check(Frame(instant)==0,"Drawing outside the event lifetime");
        var peak=Frame(840);
        var during=image.Bytes;
        Check(peak>100000,"Invisible at peak");
        Check(Frame(60)<peak/2 && Frame(1820)<peak/2 && Frame(1960)<peak/12,"Missing fade");
        Check(Frame(840, -300, -300)==0,"Effect not anchored to map position");
        Frame(840);
        Check(image.Bytes.SequenceEqual(during),"Changed after an offscreen frame");
        Frame(940);
        Check(!image.Bytes.SequenceEqual(during),"Effect frozen");
        for(int t=40;t<1960;t+=40)
        {
            Check(Frame(t)>0,"Unexpected gap");
            Check(!image.Pixels.Where((_,i)=>i%image.Width==0 || i%image.Width==image.Width-1 ||
                i<image.Width || i>=image.Width*(image.Height-1)).Any(pixel=>pixel.Alpha!=0),
                "Effect escaped its expected bounds");
        }
        Console.WriteLine($"Revival checks passed: {checks}");
        if (folder==null) return;
        Directory.CreateDirectory(folder);
        const int width=280,height=256;
        int[] moments=[0,170,360,620,930,1250,1590,1820];
        using var sheet=new SKBitmap(width*4,height*2);
        using var view=new SKCanvas(sheet);
        using var pen=new SKPaint { IsAntialias=true, TextSize=15, TextAlign=SKTextAlign.Center };
        for(int i=0;i<moments.Length;i++)
        {
            int restore=view.Save();
            view.Translate(width*(i%4),height*(i/4));
            pen.Color=(i+i/4)%2==0 ? 0xff1b343d : 0xff13262f;
            view.DrawRect(0,0,width,height,pen);
            pen.Color=0xffbbd7de;
            view.DrawText($"{moments[i]} ms",width/2,height-16,pen);
            view.Translate(width/2,177);
            view.Scale(1.53f);
            pen.Color=0xff07171d;
            view.DrawOval(0,3,18,6,pen);
            HeroArt.Draw(view,pen,MirClass.Warrior,false,0);
            RevivalArt.Draw(view,0,0,moments[i]);
            view.RestoreToCount(restore);
        }
        using var encoded=sheet.Encode(SKEncodedImageFormat.Png,100);
        using var output=File.Create(Path.Combine(folder,"revival.png"));
        encoded.SaveTo(output);
    }
}
