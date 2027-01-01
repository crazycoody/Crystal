// SPDX-License-Identifier: MIT
using Client.MirObjects;
using SkiaSharp;
using V = System.Numerics.Vector2;
using static System.MathF;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MacCreatures")]

namespace Client;

// The map has already applied the actor's movement and sorted its cell. Project
// the joints from that origin, using the same direction and frame as a library.
internal static class CreatureArt
{
    private enum Shape { None, Biped, Grove, Blossom, Beast, Hen, Spider, Snake, Beetle, Fly }

    private static Shape Family(Monster image) => image switch
    {
        Monster.Hen => Shape.Hen,
        Monster.Deer or Monster.Wolf or Monster.Sheep or Monster.FrostTiger or Monster.DarkBrownWolf
            or Monster.SnowWolf or Monster.SnowWolfKing => Shape.Beast,
        Monster.Scarecrow or Monster.HookingCat or Monster.RakingCat or Monster.Yob or Monster.Oma
            or Monster.OmaFighter or Monster.OmaWarrior or Monster.ForestYeti or Monster.SnowYeti
            or Monster.FrostYeti => Shape.Biped,
        Monster.ChestnutTree or Monster.EbonyTree or Monster.CherryTree or Monster.LargeMushroom => Shape.Grove,
        Monster.CannibalPlant or Monster.ManEatingPlant or Monster.RedMutantPlant
            or Monster.BlueMutantPlant => Shape.Blossom,
        Monster.SpittingSpider or Monster.OldSpittingSpider or Monster.BombSpider or Monster.VenomSpider
            or Monster.GangSpider or Monster.GreatSpider or Monster.CrystalSpider or Monster.DarkSpider
            or Monster.Scorpion or Monster.ShellNipper => Shape.Spider,
        Monster.RedSnake or Monster.TigerSnake or Monster.GiantWhiteSnake or Monster.BlueSnake or Monster.YellowSnake
            or Monster.SandWorm or Monster.VisceralWorm or Monster.GiantWorm => Shape.Snake,
        Monster.Keratoid or Monster.GiantKeratoid or Monster.CaveMaggot or Monster.BlackMaggot => Shape.Beetle,
        Monster.BugBat or Monster.SkyStinger or Monster.WhimperingBee or Monster.CaveBat or Monster.ValeBat or Monster.WedgeMoth
            or Monster.SpiderBat => Shape.Fly,
        _ => Shape.None
    };

    internal static bool TryDraw(SKCanvas canvas, SKPaint pen, MonsterObject monster)
    {
        var kind = Family(monster.BaseImage);
        if (kind == Shape.None || monster.Name == "Quartz" || monster.HasBodyFrame)
            return false;
        var cap = pen.StrokeCap;
        var style = pen.Style;
        var color = pen.Color;
        float width = pen.StrokeWidth;
        using var path = new SKPath();
        canvas.Save();
        try
        {
            pen.StrokeCap = SKStrokeCap.Round;
            new Figure(canvas, pen, path, monster).Draw(kind);
            return true;
        }
        finally
        {
            canvas.Restore();
            pen.StrokeCap = cap;
            pen.Style = style;
            pen.Color = color;
            pen.StrokeWidth = width;
        }
    }

    private readonly struct Figure
    {
        const uint Ink = 0xff101923, Brass = 0xfff2b762, Bone = 0xffffe6b2, Steel = 0xffb1d3d9;
        static readonly V U = new(0,-1), X = new(1,0);
        readonly SKCanvas c;
        readonly SKPaint p;
        readonly SKPath path;
        readonly Monster id;
        readonly V f, r;
        readonly bool behind;
        readonly int near;
        readonly float pace, step, lift, swing, recoil, hit, down, angle;

        internal Figure(SKCanvas canvas, SKPaint pen, SKPath shape, MonsterObject mob)
        {
            c = canvas; p = pen; path = shape; id = mob.BaseImage;
            angle = PI / 4 * (int)mob.Direction;
            f = new(Round(Sin(angle),4), Round(-Cos(angle),4)*.55f);
            r = new(-f.Y/.55f, f.X*.55f);
            behind = f.Y < 0;
            near = f.X < 0 ? -1 : 1;
            var action = mob.CurrentAction;
            int count = Math.Max(1,mob.Frame?.Count ?? 1);
            float index = Math.Clamp(mob.FrameIndex, 0, count - 1);
            float t = index / Max(1, count-1), cycle = Tau * index / count;
            bool run = action is MirAction.Running or MirAction.DashL or MirAction.DashR;
            bool walk = run || action == MirAction.Walking;
            bool attack = action is >= MirAction.Attack1 and <= MirAction.Special or MirAction.Spell
                or MirAction.DashAttack or MirAction.Lunge;
            step = walk ? Sin(cycle) : 0;
            pace = walk ? Cos(cycle) * (run ? 10 : 6) : 0;
            hit = action is MirAction.Struck or MirAction.Pushed ? 1 - t*.84f : 0;
            swing = attack ? Max(0,1 - Abs(t-.6f) * 3) : 0;
            recoil = attack ? Max(0,1 - Abs(t-.2f) * 4) : 0;
            down = action switch
            {
                MirAction.Die or MirAction.Revive => t, // Revive reverses the frame indices.
                MirAction.Dead or MirAction.Skeleton => 1,
                _ => mob.Dead ? 1 : 0
            };
            lift = (walk ? Abs(step)*(run ? 4 : 2) : action == MirAction.Jump ? 10*Sin(t*PI) :
                attack ? (t-.4f)*3 : Sin(cycle+.25f)) * (1-down);
        }

        void Fill(uint color)
        {
            p.Color = color;
            p.Style = SKPaintStyle.Fill;
        }
        void Dot(V a, float w, float h, uint color)
        {
            Fill(color);
            c.DrawOval(a.X,a.Y,w,h,p);
        }
        void Bar(V a,V b,float w,uint color)
        {
            p.Style = SKPaintStyle.Stroke;
            p.Color = color;
            p.StrokeWidth = w;
            c.DrawLine(a.X,a.Y,b.X,b.Y,p);
        }
        void Patch(uint color, ReadOnlySpan<V> points)
        {
            path.Rewind();
            path.MoveTo(points[0].X,points[0].Y);
            for (int i=1;i<points.Length;i++) path.LineTo(points[i].X,points[i].Y);
            path.Close();
            Fill(color);
            c.DrawPath(path,p);
        }
        void Limb(V a,V b,float width,uint color)
        {
            Bar(a,b,width+2,Ink);
            Bar(a,b,width,color);
        }
        void Eye(V point)
        {
            Dot(point,2.1f,2.1f,Ink);
            if (down < .6f) Dot(point+f*.6f,1.12f,1.1f,0xffffdf85);
        }
        void Eyes(V head,float spread,float forward)
        {
            if (behind) return;
            var center = head + f * forward;
            Eye(center + r*(near*spread));
            if (f.Y>0) Eye(center - r*(near*spread));
        }

        public void Draw(Shape kind)
        {
            if (down>0 && kind != Shape.Spider)
            {
                // Fall about the feet. Roll the shoulders and fold the legs separately.
                c.Translate(-near*12*down, -3*down);
                c.RotateDegrees(near*82*down*down);
            }
            if (hit>0)
            {
                c.Translate(-f.X*5*hit,-f.Y*5*hit);
                c.RotateDegrees(-near*9*hit);
            }
            switch (kind)
            {
                case Shape.Biped: Biped(); break;
                case Shape.Beast: Beast(); break;
                case Shape.Hen: Hen(); break;
                case Shape.Grove: Grove(); break;
                case Shape.Blossom: Blossom(); break;
                case Shape.Spider: Spider(); break;
                case Shape.Snake: Snake(); break;
                case Shape.Beetle: Beetle(); break;
                case Shape.Fly: Fly(); break;
            }
            if (hit>.4f)
            {
                V spark = U*23+f*9;
                Patch(0xffffda94,[spark+U*8,spark+X*2,spark+X*7-U,spark+X-U*2,spark-U*7,spark-X-U,spark-X*6,spark-X+U*2]);
                Dot(spark,2,2,0xfffff5d6);
            }
        }

        void Biped()
        {
            bool cat = id is Monster.HookingCat or Monster.RakingCat;
            bool straw = id == Monster.Scarecrow;
            bool yeti = id is Monster.ForestYeti or Monster.SnowYeti or Monster.FrostYeti;
            bool heavy = id is Monster.OmaWarrior or Monster.OmaFighter;
            uint hide = id switch {
                Monster.RakingCat => 0xffc27240, Monster.HookingCat => 0xff778fa9, Monster.Yob => 0xff84aa6e,
                Monster.OmaFighter => 0xff9f4841, Monster.OmaWarrior => 0xff965741, Monster.Scarecrow => 0xffd3a049,
                Monster.ForestYeti => 0xffc2dedf, Monster.SnowYeti => 0xffedf9fb, Monster.FrostYeti => 0xff89cfe6,
                _ => 0xffbd7050
            };
            uint shade = yeti ? 0xff507794u : straw ? 0xff87502au : cat ? 0xff504055u : 0xff483141u;
            float width = yeti ? 12 : heavy ? 10 : cat ? 6 : 8;
            var hips = U*(13+lift-5*down-2*swing);
            var chest = hips + U*((yeti?14:cat?9:12)-5*down) + f*(3+5*swing-3*recoil-4*hit);
            var head = chest + U*(yeti?6:8) + f*(yeti?5:2);
            if (cat)
            {
                var tail = hips-f*12+r*(5+step*3);
                Limb(hips,tail,4,hide);
                Limb(tail,tail+U*(9+lift)+r*4,4,hide);
                Bar(tail+U*(9+lift)+r*4,tail+U*(13+lift)+r*2,4,Bone);
            }
            for (int side=-near; ; side=near)
            {
                V hip = hips+r*(side*width*.48f);
                V foot = r*(side*width*.8f)+f*(side*pace-2+4*down)+U*Max(0,step*side*4);
                V knee = (hip+foot)*.5f+f*(4+down*3);
                Limb(hip,knee,5,shade);
                Limb(knee,foot,4,hide);
                Bar(foot,foot+f*4,5,Ink);
                if (side==near) break;
            }
            Arm(chest,width,-near,hide,shade,cat,yeti,straw);
            Limb(hips,chest,width*1.55f,shade);
            Dot(chest,width+1,yeti?11:8,hide);
            if (yeti)
            {
                for(int i=-2;i<=2;i++)
                {
                    var lockAt = chest+X*(i*4);
                    Patch(i%2==0 ? hide : 0xff99bdcdu,[lockAt-X*4,lockAt+X*4, lockAt-U*(14-Abs(i)*2)+f*2]);
                }
            }
            else
            {
                Bar(hips-X*(width*.73f),hips+X*(width*.73f),4,Ink);
                Dot(hips+f*width,2,2,Brass);
                if (straw)
                    Patch(0xffbf543a,[chest-X*6+U*3,chest+X*5+U*2,hips+f*4]);
                if (cat || heavy)
                {
                    var collar=chest+U*4;
                    Patch(0xffcc503c,[collar, collar-f*16+U*(lift-1),collar-f*21+U*(5+lift)]);
                    Bar(collar-X*6,collar+X*6,4,0xffe25a41);
                }
            }
            if (straw)
            {
                Dot(head,8,7,hide);
                Dot(head+U*5,13,2.4f,shade);
                Patch(Brass,[head-X*12+U*5,head+U*12,head+X*12+U*5]);
                Bar(head+f*6-U*3-X*2,head+f*6-U*3+X*2,1.5f,Ink);
            }
            else if(cat)
            {
                for(int side=-1;side<=1;side+=2)
                {
                    var ear = head + X*(side*6);
                    Patch(hide,[ear-U*3,ear+U*10+X*side,ear-X*side*6+U*4]);
                    Patch(0xfff7b99a,[ear+U*3,ear+U*7,ear-X*side*3+U*4]);
                }
                Dot(head,8,6,hide);
                if (!behind) Dot(head+f*6-U*2,4,2.7f,Bone);
            }
            else
            {
                for(int side=-1;side<=1;side+=2)
                {
                    var ear=head+X*(side*6);
                    Patch(yeti ? Steel : Bone,[ear-U,ear+X*side*(yeti?5:3)+U*(heavy?11:7),ear-X*side*4+U*3]);
                }
                Dot(head,9,8,hide);
                if (!behind)
                {
                    Dot(head+f*4,6,6,yeti ? shade : 0xff714336u);
                    var jaw = head+f*6-U*3;
                    Dot(jaw,5,2.7f,Ink);
                    for(int i=-1;i<=1;i+=2)
                        Patch(Bone,[jaw+X*(i*3)-U,jaw+X*(i*5)+U*4,jaw+X*(i*5)-U]);
                }
            }
            Eyes(head+U,3,6);
            Arm(chest,width,near,hide,shade,cat,yeti,straw);
        }

        void Arm(V chest, float width, int side, uint hide, uint shade, bool cat, bool yeti, bool straw)
        {
            var shoulder = chest+r*(side*width);
            bool armed = !yeti && !straw && side==near;
            V fist = straw ? shoulder+r*side*11+U*(lift+side*step*3) + f*(swing*9)
                : shoulder+f*(4+13*swing-6*recoil-side*pace*.6f)-U*((yeti?14:9)-10*swing-12*recoil);
            V elbow = (shoulder+fist)*.5f-f*4+r*(side*3);
            Limb(shoulder,elbow,yeti?9:4,shade);
            Limb(elbow,fist,yeti?10:4,hide);
            Dot(fist,yeti?6:3,yeti?6:3,shade);
            if (!armed) return;
            V lean = U*(15-19*swing) + f*(5+15*swing-12*recoil) - X*(near*(1-swing)*10);
            V tip = fist+lean;
            Limb(fist-lean*.39f,tip,2.5f,0xffad6c42);
            if (cat)
            {
                if (id == Monster.RakingCat)
                {
                    Bar(tip-X*5,tip+X*5,2,Steel);
                    for(int i=-1;i<=1;i++) Bar(tip+X*(i*5),tip+X*(i*5)+lean*.32f,2,Steel);
                }
                else
                {
                    Bar(tip,tip+f*7,3,Steel);
                    Bar(tip+f*7,tip+f*7-U*5,2,Bone);
                }
            }
            else if (id is Monster.OmaWarrior or Monster.OmaFighter)
                Patch(Steel,[tip+U*4,tip+f*8+U*5,tip+f*10-U*6,tip-U*3]);
            else
            {
                Bar(tip-lean*.25f,tip,7,shade);
                Bar(tip-lean*.25f,tip-lean*.18f,8,Brass);
            }
            Dot(fist,3.5f,3.5f,hide);
        }
        void Grove()
        {
            bool mushroom=id==Monster.LargeMushroom;
            V crown = U*((mushroom ? 18 : 35)+lift*.8f-12*down)+f*swing*4;
            for(int side=-1;side<=1;side+=2)
            {
                V root = X*(side*12);
                Patch(0xff493133,[root,root-U*2,U*11,U*3]);
                Bar(root,U*4,2,0xff996240);
            }
            if (mushroom)
            {
                Limb(U,crown,10,0xffd09d74);
                Bar(U*4-X*2,crown-X*2,3,Bone);
                Dot(crown,19,6,0xffeba279);
                for(int i=-3;i<=3;i++) Bar(crown-U*5,crown+X*(i*6),1.2f,0xff9f5942);
                Patch(0xffaf3842,[crown-X*20,crown+new V(-13,-10),crown+new V(-3,-15),
                    crown+new V(9,-13),crown+new V(16,-6),crown+X*20,crown-U*2]);
                Dot(crown+new V(-5,-8),5,3.2f,Bone);
                Dot(crown+new V(7,-5),3,2,Bone);
                Dot(crown+new V(-14,-3),2,1,Bone);
                return;
            }
            bool cherry=id==Monster.CherryTree;
            bool ebony=id==Monster.EbonyTree;
            uint bright=cherry?0xffffb7b0u:ebony?0xff609789u:0xffbac765u;
            uint mid=cherry?0xffc36674u:ebony?0xff315e5bu:0xff69934bu;
            uint dim=cherry?0xff883c51u:ebony?0xff1a3742u:0xff345944u;
            Limb(U,crown,9,0xff6c4137);
            Bar(U*4-X*2,crown-X*2,2,0xffba7951);
            for(int i=-1;i<=1;i++)
            {
                V twig=crown+X*(i*14)+U*(i==0?12:i*3);
                Limb(U*17,twig,4,0xff784731);
                Dot(twig,12,12,dim);
                Dot(twig+new V(-1,-5),12,11,mid);
                Dot(twig+new V(-5,-10),8,5,bright);
                Dot(twig+new V(4,-8),4,4,bright);
                Dot(twig+new V(-3,4),2,2,cherry?Bone:Brass);
            }
        }

        void Blossom()
        {
            V jaw=U*(22+lift*2-7*swing-6*down)+f*(4+11*swing-5*recoil);
            V hinge=jaw-f*4;
            V elbow=jaw*.5f-f*7;
            Limb(U,elbow,5,0xff447047);
            Limb(elbow,hinge,6,0xff8aa54d);
            for(int i=-2;i<=2;i++)
            {
                V leaf=U*(12-4*Abs(i))+X*(i*10);
                Patch(i%2==0?0xff49916fu:0xff9eb952u, [U*2-X*3,leaf*.5f+U*6,leaf,leaf*.5f-U*4,U*2+X*3]);
                Bar(U*3,leaf,1,0xff345344);
            }
            uint petal=id==Monster.BlueMutantPlant?0xff6482bdu:0xffca464bu;
            Dot(hinge,9,9,0xff882f48);
            V bite=jaw+f*10;
            float opening=3+recoil*5-swing*2;
            for(int side=-1;side<=1;side+=2)
            {
                var lip=bite+U*(side*opening);
                Bar(hinge,lip,8,petal);
                Bar(hinge+U*(side*3),lip+U*(side*3),2,0xffff9873);
                for(int j=1;j<=3;j++)
                {
                    V tooth=V.Lerp(hinge,lip,j*.29f)-U*side;
                    Patch(Bone,[tooth-X*1.6f,tooth+X*1.6f,tooth-U*side*4]);
                }
            }
            Dot(hinge+U*3,2.5f,2.5f,Brass);
        }

        void Hen()
        {
            V body=U*(10+lift);
            V neck=body+f*(6+swing*5)+U*(6-8*swing);
            for(int i=-1;i<=1;i+=2)
            {
                V foot=r*(i*3)+f*(i*pace*.72f)+U*Max(0,step*i*2);
                Bar(body,foot,2,Brass);
                Bar(foot,foot+f*3,1.4f,Brass);
            }
            Patch(0xff92533e,[body,body-f*15+U*10,body-f*13,body-U*3]);
            Dot(body,10,7,0xffffdeab);
            Dot(body+r*(near*3)-f*2+U*(step*2),6,4,0xffd58a51);
            Dot(neck-U*3,2,4,0xffcc3b37);
            Dot(neck,5,6,Bone);
            Dot(neck+U*5-X*2,2,3,0xffef5748);
            Dot(neck+U*5+X*2,2,4,0xffef5748);
            if (!behind) Patch(Brass,[neck+X*2+U,neck-X*2-U*2,neck+f*11-U*2]);
            Eyes(neck,2.4f,3);
        }

        void Beast()
        {
            bool stag=id==Monster.Deer;
            bool wool=id==Monster.Sheep;
            bool tiger=id==Monster.FrostTiger;
            uint hide = id switch
            {
                Monster.Deer => 0xffc78243, Monster.FrostTiger => 0xff89dbe2, Monster.Sheep => 0xfff7e6be,
                Monster.DarkBrownWolf => 0xffa06548, Monster.SnowWolf or Monster.SnowWolfKing => 0xffd7f1f9,
                _ => 0xff879aac
            };
            uint shade=stag?0xff693f2eu:wool?0xff695144u:0xff354257u;
            V shoulder=U*((stag?20:15)+lift-2*swing-4*down)+f*(8+4*swing);
            V rump=U*(15+lift-4*down)+f*(-9+pace*.14f);
            V tip=rump-f*11+r*(step*5)+U*(stag||wool?5:0);
            Limb(rump,tip,4,hide);
            Bar(tip,tip-f*(tiger?10:4)+U*4,4,wool||stag?Bone:shade);
            for(int fore=-1;fore<=1;fore+=2)
                for(int side=-1;side<=1;side+=2)
                {
                    V joint=(fore==1?shoulder:rump)+r*(side*3);
                    V foot=f*(fore*10+side*fore*pace)+r*(side*5)+U*Max(0,side*fore*step*5);
                    V knee=V.Lerp(joint,foot,.56f)-f*(3*fore);
                    Limb(joint,knee,4,hide);
                    Bar(knee,foot,3,shade);
                    Bar(foot,foot+f*3,3.3f,Ink);
                }
            V head=shoulder+U*((stag?12:5)-swing*5)+f*(7+5*swing);
            if (behind) BeastHead(head,hide,shade,stag,wool);
            Limb(rump,shoulder,wool?18:13,hide);
            for(int i=0;i<4;i++)
            {
                V at=V.Lerp(rump,shoulder,i*.27f);
                if (wool) Dot(at+U*(i%2==0?6:-4),7,7,hide);
                else if (stag) Dot(at+U*(i%2==0?4:1),1.5f,1.5f,Bone);
                else if(tiger) Patch(shade,[at-X*2+U*6,at+X*2+U*6,at-U*3]);
                else Bar(at+U*4,at-f*4+U*8,2.5f,shade);
            }
            if (!behind)
            {
                Limb(shoulder,head,8,hide);
                BeastHead(head,hide,shade,stag,wool);
            }
        }

        void BeastHead(V head,uint hide,uint shade,bool stag,bool wool)
        {
            for(int side=-1;side<=1;side+=2)
            {
                V ear=head+X*(side*4);
                Patch(hide,[ear,ear+X*(side*4)+U*(wool?3:10),ear-X*(side*4)+U*3]);
                if (stag)
                {
                    V horn=ear+U*13+X*(side*5);
                    Bar(ear,horn,2,Bone);
                    Bar(horn-U*5,horn+U*2-X*(side*4),1.8f,Bone);
                }
                if (wool) Dot(ear+X*(side*3)+U*3,4,4,Brass);
            }
            Dot(head,7.5f,7,wool?shade:hide);
            if (behind) return;
            Dot(head+f*6-U*2,5,3.6f,Bone);
            Dot(head+f*8-U*2,2.6f,2,Ink);
            Eyes(head+U,3.3f,4);
        }
        void Spider()
        {
            bool crab=id==Monster.ShellNipper;
            bool scorpion=id==Monster.Scorpion;
            uint hide = id switch
            {
                Monster.ShellNipper => 0xffd56f4c, Monster.CrystalSpider => 0xff84d5ec,
                Monster.VenomSpider => 0xffab6eac, Monster.Scorpion => 0xffa67641,
                Monster.BombSpider => 0xffc74746, _ => 0xff557481
            };
            uint accent=crab||scorpion?Brass:0xffc0e861;
            V joint=U*(10+lift+recoil*3-7*down)+f*(5*swing-2*recoil);
            if(scorpion)
            {
                V start=joint-f*6;
                for(int i=1;i<=5;i++)
                {
                    V end=joint+U*(i*4)-f*(6+9*Sin(i*PI*.2f));
                    Limb(start,end,4,hide);
                    start=end;
                }
                Patch(Brass,[start-X*4,start+U*5,start+f*10-U*3]);
            }
            for(int i=-3;i<=3;i+=2)
                for(int side=-1;side<=1;side+=2)
                {
                    float sign=side*(i is 1 or -3 ? 1:-1);
                    V foot=r*(side*(20-Abs(i)*2))+f*(i*5+sign*pace*.6f)+U*Max(0,sign*step*4);
                    foot=V.Lerp(foot,joint+U*12,.68f*down);
                    V knee=V.Lerp(joint,foot,.76f)+U*(12-Abs(i)*1.6f+step*sign-14*down);
                    Limb(joint,knee,2.7f,hide);
                    Limb(knee,foot,1.8f,hide);
                }
            V shell=joint-f*5+U*3;
            Dot(shell,crab?13:10,9,Ink);
            Dot(shell+U,crab?12:9,7,hide);
            Patch(accent,[shell-X*5+U*5,shell+U*2,shell+X*5+U*5,shell-U*2]);
            V face=joint+f*5;
            if(!behind) Dot(face,8,6,Ink);
            for(int side=-1;side<=1;side+=2)
            {
                V claw=face+f*(4+swing*6)+r*(side*(crab?12:4));
                if(crab||scorpion)
                {
                    Limb(face,claw,4,hide);
                    Dot(claw,5,5,hide);
                    Patch(Brass,[claw-X*3,claw+f*9+U*5,claw+X*2]);
                }
                else if(!behind) Patch(Bone,[claw-X*2,claw+X*2,claw+f*3-U*5]);
            }
            if (down<.6f) Eyes(face+U*2,3.2f,3);
        }

        void Beetle()
        {
            bool beetle=id is Monster.Keratoid or Monster.GiantKeratoid;
            uint shell=beetle?0xff659da3u:id==Monster.CaveMaggot?0xffd69358u:0xff5c4766u;
            if(id==Monster.GiantKeratoid)c.Scale(1.3f);
            for(int i=0;i<6;i++)
            {
                float swell=Sin(PI*i*.2f);
                V segment=f*(5*i-12+swing*i)+r*(step*Cos(i)+i*.2f)+U*(6+swell*4+lift);
                if (beetle)
                {
                    var point=segment+r*((i%2==0?1:-1)*13)-U*8+f*pace*.4f;
                    Limb(segment,point,2.4f,shell);
                }
                Dot(segment,7+swell*3,7+swell*2,Ink);
                Dot(segment+U,6+swell*3,6+swell*2,shell);
                Dot(segment+U*4-X*2,3,1.3f,Steel);
                if (i!=5) continue;
                if (beetle) Patch(Bone,[segment-X*2,segment+U*(13+recoil*4)+f*(5+6*swing),segment+X*2]);
                Eyes(segment,2.8f,5);
            }
        }
        void Fly()
        {
            bool insect = id is Monster.WhimperingBee or Monster.SkyStinger;
            bool moth = id == Monster.WedgeMoth;
            uint fur = id switch {
                Monster.BugBat => 0xffbf6956, Monster.SpiderBat => 0xff798e6d,
                Monster.WedgeMoth => 0xff79c4cf, _ => insect ? Brass : 0xff907194u
            };
            V center = U*((22+lift*3-7*swing)*(1-down)+down*2)+f*(swing*8-recoil*3+pace*.4f);
            for (int side=-1;side<=1;side+=2)
            {
                V wing=(X*.8f+r*(f.Y<0?.3f:-.3f))*side;
                V knuckle=center+wing*12+U*(10+lift*3-recoil*5);
                V top=knuckle+wing*(11-down*10)+U*(4+step*12+lift*6);
                V end=center+wing*17-U*(3+swing*4);
                if (insect || moth)
                {
                    Patch(0xc8bbf2fa,[center,knuckle,top,top+wing*3-U*7,end]);
                    Bar(center,top,1.3f,Steel);
                    Dot(end-wing*4,7,4,fur);
                }
                else
                {
                    Patch(0xff3c2f53,[center,knuckle,top,end+U*2,end-wing*4+U*3,end-wing*7-U*4,
                        center+wing*6-U*2,center-U*7]);
                    Patch(fur,[center,knuckle,top,knuckle+wing-U*4]);
                    Bar(center,knuckle,2,Ink);
                    Bar(knuckle,top,1.5f,fur);
                    Bar(knuckle,end-wing*7-U*4,1.4f,fur);
                    Patch(fur,[center,center+X*(7*side)+U*13,center+X*(7*side)+U]);
                }
            }
            Dot(center,7,9,Ink);
            if (insect) Bar(center-U*3-X*5,center-U*3+X*5,3,Brass);
            V head = center+f*4+U*2;
            Dot(head,6,5.5f,fur);
            if (!insect && !behind)
                for(int i=-1;i<=1;i+=2)
                {
                    V tooth=head+X*(i*2)-U*3;
                    Patch(Bone,[tooth-X,tooth+X,tooth-U*(3+swing*3)]);
                }
            Eyes(head,2.6f,3);
        }
        void Snake()
        {
            bool worm=id is Monster.SandWorm or Monster.VisceralWorm or Monster.GiantWorm;
            uint hide=id switch
            {
                Monster.TigerSnake or Monster.YellowSnake => 0xffeca93e, Monster.BlueSnake => 0xff609dce,
                Monster.GiantWhiteSnake => 0xffd2eae9, Monster.SandWorm => 0xffa7745a,
                Monster.VisceralWorm => 0xffad7883, _ => 0xffd85542
            };
            V last=U*3-f*17;
            for(int i=1;i<=15;i++)
            {
                float t=i/15f;
                V next=(f*Cos(t*Tau)*14+r*Sin(t*Tau)*15)*(.75f+.22f*step)+U*(3+3*t);
                if(i>7)
                {
                    float raise=(i-7)/8f;
                    next=f*(-11+raise*(14+16*swing-3*recoil))+r*(step*4)+U*(5+raise*(17+lift*2-9*swing));
                }
                Limb(last,next,i<7?i:worm?10:6,i%3==0?Ink:hide);
                last=next;
            }
            Dot(last,8,7,hide);
            V mouth=last+f*5-U*2;
            if(!behind)
            {
                Dot(mouth,5,3+2*recoil,Ink);
                for(int side=-1;side<=1;side+=2)
                    Patch(Bone,[mouth+X*side*4+U*2,mouth+X*side*2+U*2,mouth+X*side*3-U*(3+2*swing)]);
                if (!worm && down==0)
                {
                    var tip=mouth+f*(9+swing*5)+U*step;
                    Bar(mouth,tip,1.3f,0xffff7c71);
                    Bar(tip,tip+f*3+r*2,1.1f,0xffff7c71);
                    Bar(tip,tip+f*3-r*2,1.1f,0xffff7c71);
                }
            }
            Eyes(last+U*2,3,5);
        }
    }
}
