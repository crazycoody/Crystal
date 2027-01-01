// SPDX-License-Identifier: MIT
using SkiaSharp;
using V = System.Numerics.Vector2;
using static System.MathF;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("MacHero")]

namespace Client.Platform.Drawing;

internal static partial class HeroArt
{
    static void Render(SKCanvas canvas, SKPaint paint, MirClass job, MirDirection facing,
        MirAction action, float time, float cycle, bool civilian, Spell spell=default)
    {
        var cap = paint.StrokeCap;
        var width = paint.StrokeWidth;
        var style = paint.Style;
        var color = paint.Color;
        using var geometry = new SKPath();
        paint.StrokeCap = SKStrokeCap.Round;
        new Figure(canvas,paint,geometry,job,facing,action,time,cycle,civilian,spell).Draw();
        paint.StrokeCap = cap;
        paint.StrokeWidth = width;
        paint.Style = style;
        paint.Color = color;
    }

    // Forward and right lie on the ground plane. Height travels up the screen.
    // Limbs, cloak and weapon use the same basis, including when facing away.
    private readonly struct Figure
    {
        const uint Ink=0xff0a1420, Slate=0xff223449, Steel=0xff8baebb, Edge=0xffdefbfb, Gold=0xffffd491;
        static readonly V Up = new(0,-1), X = new(1,0);
        readonly SKCanvas c;
        readonly SKPaint p;
        readonly SKPath path;
        readonly MirClass job;
        readonly MirAction action;
        readonly bool civilian, melee, casting, shooting, nocked, facingAway, running, moving;
        readonly float t, stride, step, breath, hit, charge, thrust, draw, fall;
        readonly int near;
        readonly uint accent, cloth, shade;
        readonly V f,r,hip,chest,head,shoulder;

        public Figure(SKCanvas canvas, SKPaint paint, SKPath shape, MirClass profession,
            MirDirection facing, MirAction motion, float time, float phase, bool merchant, Spell spell)
        {
            c=canvas; p=paint; path=shape;
            job=profession; action=motion; t=time; civilian=merchant;
            var angle = (int)facing*PI/4;
            float dx = Round(Sin(angle),4), dy = Round(-Cos(angle),4);
            f = new(dx,dy*.55f);
            r = new(-dy,dx*.55f);
            near = dx < 0 ? -1 : 1;
            facingAway = dy < 0;
            running = action is MirAction.Running or MirAction.RunningBow or MirAction.MountRunning
                or MirAction.DashL or MirAction.DashR or MirAction.DashAttack;
            moving = running || action is MirAction.Walking or MirAction.WalkingBow or MirAction.MountWalking or MirAction.Sneek;
            bool attack = action is >= MirAction.Attack1 and <= MirAction.AttackRange3
                or MirAction.Mine or MirAction.MountAttack or MirAction.Lunge or MirAction.DashAttack;
            shooting = job == MirClass.Archer && (attack || action == MirAction.Spell);
            casting = !shooting && action is MirAction.Spell or MirAction.Special;
            melee = !shooting && attack;
            float gait = phase*Tau;
            step = moving ? Sin(gait) : 0;
            stride = moving ? Cos(gait)*(running ? 16 : 11) : 0;
            breath = moving ? 0 : Sin(gait);
            hit = action is MirAction.Struck or MirAction.Pushed or MirAction.DashFail or MirAction.MountStruck
                ? 1-.8f*t : 0;
            // Revive plays the death frames in reverse, so FrameIndex already runs backwards.
            fall = action switch { MirAction.Dead or MirAction.Skeleton => 1, MirAction.Die or MirAction.Revive => t, _ => 0 };
            thrust = melee ? Smooth(.19f,.59f,t)*(1-Smooth(.69f,1,t)) : 0;
            charge = casting ? Smooth(0,.9f,t) : 0;
            // Match PlayerObject releases. Normal arrows fly on index 5. Most skills
            // release on 7, StraightShot on completion and DoubleShot on both 5 and 7.
            bool skill = motion == MirAction.AttackRange2;
            float release = !skill || spell is Spell.DelayedExplosion or Spell.DoubleShot ? 5f/7 : 1;
            bool second = skill && spell == Spell.DoubleShot && t > 5f/7;
            nocked = shooting && (t<release || (skill && spell==Spell.StraightShot) || (second && t<1));
            draw = nocked ? second ? 1 : Smooth(0,release-1f/7,t) : 0;
            float brace = action is MirAction.Harvest or MirAction.SitDown or MirAction.Sneek ? 6 : 0;
            float lift = action == MirAction.Jump ? Sin(PI*t)*14 : 0;
            float drop = moving ? (running ? 3 : 1.5f)*Abs(step) : 0;
            hip = Up*(20 + lift + drop - brace - hit*3 - thrust*2) + f*(2*thrust-hit*2);
            float lean = moving ? running ? 5 : 2.6f : action == MirAction.Harvest ? 7 :
                thrust*4-7*hit+charge*3-draw*1.8f;
            chest = hip + Up*(13 + breath*.65f - hit*2 - Abs(lean)*.23f) + f*lean;
            head = chest + Up*9.5f + f*(1.4f + (running ? 1 : 0));
            shoulder = r*8 + f*(melee ? 6*thrust-2 : shooting ? -4*draw : -stride*.23f-1.5f);
            (accent, cloth, shade) = merchant
                ? (0xffb2e6c4u,0xff487f79u,0xff254441u)
                : (Professions.Accent(job), job switch
                {
                    MirClass.Wizard=>0xff3a69c5u, MirClass.Taoist=>0xff279881u, MirClass.Assassin=>0xff80549cu,
                    MirClass.Archer=>0xffb97134u, _=>0xffb33832u
                }, job switch
                {
                    MirClass.Wizard=>0xff1b2d68u, MirClass.Taoist=>0xff0b4a49u, MirClass.Assassin=>0xff402959u,
                    MirClass.Archer=>0xff653322u, _=>0xff641e2au
                });
        }

        static float Smooth(float a,float b,float value)
        {
            float v = Math.Clamp((value-a)/(b-a),0,1);
            return v*v*(3-2*v);
        }

        SKPaint Paint(uint color,float width=0)
        {
            p.Style=width==0 ? SKPaintStyle.Fill : SKPaintStyle.Stroke;
            p.StrokeWidth=width;
            p.Color=color;
            return p;
        }

        void Line(V a,V b,uint color,float width=1) => c.DrawLine(a.X,a.Y,b.X,b.Y,Paint(color,width));
        void Oval(V a,float x,float y,uint color,float width=0) => c.DrawOval(a.X,a.Y,x,y,Paint(color,width));
        void Poly(uint color,ReadOnlySpan<V> vertices)
        {
            path.Rewind();
            path.MoveTo(vertices[0].X,vertices[0].Y);
            for(int i=1;i<vertices.Length;i++) path.LineTo(vertices[i].X,vertices[i].Y);
            path.Close();
            c.DrawPath(path,Paint(color));
        }
        void Jewel(V a,float size,uint color)
        {
            Poly(color,[a-X*size,a+Up*size*1.45f,a+X*size,a-Up*size*1.45f]);
            Line(a-X*size,a+Up*size*1.45f,Edge,.65f);
        }

        public void Draw()
        {
            if (fall > 0)
            {
                c.Save();
                // Kneel before falling onto a shoulder. Keep the pivot at ground level.
                c.Translate(near*23*fall,-5*fall);
                c.RotateDegrees(-near*fall*85);
            }
            if (!facingAway) Cape();
            Leg(-near);
            Leg(near);
            bool behind = facingAway && (shooting || casting || melee);
            Arm(-near);
            if (behind) Arm(near);
            if (facingAway) Weapons();
            Torso();
            if (facingAway) Cape();
            Head();
            if (!behind) Arm(near);
            if (!facingAway) Weapons();
            if (hit > .3f)
            {
                V at=chest+f*6;
                Line(at-X*4-Up*4,at+X*4+Up*4,0xffffb797,1.5f);
                Jewel(at,2,0xfffff6e2);
            }
            if (fall > 0) c.Restore();
        }

        void Leg(int side)
        {
            // Lift the boot only while it swings forward. The other moves back with the ground.
            float lift = Max(0,-step*side)*(running ? 8 : 5);
            float reach = moving ? stride*side : -side*(5+thrust*4);
            V foot = r*(side*(moving ? 4 : 6)) + f*reach + Up*(1+lift);
            if (action==MirAction.Jump) foot+=Up*(hip.Y*-1-19+side*3);
            V knee = V.Lerp(hip+r*side*3,foot,.52f)+f*(2+lift*.9f);
            Line(hip+r*side*3,knee,Ink,7);
            Line(knee,foot,Ink,6.2f);
            Line(knee+Up,foot+Up*2,0xff476073,3.8f);
            Line(knee,foot+Up*3,Steel,.75f);
            Line(knee-r*1.5f,knee+r*1.5f+f*1.5f,Gold,1.4f);
            Line(foot,foot+f*3,Ink,4.3f);
            Line(foot+Up,foot+Up+f*3,Steel,.8f);
        }

        void Cape()
        {
            float sway = stride*.26f + 2*breath;
            float length = (moving ? running ? 27 : 20 : 15)+6*thrust;
            V trail = chest-f*length-Up*(moving ? 12 : 16)+r*sway;
            float span = job == MirClass.Assassin ? 5.5f : 9;
            V top = chest-f*3+Up*2, hem = trail-X*(3+2*breath);
            Poly(shade,[top-X*7,top+X*7,trail+X*span,trail+X*3+Up*2,hem-Up*4,trail-X*span]);
            Poly(cloth,[top-X*6,top+X*4,trail+X*6,trail+X*2+Up*3,hem-Up,trail-X*span]);
            Poly(shade,[top,trail-X*2,trail+X*3+Up*2]);
            Line(top-X*6,trail-X*span,accent,1.25f);
            Line(trail-X*span,hem-Up*2,Gold,.8f);
            if (facingAway)
            {
                V sigil = V.Lerp(top,trail,.47f);
                Jewel(sigil,3,Gold);
                Jewel(sigil,1.4f,shade);
            }
        }

        void Torso()
        {
            float span = job==MirClass.Warrior && !civilian ? 10 : 8;
            V waist = hip+Up*2;
            V hem = hip-Up*(civilian || job is MirClass.Taoist or MirClass.Wizard ? 9 : 5)-f*2;
            Poly(Ink,[chest-X*span,chest+Up*4,chest+X*span,waist+X*7,hem+X*12,
                hem+X*2+Up*3,hem-X*11,waist-X*7]);
            Poly(shade,[waist-X*6,waist+X*6,hem+X*9,hem-X*9]);
            Poly(cloth,[waist-X*3,waist+X*2,hem+X*3-Up*1.5f,hem-X*3]);
            Poly(Slate,[chest-X*(span-1),chest+Up*3,chest+X*(span-1),waist+X*6,waist-X*5]);
            Poly(0xff385569,[chest-X*(span-1),chest+Up*2,chest+X*4,waist-X*4]);
            Line(chest-X*6,waist+X*4,cloth,3);
            Line(chest+X*6,waist-X*4,Gold,1.2f);
            Line(waist-X*7,waist+X*7,Ink,3);
            Line(waist-X*7,waist+X*7,Gold,1);
            Jewel(waist+f*3,1.8f,accent);
            Line(chest+Up*3-X*6,chest+Up*2+X*6,cloth,3.5f);
        }

        void Head()
        {
            V crown = head+Up*6;
            Oval(head,6.9f,7.3f,Ink);
            V eye = head+f*5-Up*1.3f;
            if (!facingAway)
            {
                Oval(eye,Abs(f.X)>.9f ? 2.7f : 5.1f,3.4f,0xffd2986d);
                if (job==MirClass.Assassin || job==MirClass.Archer)
                    Oval(eye-Up*1.7f,4.7f,2.2f,Slate);
                for(int i=-1;i<=1;i+=2)
                {
                    if (i*f.X<-.8f) continue;
                    V a=eye+r*i*2.35f+Up*.55f;
                    Line(a-X,a+X,Ink,1.45f);
                    Oval(a,.6f,.6f,Edge);
                }
            }
            if (job is MirClass.Assassin or MirClass.Archer)
            {
                Poly(shade,[head-X*8-Up*3,crown-X*3+Up*3,crown+X*4,head+X*8-Up*3,
                    head+X*4+Up*2,head+Up*3,head-X*4+Up*2]);
                Line(crown-X*3+Up*3,head-X*7-Up,accent,1.3f);
                if (job == MirClass.Archer)
                    Line(crown-f*4,crown-f*10+Up*5,Gold,2);
                else Line(crown-X*2,crown+X*5,cloth,1.2f);
            }
            else if (job==MirClass.Warrior && !civilian)
            {
                V knot = crown-f*3;
                Oval(knot,3.5f,3.3f,Ink);
                V tip = knot-f*(13+Abs(stride)*.6f)+Up*(breath*2);
                Poly(cloth,[knot,knot+Up*3,tip+Up*2,tip-X*3,tip-Up*3]);
                Line(knot-X*2,knot+X*2,Gold,1.4f);
                Line(head-X*6+Up*2,head+X*6+Up*2,Steel,2);
                Jewel(head+f*5+Up*2,1.7f,Gold);
            }
            else
            {
                V brim = head+Up*1.5f;
                float width = job==MirClass.Wizard ? 14 : 12;
                Oval(brim,width,3.2f,Ink);
                Poly(civilian ? 0xffa87941 : shade,[brim-X*width,crown+Up*4,brim+X*width,brim-Up*2]);
                Poly(civilian ? 0xffdcb776 : cloth,[brim-X*width,crown+Up*4,brim-X*2]);
                Line(brim-X*width,brim-Up*2,Gold,1);
                Line(brim+X*width,brim-Up*2,Gold,1);
                if (!civilian) Jewel(crown+Up*3,1.8f,accent);
            }
        }

        V Hand(int side)
        {
            if (shooting)
            {
                float aim = Smooth(0,.34f,t)*(nocked ? 1 : 1-Smooth(.8f,1.12f,t));
                V grip = chest+f*(11+7*aim)-r*(6-3*aim)-Up*(5-6*aim);
                if (facingAway) grip+=Up*(aim*6);
                return side==-1 ? grip : grip-f*(6+13*draw)+r*(nocked ? draw*4 : 4);
            }
            float forward = 6-side*stride*.48f;
            float height = -8+side*stride*.19f;
            float lateral = 10;
            if (casting)
            {
                forward = side==1 ? 3+charge*10 : 4+charge*13;
                height += side==1 ? Sin(PI*t)*12+charge*5 : charge*7;
                lateral += Sin(PI*t)*3;
            }
            else if (melee)
            {
                float reach = side==1 ? thrust : job==MirClass.Assassin ? Smooth(.42f,.77f,t) : 0;
                forward += reach*10-(1-reach)*6;
                height += side==1 ? 13*Sin(PI*(1-t)*.76f)+2-8*reach : 4*reach;
                lateral += 3-6*reach;
            }
            else if (civilian)
            {
                forward = 7;
                lateral = 3;
                height = -6+breath;
            }
            else if (job is MirClass.Wizard or MirClass.Taoist && side==1)
            {
                forward = f.X*r.X < 0 ? .5f : 10;
                forward -= stride*.23f;
                lateral = 12;
            }
            else if (job==MirClass.Archer && side==-1)
            {
                forward = f.X*r.X > 0 ? 0 : 11;
                forward += stride*.25f;
                lateral = 12;
            }
            return chest+f*forward+r*side*lateral+Up*(height+hit*4);
        }

        void Arm(int side)
        {
            V joint=chest+shoulder*side, hand=Hand(side);
            V elbow=V.Lerp(joint,hand,.52f)+r*side*2.3f-Up*(shooting ? 2 : 5)-f*2;
            Line(joint,elbow,Ink,6);
            Line(joint,elbow,cloth,4);
            Line(elbow,hand,Ink,5.6f);
            Line(elbow,hand,Slate,3.6f);
            Line(V.Lerp(elbow,hand,.18f),V.Lerp(elbow,hand,.32f),Steel,4.2f);
            Oval(joint,4.8f,3.8f,Ink);
            Oval(joint+Up*.6f,4.2f,2.8f,job==MirClass.Warrior && !civilian ? Steel : shade);
            Line(joint-X*3+Up,joint+Up*2.5f,Gold,1.25f);
            Oval(hand,2.4f,2.4f,Ink);
            Oval(hand,1.7f,1.7f,0xffcc9168);
        }

        void Weapons()
        {
            if (civilian) return;
            switch (job)
            {
                case MirClass.Archer: Bow(); break;
                case MirClass.Wizard:
                case MirClass.Taoist: Staff(); break;
                case MirClass.Assassin: Blade(1,true); Blade(-1,true); break;
                default: Blade(1,false); break;
            }
            if (casting)
            {
                V palm=Hand(-1);
                Oval(palm,5+charge*5,4+charge*5,accent & 0x41ffffff);
                Oval(palm,4+charge*4,3+charge*4,accent,.85f);
                Jewel(palm,2+charge*2,Edge);
            }
        }

        void Blade(int side,bool shortBlade)
        {
            V hand=Hand(side);
            float swing = shortBlade && side<0 ? Smooth(.4f,.87f,t) : Smooth(.12f,.83f,t);
            if (action is MirAction.Attack2 or MirAction.Attack4) swing=1-swing;
            float length=shortBlade ? 18 : 28;
            V delta;
            if (melee)
            {
                float a = (swing-.5f)*2.6f;
                delta = f*Cos(a)+r*side*Sin(a)-Up*(Sin(a)*.82f-.18f);
                if (action is MirAction.Lunge or MirAction.DashAttack) delta=f+Up*.12f;
                delta.Y=Min(delta.Y,Max(.15f,(-hand.Y-2)/length));
            }
            else
            {
                delta=f*.75f+r*(.34f*side)+Up*(shortBlade && side<0 ? .67f : -.52f);
                delta.Y=Min(delta.Y,Max(.15f,(-hand.Y-2)/length));
            }
            V tip = hand + delta*length;
            V axis = V.Normalize(delta+Up*.001f);
            V guard = new V(-axis.Y,axis.X);
            V basePoint=hand+axis*3;
            if (melee && swing is > .05f and < .95f && action is not (MirAction.Lunge or MirAction.DashAttack))
            {
                float sign=action is MirAction.Attack2 or MirAction.Attack4 ? -1 : 1;
                float previous=(swing-.5f)*2.6f-sign*.86f;
                V tail=hand+(f*Cos(previous)+r*side*Sin(previous)-Up*(Sin(previous)*.82f-.18f))*length;
                V mid=(tip+tail)*.5f+f*2+Up*2;
                Poly(accent & 0x64ffffff,[tip,mid,tail,V.Lerp(hand,tip,.55f)]);
                Line(mid,tip,accent,1.6f);
                Line(mid,tail,accent & 0x99ffffff,.8f);
            }
            float width=shortBlade ? 1.75f : 2.45f;
            Line(hand-axis*4,basePoint,Ink,2.5f);
            Line(hand-axis*4,basePoint,Gold,1);
            Line(basePoint-guard*4,basePoint+guard*4,Gold,1.5f);
            Poly(Edge,[basePoint-guard*width,tip,basePoint+guard*width]);
            Poly(shortBlade ? accent : Steel,[basePoint,tip,basePoint+guard*width]);
        }

        void Staff()
        {
            V hand=Hand(1);
            float angle = casting ? -.35f+charge*1.18f : melee ? -.4f+thrust*1.8f : .16f+stride*.008f;
            V shaft=f*Sin(angle)+Up*Cos(angle)+r*.19f;
            if (!melee && !casting && f.X*r.X<0) shaft=Up+r*.48f;
            if (casting && f.X*r.X<0) shaft+=r*(.42f*(1-charge));
            V tip=hand+shaft*24;
            V heel=hand-shaft*Min(20,-hand.Y);
            Line(heel,tip,Ink,3);
            Line(heel,tip,Gold,1.55f);
            Line(hand+shaft*14,tip,cloth,2.7f);
            if (job==MirClass.Taoist)
            {
                V flag=tip+X*3-Up*3;
                V end=flag-Up*12-f*(3+breath*2);
                Poly(Gold,[flag,flag+X*5,end+X*5,end]);
                Line(flag+X*2-Up*2,end+X*2+Up*2,shade,1.1f);
                Line(tip-X*4,tip+X*9,Gold);
            }
            if (casting)
            {
                float radius=6+charge*7;
                Oval(tip,radius+3,radius+3,accent & 0x33ffffff);
                for(int i=0;i<4;i++)
                {
                    float a=t*PI+i*PI/2;
                    Jewel(tip+new V(Cos(a),Sin(a))*radius,1.6f,accent);
                }
            }
            Oval(tip,5.3f,5.3f,Gold,.85f);
            Jewel(tip,3.4f,accent);
            Jewel(tip,1.45f,Edge);
        }

        void Bow()
        {
            V hand=Hand(-1);
            V axis = Up*.90f + r*(Abs(f.X)<.8f ? .88f : .34f);
            V upper = hand+axis*(18-2*draw)-f*(6+draw);
            V lower = hand-axis*(18-2*draw)-f*(6+draw);
            V nock=nocked ? Hand(1) : hand-f*6;
            Line(upper,nock,Edge,.64f);
            Line(lower,nock,Edge,.64f);
            path.Rewind();
            path.MoveTo(upper.X,upper.Y);
            var bend = hand+f*6;
            path.QuadTo(bend.X,bend.Y,lower.X,lower.Y);
            c.DrawPath(path,Paint(Ink,3.4f));
            c.DrawPath(path,Paint(Gold,1.8f));
            Jewel(upper,1.35f,accent);
            Jewel(lower,1.35f,accent);
            // PlayerObject owns the projectile after release.
            if (nocked)
            {
                V arrow=nock+f*30;
                Line(nock,arrow,Edge,1.35f);
                Poly(Edge,[arrow+f*4,arrow-f*2+axis*2,arrow-f*2-axis*2]);
                Line(nock,nock+f*4+axis*2,accent,1.8f);
                Line(nock,nock+f*4-axis*2,accent,1.8f);
            }
        }
    }
}
