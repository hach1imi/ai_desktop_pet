using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HakimiDesktopPet
{
    // Only the narrow strip above the composer is rendered. Geometry and sprites are shared across frames.
    internal sealed class NightSky : FrameworkElement
    {
        internal const int SkyHeight = 114;
        private const double Ridge = SkyHeight - 4;
        private readonly BitmapSource sleep, spell, spent;
        private double time, change = -10, fade = 1;
        private int pose = -1, prior;
        private bool left, snowy;
        private readonly RotateTransform tailSwing = new RotateTransform(0, 22, -10);
        private readonly RotateTransform orbitSpin = new RotateTransform();
        private readonly ScaleTransform plane = new ScaleTransform(1, .23);
        private readonly ScaleTransform mirror = new ScaleTransform(-1, 1);
        private readonly TranslateTransform dock = new TranslateTransform();
        private readonly TranslateTransform body = new TranslateTransform();
        private readonly TranslateTransform astrolabe = new TranslateTransform(0,-7);
        private readonly RotateTransform lean = new RotateTransform(0, 0, -8);
        private readonly ScaleTransform breath = new ScaleTransform();
        private readonly RectangleGeometry restMask = new RectangleGeometry(new Rect(-54, -115, 108, 115));
        private readonly Geometry[] streaks = new Geometry[3];
        private readonly Pen[] thread = { Line("#748DF6EE",1), Line("#69CFB1FF",1), Line("#52FFF0C2",.7) };
        private Geometry bank;
        private double span;
        private readonly Random roll = new Random(327);
        private struct Spark { public double X, Y, Rate, Size, Phase; }
        private readonly Spark[] stars = new Spark[52];
        private static readonly Brush mint = Paint("#8FFFF0"), lilac = Paint("#CCB4FF"),
            gold = Paint("#FFDC93"), white = Paint("#F7FDFF"), ice = Paint("#D9EEFF"),
            dark = Paint("#302657"), blue = Paint("#7675DC"), pink = Paint("#FF94BB");
        private static readonly Brush emerald = Glow("#8067FFE1"), mist = Glow("#5C8570F4"), haze = Glow("#662D255E");
        private static readonly Pen fine = Line("#89C6B7FF",.75), shine = Line("#CF9BFFEE",1),
            rim = Line("#E6FFF0BC",1), outline = Line("#3B275D",1.6), frost = Line("#B4FFFFFF",.7);
        private static readonly Geometry moon = Shape("M3,-11 A11,11 0 1 0 10,6 A10,10 0 0 1 3,-11Z");
        private static readonly Geometry tail = Shape("M15,-2 C41,4 67,-4 64,-24 C63,-34 54,-31 54,-23 C54,-14 41,-12 20,-19Z");
        private static readonly Geometry tailSheen = Shape("M26,-15 Q54,-6 57,-24 Q58,-29 61,-27 Q62,-7 31,-7 Z");
        private static readonly Geometry tailBands = Shape("M44,-13 Q49,-10 48,-4 M50,-16 Q54,-14 55,-8 M54,-21 Q58,-19 62,-19");
        private static readonly Pen scales = Line("#A39967D5",1.3);
        private static readonly DrawingGroup wheel = Wheel();
        private readonly TranslateTransform crescent = new TranslateTransform();
        private readonly TranslateTransform[] glints = new TranslateTransform[96];
        private readonly ScaleTransform[] sizes = new ScaleTransform[96];
        private int slot;
        private static readonly Geometry jewel = Shape("M0,-1 C.15,-.25 .22,-.17 .8,0 C.22,.14 .13,.2 0,1 C-.14,.2 -.22,.14 -.8,0 C-.22,-.17 -.15,-.25 0,-1 Z");
        private static readonly Geometry zed = Shape("M-3,-2.5 L3,-2.5 -3,2.5 3,2.5");
        private static readonly Pen whisper = Line("#B6EDFF",1.45);
        private readonly TranslateTransform[] snores = { new TranslateTransform(), new TranslateTransform(), new TranslateTransform() };
        private readonly RotateTransform tilt = new RotateTransform(-12);

        public NightSky(Func<string,BitmapSource> art)
        {
            sleep = art("astra_empty.png");
            spell = art("astra_happy.png");
            spent = art("astra_aba.png");
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
            ClipToBounds = true;
            for (int i=0; i<stars.Length; ++i)
                stars[i] = new Spark { X=roll.NextDouble(), Y=roll.NextDouble(), Rate=.5+roll.NextDouble(),
                    Size=.55+roll.NextDouble()*.95, Phase=roll.NextDouble()*6.28 };
            for (int i=0; i<glints.Length; ++i)
            {
                glints[i] = new TranslateTransform();
                sizes[i] = new ScaleTransform();
            }
        }

        private static Brush Paint(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b;
        }
        private static Brush Glow(string hex)
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            var b = new RadialGradientBrush(c, Color.FromArgb(0,c.R,c.G,c.B)); b.Freeze(); return b;
        }
        private static Pen Line(string hex, double width)
        {
            var p = new Pen(Paint(hex), width);
            p.StartLineCap = p.EndLineCap = PenLineCap.Round;
            p.LineJoin = PenLineJoin.Round;
            p.Freeze(); return p;
        }
        private static Geometry Shape(string data)
        {
            var g = Geometry.Parse(data); g.Freeze(); return g;
        }
        private static Point P(double x,double y) { return new Point(x,y); }
        private static Point Polar(int i,double radius)
        {
            double a = i * Math.PI / 24;
            return P(Math.Cos(a)*radius,Math.Sin(a)*radius);
        }
        private static DrawingGroup Wheel()
        {
            var g = new DrawingGroup();
            using (var c = g.Open())
            {
                c.DrawEllipse(null, shine, P(0,0),61,61);
                c.DrawEllipse(null, fine, P(0,0),53,53);
                c.DrawEllipse(null, rim, P(0,0),46,46);
                for (int i=0; i<48; ++i)
                {
                    c.DrawLine(i%4==0 ? rim : fine,Polar(i,i%4==0?51:56),Polar(i,60));
                    if (i%8==0)
                    {
                        c.DrawLine(shine,Polar(i,46),Polar(i+16,46));
                        c.DrawEllipse(gold,null,Polar(i,62),2.4,2.4);
                    }
                }
            }
            g.Freeze(); return g;
        }

        internal void Animate(double t, string mood, bool onLeft, bool snow, bool hover)
        {
            int state = mood=="aba" ? 2 : mood=="working" ? 1 : 0;
            if (pose != state)
            {
                prior = pose < 0 ? state : pose;
                pose = state;
                change = t;
            }
            fade += ((hover ? .09 : 1)-fade)*.33;
            time = t; left = onLeft; snowy = snow;
            InvalidateVisual();
        }

        // Build the terrain once per size change. All positions are WPF device independent units.
        private void Terrain(double w)
        {
            span = w;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(P(14,Ridge+1),true,true);
                c.QuadraticBezierTo(P(24,Ridge-5),P(34,Ridge-4),true,false);
                int n = Math.Max(4,(int)(w/21));
                double step = (w-68)/n;
                for (int i=1; i<=n; ++i)
                {
                    double x = 34+step*i;
                    c.QuadraticBezierTo(P(x-step*.5,Ridge-4+Math.Sin(i*6.7)*2),
                        P(x,Ridge-4+Math.Cos(i*3.57)),true,false);
                }
                c.QuadraticBezierTo(P(w-24,Ridge-5),P(w-14,Ridge+1),true,false);
            }
            g.Freeze(); bank = g;
            for (int i=0; i<3; ++i)
            {
                var line = new StreamGeometry();
                using (var c = line.Open())
                {
                    c.BeginFigure(P(18,Ridge-.5),false,false);
                    c.BezierTo(P(w*.27,Ridge-14+i*6),P(w*.64,Ridge+9-i*6),P(w-18,Ridge-1),true,false);
                }
                line.Freeze(); streaks[i]=line;
            }
        }

        private void Flash(DrawingContext c, double x, double y, double r, Brush color)
        {
            if (slot>=glints.Length) return;
            var offset = glints[slot]; var scale = sizes[slot++];
            offset.X=x; offset.Y=y;
            scale.ScaleX=scale.ScaleY=r;
            c.PushTransform(offset); c.PushTransform(scale);
            c.DrawGeometry(color,null,jewel);
            c.Pop(); c.Pop();
        }

        internal const double CenterAboveFeet = 36;
        internal const double Feet = Ridge-3;
        internal bool InFlight;
        internal double LandedAt = -100;
        private readonly ScaleTransform landing = new ScaleTransform();

        internal static double Seat(double w,bool onLeft)
        {
            double pos=Math.Min(102,w*.32);
            return onLeft?pos:w-pos;
        }

        // The travelling window draws the very same pose as the strip.
        // Its origin is the centre of the girl, 36 DIPs above her paws.
        internal int DockPose { get { return time-LandedAt<.53 ? 0 : Math.Max(0,pose); } }
        internal void Arrival(DrawingContext c,double t,bool onLeft,bool snow,int state=0)
        {
            time=t; left=onLeft; snowy=snow; slot=0;
            dock.X=0; dock.Y=CenterAboveFeet;
            c.PushTransform(dock);
            Dragon(c,state,0);
            c.Pop();
        }

        protected override void OnRender(DrawingContext c)
        {
            double w = ActualWidth;
            if (w<210 || pose<0) return;
            if (span!=w) Terrain(w);
            slot=0;
            double x = Seat(w,left);
            c.PushOpacity(fade);
            c.DrawEllipse(haze,null,P(w*.5,Ridge),w*.53,21);
            c.DrawEllipse(mist,null,P(x,Ridge-15),116,64);
            Sky(c,w);
            for (int i=0;i<3;i++) c.DrawGeometry(null,thread[i],streaks[i]);
            if (snowy) c.DrawGeometry(ice,frost,bank);
            if (InFlight) { c.Pop(); return; }
            dock.X=x; dock.Y=Feet;
            c.PushTransform(dock);
            double phase = Math.Min(1,(time-change)/.34);
            int state = phase < .45 ? prior : pose;
            double dip = prior!=pose ? Math.Sin(phase*Math.PI) : 0;
            double age=Math.Max(0,time-LandedAt);
            if (age<.65)
            {
                // Compress on impact and spring back before resuming the live mood.
                state=age<.53?0:state;
                dip=pose==0?0:Math.Sin(PearlDragon.Step(age,.41,.65)*Math.PI);
                double pulse=Math.Sin(age*19)*Math.Exp(-age*7);
                landing.ScaleX=1+.14*pulse;
                landing.ScaleY=1-.29*pulse;
                for (int i=0; i<8; ++i)
                {
                    double p=age/.65;
                    Flash(c,(i%2==0?-1:1)*(12+5*i+p*48),-3-(i%3+1)*30*p*(1-p),5*(1-p),i%3==0?mint:gold);
                }
                c.PushTransform(landing);
            }
            c.PushOpacity(1-dip*.75);
            Dragon(c,state,dip);
            c.Pop(); c.Pop();
            if (age<.65) c.Pop();
            c.Pop();
        }

        private void Sky(DrawingContext c,double w)
        {
            double mx = left ? w-47 : 47;
            if (w>340)
            {
                crescent.X=mx; crescent.Y=Ridge-22+Math.Sin(time*.9)*1.4;
                c.PushTransform(crescent);
                c.DrawEllipse(mist,null,P(0,0),32,26);
                c.DrawGeometry(gold,null,moon);
                Flash(c,5,-4,4.4,mint);
                Flash(c,-13,-11,2.6,white);
                c.Pop();
                Point a=P(mx,Ridge-4);
                for (int i=0;i<5;i++)
                {
                    double direction=left?-1:1;
                    Point b=P(mx+direction*(24+i*21),Ridge-9-14*(1+Math.Sin(2.35*i)));
                    c.DrawLine(fine,a,b);
                    Flash(c,b.X,b.Y,i==2?5:2.7,i==2?mint:lilac);
                    a=b;
                }
            }
            int count=Math.Min(stars.Length,(int)(w/14));
            for (int i=0;i<count;++i)
            {
                Spark s=stars[i];
                double drift=(s.Y + time*.077*s.Rate)%1;
                double y=Ridge-(1-drift)*(snowy?98:78);
                double x=10+s.X*(w-20)+6*Math.Sin(time*s.Rate+s.Phase);
                double intensity=Math.Sin(Math.PI*drift)*(.71+.29*Math.Sin(time*2+s.Phase));
                c.PushOpacity(intensity*(snowy?.85:.66));
                if (i%6==0) Flash(c,x,y,3.4*s.Size,i%12==0?mint:gold);
                else c.DrawEllipse(snowy ? white : i%2==0?lilac:mint,null,P(x,y),s.Size,s.Size);
                c.Pop();
            }
            double q=(time+2)%13;
            if (q<1.35)
            {
                double u=q/1.35;
                double x=w*(.76-.46*u), y=10+u*77;
                c.PushOpacity(Math.Sin(Math.PI*u));
                for (int i=0;i<12;i++)
                {
                    c.PushOpacity(1-i/12.0);
                    c.DrawLine(shine,P(x+6*i,y-2*i),P(x+6*i+6,y-2*i-2));
                    c.Pop();
                }
                Flash(c,x,y,6,white);
                c.Pop();
            }
        }

        private void Dragon(DrawingContext c,int state,double dip)
        {
            bool work = state==1, tired = state==2;
            double wave = Math.Sin(time*(work?2.8:1.65));
            double rise = work ? 9+wave*2.8 : tired ? 1 : 0;
            double size = work ? 84 : tired ? 83 : 93;
            BitmapSource frame = (work ? spell : tired ? spent : sleep) ?? sleep ?? spell;
            if (frame==null) return;
            c.DrawEllipse(haze,null,P(0,-1),67,7);
            c.DrawEllipse(emerald,null,P(0,-3),63,6);
            if (work)
            {
                orbitSpin.Angle = (time*34)%360;
                c.PushTransform(astrolabe); c.PushTransform(plane); c.PushTransform(orbitSpin);
                c.DrawDrawing(wheel);
                c.Pop(); c.Pop(); c.Pop();
            }
            body.Y=-rise+dip*5;
            lean.Angle=work?wave*2:tired?wave*4:-7+wave*1.5;
            breath.ScaleY=1+wave*.014-dip*.07;
            c.PushTransform(body);
            if (!work && !tired)
            {
                // The tail pivots independently, concealed behind the pillow at its base.
                if (left) c.PushTransform(mirror);
                tailSwing.Angle=wave*9-4;
                c.PushTransform(tailSwing);
                c.DrawGeometry(lilac,outline,tail);
                c.DrawGeometry(ice,null,tailSheen);
                c.DrawGeometry(null,scales,tailBands);
                Flash(c,60,-28,7.3,dark);
                Flash(c,60,-28,5.3,gold);
                Flash(c,60,-28,2.6,white);
                c.Pop();
                if (left) c.Pop();
            }
            c.PushTransform(breath);
            if (!work && !tired) c.PushClip(restMask);
            c.PushTransform(lean);
            double artW=size*frame.PixelWidth/frame.PixelHeight;
            double top = work || tired ? -size : -size*.785;
            c.DrawImage(frame,new Rect(-artW*.5,top,artW,size));
            if (work)
            {
                double cy=top+size*.61;
                c.DrawEllipse(emerald,null,P(0,cy),24+wave*5,24+wave*5);
                Flash(c,0,cy,6+wave*1.8,white);
            }
            if (snowy)
            {
                for (int k=0;k<2;++k)
                {
                    double sign=k==0?-1:1;
                    double hx=artW*(tired?.31:.30)*sign;
                    double hy=top+size*.098;
                    c.DrawLine(outline,P(hx-4,hy-2*sign),P(hx+4,hy+2*sign));
                    for(int j=0;j<3;j++)
                    {
                        double px=hx+(j-1)*3.7, py=hy+sign*(j-1)*1.6;
                        bool lit=((int)(time*3)+j+k)%2==0;
                        Brush color=j==0?pink:j==1?gold:mint;
                        if (lit) c.DrawEllipse(j==2?emerald:mist,null,P(px,py),7,7);
                        c.DrawEllipse(lit?color:blue,null,P(px,py),1.65,1.65);
                        if (lit) c.DrawEllipse(white,null,P(px,py-.4),.7,.7);
                    }
                }
            }
            c.Pop();
            if (!work && !tired) c.Pop();
            c.Pop();
            c.Pop();
            if (!work && !tired)
            {
                c.DrawEllipse(snowy?ice:lilac,null,P(0,-.7),43,2.3);
                c.DrawLine(frost,P(-33,-1),P(32,-1));
                for(int i=0;i<3;i++)
                {
                    double u=(time*.35+i/3.0)%1;
                    snores[i].X=(left?1:-1)*(43+u*15+3*Math.Sin(u*6));
                    snores[i].Y=-39-31*u;
                    c.PushOpacity(Math.Sin(u*Math.PI));
                    c.PushTransform(snores[i]); c.PushTransform(tilt);
                    c.DrawGeometry(null,whisper,zed);
                    c.Pop(); c.Pop(); c.Pop();
                }
            }
            if (work)
            {
                for(int i=0;i<7;i++)
                {
                    double u=(time*.42+i/7.0)%1;
                    double px=(i%2==0?1:-1)*(41+u*12+9*Math.Sin(i+u*4));
                    Flash(c,px,-10-u*75,Math.Sin(u*Math.PI)*5,i%2==0?gold:mint);
                }
            }
            else if (tired)
            {
                for (int i=0;i<3;i++)
                    Flash(c,Math.Cos(time*2+i*2.094)*33,-90+Math.Sin(time*2+i*2.094)*4,4.6,gold);
            }
        }
    }
}
