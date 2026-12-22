using System;
using System.Windows;
using System.Windows.Media;

namespace HakimiDesktopPet
{
    // Vector cels for the flight only. Origin at the centre of the rib cage.
    // The shoulder, wing wrist, mane and tail joints move in local coordinates.
    internal sealed class PearlDragon
    {
        private static Color C(string s) { return (Color)ColorConverter.ConvertFromString(s); }
        private static Brush Ink(string s)
        {
            var b = new SolidColorBrush(C(s)); b.Freeze(); return b;
        }
        private static Brush Wash(string a,string b,string c)
        {
            var g = new LinearGradientBrush(C(a),C(c),90);
            g.GradientStops.Add(new GradientStop(C(b),.61)); g.Freeze(); return g;
        }
        private static Brush Glow(string tint)
        {
            Color v=C(tint);
            var g=new RadialGradientBrush(v,Color.FromArgb(0,v.R,v.G,v.B)); g.Freeze(); return g;
        }
        private static Pen Edge(string color,double width)
        {
            var p=new Pen(Ink(color),width){LineJoin=PenLineJoin.Round,StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
            p.Freeze(); return p;
        }
        private static DrawingGroup Cel(Action<DrawingContext> strokes)
        {
            var g=new DrawingGroup();
            using(var c=g.Open()) strokes(c);
            g.Freeze(); return g;
        }
        private static void Path(DrawingContext c, Brush fill, Pen line, string d)
        { c.DrawGeometry(fill,line,Geometry.Parse(d)); }
        private static void Oval(DrawingContext c, Brush b,double x,double y,double rx,double ry)
        { c.DrawEllipse(b,null,new Point(x,y),rx,ry); }

        private static readonly Brush
            white=Ink("#FFFFFF"), glint=Ink("#FFF8CE"),
            mint=Ink("#92FFEA"), shade=Ink("#211B45"),
            pearl=Wash("#FFFFFF","#FAF6FF","#D8C8FF"), tuft=Wash("#FFFDFB","#E4DCFF","#A795EB"),
            scale=Wash("#ECE7FF","#CAB9FF","#9586E2"), wing=Wash("#393679","#7461C6","#C98EF6"),
            deep=Wash("#574181","#444398","#241E59"), gold=Wash("#FFFDD1","#FFC966","#EC8849"),
            sea=Wash("#EAFFFF","#52FADB","#218EB4"), nacre=Wash("#FAFFFF","#9AF3FF","#7989EC"),
            fog=Glow("#AE887BFF"), halo=Glow("#A654FFDE"), gleam=Glow("#C5FFEF9D");
        private static readonly Pen
            border=Edge("#352052",1.85), thin=Edge("#402659",1.2),
            frost=Edge("#FFFEFF",1.5), metal=Edge("#844653",1.1),
            shine=Edge("#FFF6B6",.95), aura=Edge("#928FDFFF",1), rim=Edge("#8FA2FFF5",.9);

        private static readonly Pen
            contour=Edge("#2B1C4E",2.85), line=Edge("#352154",2.0),
            lilac=Edge("#967BCE",1.45), light=Edge("#F8FFFF",2.4), gilt=Edge("#744456",1.6);
        private static readonly Brush
            petals=Wash("#FFFFFF","#E0E0FF","#AD96F0");

        private static readonly DrawingGroup diamond=Cel(c=>{
            Path(c,deep,border,"M0,-43 L27,-8 15,15 0,41 -15,15 -27,-8Z");
            Path(c,sea,shine,"M0,-39 L23,-8 0,35 -23,-8Z");
            Path(c,white,null,"M0,-38 L0,-16 -22,-8Z");
            Path(c,Ink("#66D6EE"),null,"M0,-38 L0,-16 22,-8Z");
            Path(c,Ink("#2DA1BB"),null,"M0,35 L0,10 -22,-8Z");
            Path(c,mint,null,"M0,35 L0,10 22,-8Z");
            Path(c,sea,shine,"M0,-25 L14,-6 0,21 -14,-6Z");
            Path(c,glint,metal,"M0,-26 L4,-9 23,-5 4,-1 0,16 -4,-1 -23,-5 -4,-9Z");
            Path(c,gold,null,"M0,-5 L0,15 -4,-1 -21,-5Z M0,-5 L0,-24 4,-9 21,-5Z");
            Oval(c,white,0,-5,4,4);
        });
        private static readonly DrawingGroup spark=Cel(c=>
            Path(c,glint,null,"M0,-1 Q.1,-.1 .8,0 Q.1,.1 0,1 Q-.1,.1 -.8,0 Q-.1,-.1 0,-1Z"));
        // Reuse the transforms. No path parsing, new visuals or bitmap decoding during animation.
        private readonly MatrixTransform[] joints=new MatrixTransform[100];
        private readonly StarDragonArt celestial=new StarDragonArt();
        private int index;
        public PearlDragon()
        {
            for(int i=0;i<joints.Length;i++) joints[i]=new MatrixTransform();
        }
        private void At(DrawingContext c, double x, double y, double angle=0, double sx=1, double sy=1)
        {
            Matrix m=Matrix.Identity;
            m.Scale(sx,sy);
            if(angle!=0) m.Rotate(angle);
            m.Translate(x,y);
            var joint=joints[index++];
            joint.Matrix=m; c.PushTransform(joint);
        }
        private void Ray(DrawingContext c,double x,double y,double size)
        {
            At(c,x,y,0,size,size); c.DrawDrawing(spark); c.Pop();
        }
        public static double Unit(double v) { return Math.Max(0,Math.Min(1,v)); }
        public static double Step(double t,double from,double to)
        {
            double u=Unit((t-from)/(to-from)); return u*u*(3-2*u);
        }

        // Used for the visible placeholder and the brief transformation flare.
        public void Gem(DrawingContext c,double t,double power)
        {
            index=0;
            double bob=Math.Sin(2.6*t);
            At(c,0,4*bob);
            Oval(c,fog,0,3,75,69); Oval(c,halo,0,-2,56+3*bob,60+5*bob);
            At(c,0,0,13+6*bob);
            c.DrawEllipse(null,rim,new Point(),48,48);
            c.DrawEllipse(null,aura,new Point(),44,44);
            for(int i=0;i<8;i++)
            {
                double a=i*Math.PI/4;
                Ray(c,48*Math.Cos(a),48*Math.Sin(a),i%2==0?6:3.2);
            }
            c.Pop();
            At(c,0,0,-20+3*bob);
            c.DrawEllipse(null,shine,new Point(),61,17);
            c.Pop();
            At(c,0,0,4*bob,1+.05*bob,1);
            c.DrawDrawing(diamond);
            c.Pop();
            for(int i=0;i<3;i++)
            {
                double a=2.094*i+t*1.65;
                double x=57*Math.Cos(a),y=17*Math.Sin(a)-x*.33;
                Oval(c,gleam,x,y,10,10);
                Ray(c,x,y,5+Math.Sin(a));
            }
            Oval(c,halo,0,0,42*power,52*power);
            c.Pop();
        }


        private static readonly Brush
            silk=Wash("#FFFFFF","#F7EEFF","#CEB4FF"),
            moonlight=Wash("#FDF9FF","#E0CCFF","#998CE3"),
            orchid=Wash("#4E2488","#9B56EE","#FFAEEB"),
            blush=Glow("#EAFF9EC9");
        private static readonly Pen
            whisker=Edge("#A67EC8",1.3), soft=Edge("#2F1E52",2.6);

        // Separate locks move about the neck, not about the centre of the face.
        private static readonly DrawingGroup mane=Cel(c=>{
            Path(c,moonlight,soft,"M-2,-16 C36,-38 62,4 98,-12 Q86,12 63,14 Q79,22 92,16 C76,39 46,18 28,31 Q54,28 65,45 Q48,40 30,49 Q16,54 2,44 Q14,55 31,53 C8,69 -34,46 -26,18Z");
            Path(c,silk,null,"M2,-10 C28,-28 60,4 87,-5 Q62,15 35,4 Q62,21 79,21 C54,28 40,10 13,35 Q27,26 48,35 Q25,36 23,44 Q-6,48 -6,26Z");
            Path(c,null,whisker,"M24,8 Q47,20 70,20 M8,41 Q16,35 32,32 M-2,44 Q6,56 18,58");
            Path(c,null,light,"M24,-6 Q38,-4 46,2 M30,16 L42,17 M9,32 L18,28");
        });
        private static readonly DrawingGroup ear=Cel(c=>{
            Path(c,pearl,soft,"M14,-22 C31,-52 66,-34 90,-55 C81,-31 69,-25 51,-20 Q62,-17 72,-22 Q56,-4 22,-4Z");
            Path(c,moonlight,lilac,"M31,-26 Q45,-38 75,-44 C59,-29 46,-23 36,-18 Q51,-20 58,-17 Q46,-11 31,-12Z");
            Path(c,null,frost,"M40,-30 L60,-38 M35,-18 Q42,-25 50,-26");
            Path(c,gold,gilt,"M55,-29 L59,-32 64,-24 59,-22Z");
            Oval(c,glint,59,-27,1.4,1.7);
        });

        private static readonly DrawingGroup face=Cel(c=>{
            // Far curved pearlescent horn and soft ear-fin.
            Path(c,moonlight,soft,"M-39,-36 Q-50,-49 -48,-61 Q-54,-71 -50,-79 Q-49,-86 -57,-95 Q-33,-86 -32,-67 L-20,-48Z");
            Path(c,white,null,"M-46,-62 Q-52,-69 -46,-78 L-50,-89 Q-39,-81 -39,-72 Q-46,-71 -46,-62Z");
            Path(c,null,lilac,"M-48,-59 Q-42,-66 -33,-63 M-48,-72 Q-42,-76 -37,-75");
            Path(c,gold,gilt,"M-46,-49 Q-41,-61 -27,-57 L-25,-53 Q-38,-56 -44,-44Z");
            Path(c,tuft,soft,"M-44,-22 Q-61,-37 -74,-34 Q-70,-19 -54,-12 L-62,-10 Q-56,-3 -46,-4Z");

            // Cute rounded chibi baby-dragon head with a compact, soft, tapered snout.
            Path(c,pearl,soft,"M-55,5 C-57,-18 -44,-48 -11,-53 C23,-58 43,-30 37,5 C33,28 11,43 -18,44 C-41,45 -57,39 -64,29 C-71,19 -68,8 -55,5 Z");
            Path(c,petals,null,"M-61,28 C-56,39 -38,42 -16,41 C10,39 27,25 32,2 C37,-15 32,12 18,28 C2,44 -28,45 -48,40 C-57,38 -62,33 -61,28 Z");
            Path(c,moonlight,null,"M-52,-10 C-49,-34 -32,-46 -8,-49 L19,-28 C-8,-33 -30,-23 -52,-10 Z");
            Path(c,white,null,"M-47,-6 Q-43,-16 -37,-16 L-34,-10 -41,-4 Z");

            // Soft plush cheek fur tufts and silky swept forelock bangs.
            Path(c,silk,line,"M21,-14 C21,9 29,17 47,12 Q41,24 27,24 Q37,31 48,28 Q33,44 10,34 Q16,42 26,41 Q9,51 -10,38 Q10,33 15,14 Z");
            Path(c,moonlight,null,"M21,9 Q27,18 37,16 Q29,22 21,18 Q26,30 40,30 Q27,35 14,26 Q13,34 18,37 L5,34 Q18,27 21,9 Z");
            Path(c,null,frost,"M24,26 L32,29 M10,34 L14,35");

            // Silky rounded bangs & cute ahoge curl matching Astra's fluffy hair.
            Path(c,silk,line,"M-51,-18 C-47,-36 -35,-53 -14,-57 C-27,-75 -4,-88 8,-75 C-11,-79 -7,-62 1,-60 C24,-62 37,-43 37,-23 Q34,-11 39,-7 Q20,-5 11,-25 Q14,-15 2,-20 Q-8,-26 -14,-36 Q-20,-22 -34,-21 Q-28,-29 -26,-36 Q-39,-22 -51,-18 Z");
            Path(c,moonlight,null,"M-44,-24 Q-32,-34 -29,-42 Q-27,-34 -33,-27 Q-19,-38 -13,-48 Q-10,-39 -20,-26 Q-10,-32 -7,-43 Q5,-24 13,-20 Q3,-34 8,-45 Q15,-26 31,-18 Q23,-33 23,-45 C9,-57 -13,-57 -31,-45 Q-40,-36 -44,-24 Z");
            Path(c,white,null,"M-24,-49 Q-13,-57 -3,-55 L-6,-51 Q-15,-50 -18,-44 Z");
            Path(c,null,light,"M-35,-34 L-31,-39 M-3,-45 Q1,-38 6,-36");

            // Little golden forehead star charm tucked neatly above the bangs.
            Path(c,gold,metal,"M-18,-47 L-16.2,-41 -11,-39.5 -16.2,-38 -18,-32 -19.8,-38 -25,-39.5 -19.8,-41 Z");
            Oval(c,white,-18,-39.5,1.5,1.8);

            // Near curved pearlescent horn with two delicate gold rings.
            Path(c,tuft,soft,"M8,-40 Q10,-60 25,-64 Q30,-73 40,-77 Q49,-83 49,-99 Q61,-90 58,-72 Q60,-59 50,-50 Q48,-36 29,-27 Z");
            Path(c,white,null,"M13,-48 Q17,-58 28,-61 Q28,-67 38,-71 Q47,-76 50,-93 Q56,-79 47,-70 Q52,-68 44,-59 Q31,-58 26,-47 Z");
            Path(c,null,whisker,"M23,-63 Q38,-68 49,-50 M40,-76 Q50,-77 57,-68 M49,-86 Q53,-88 56,-81");
            Path(c,gold,gilt,"M9,-46 Q25,-58 45,-40 L39,-35 Q24,-49 10,-39 Z M29,-70 Q44,-73 55,-57 L52,-53 Q46,-66 27,-66 Z");
            Path(c,null,shine,"M16,-46 Q25,-50 38,-43 M33,-68 L39,-67");
            Oval(c,white,27,-45,2.5,1.6);
        });

        private static readonly DrawingGroup muzzle=Cel(c=>{
            // Warm rosy cheek blushes + cute anime blush marks.
            Oval(c,blush,5,21.5,14.5,6.2);
            Oval(c,blush,-52,18.5,7.5,4.0);
            Path(c,null,Edge("#F288B8",1.55),"M-2,20.5 L-4,23.5 M3,20 L1,23.5 M8,20 L6,23.5");
            // Soft pearl muzzle sheen & tiny delicate nostrils cleanly forward on the nose tip.
            Oval(c,white,-59,11,3.8,1.6);
            Oval(c,Ink("#8A6BB5"),-63.5,14.8,1.35,0.95);
            Oval(c,Ink("#8A6BB5"),-58.2,15.3,1.4,0.95);
            // Sweet compact cat-like baby-dragon smile with one dainty cute fang!
            Path(c,white,Edge("#3B245A",1.35),"M-42,25.5 Q-40.8,30.2 -38,29.8 L-37,24.8 Z");
            Path(c,null,Edge("#352154",1.85),"M-60,23.2 C-55,27.8 -46.5,27.4 -41.5,24.6 C-36.5,27.4 -29,26 -24.5,22.8");
            Path(c,null,frost,"M-51,33 Q-45,35 -40,33");
        });
        private static readonly DrawingGroup closedEye=Cel(c=>{
            Path(c,shade,null,"M-35,4 Q-18,-9 -1,4 Q-18,-1.5 -35,4 Z");
            Path(c,null,Edge("#6E5496",1.45),"M-31,-14 Q-18,-19 -5,-14");
        });
        private static readonly Geometry eyeCut=Geometry.Parse("M-34,6 C-33,-13 -14,-18 1,-10 C5,7 -2,19 -17,19 C-29,19 -35,13 -34,6 Z");
        private static readonly DrawingGroup iris=Cel(c=>{
            c.DrawEllipse(orchid,Edge("#4E2B7A",1.15),new Point(),14.2,16.2);
            Path(c,Ink("#FFB6F4"),null,"M-13,5.5 Q0,15 13,5.5 Q7.5,15.5 0,15.5 Q-7.5,15.5 -13,5.5 Z");
            Oval(c,shade,-1,-1.5,6.6,9.0);
            Oval(c,white,-5.8,-5.2,4.8,4.9);
            Path(c,glint,null,"M5.8,-6.5 L7.0,-2.0 11.2,-0.8 7.0,0.4 5.8,5.2 4.6,0.4 0.4,-0.8 4.6,-2.0 Z");
            Oval(c,mint,-4.2,10.5,4.4,1.9);
            Oval(c,white,-9.2,4.2,1.7,1.7);
            Oval(c,white,6.8,7.0,1.6,1.6);
        });
        private static readonly DrawingGroup brow=Cel(c=>{
            // Authentic glossy anime upper lash with soft winged tip — NO heavy goggle border underneath!
            Path(c,shade,null,"M-36,4 C-33,-15 -14,-20 1,-12 L8,-16 L4,-10 L9,-10.5 L2,-6 C-1,-9.5 -6,-11.5 -13,-12 C-24,-13 -33,-5 -36,4 Z");
            // Whisper-thin delicate lower lash accent + gentle raised pastel-violet eyebrow.
            Path(c,null,Edge("#73539E",1.1),"M-29,17.2 Q-17,20.5 -4,16.2");
            Path(c,null,Edge("#6B4E94",1.45),"M-30,-18.5 Q-17,-24 -4,-18");
        });
        private static readonly DrawingGroup pin=Cel(c=>{
            Path(c,deep,line,"M-4,4 Q19,-26 33,-17 Q42,-4 19,3 L38,15 26,16 27,25 0,10Z");
            Path(c,null,shine,"M8,2 Q30,-14 34,-10 M7,3 L28,16");
            c.DrawEllipse(gold,line,new Point(),14,14);
            c.DrawEllipse(deep,null,new Point(),11.5,11.5);
            Path(c,gold,gilt,"M0,-21 L5,-5 19,0 5,5 0,21 -5,5 -19,0 -5,-5Z");
            Path(c,white,null,"M0,-17 L0,0 -16,0 -4,-3Z M16,0 L0,0 0,17 4,3Z");
            Oval(c,white,0,0,2.8,2.8);
            Path(c,sea,gilt,"M0,18 Q14,30 0,35 Q-13,31 0,18Z");
            Oval(c,white,-2,26,2,2.6);
        });
        private void Eye(DrawingContext c,double glance,double lid,bool far)
        {
            if(lid<.50)
            {
                c.DrawDrawing(closedEye);
                return;
            }
            At(c,0,3*(1-lid),0,1,lid);
            // Soft unbordered sclera so eyes blend gently into the cheeks instead of looking like round goggles.
            c.DrawGeometry(white,null,eyeCut);
            c.PushClip(eyeCut);
            // The eyelid closes over the iris; its diameter stays constant.
            At(c,far?-17-2*glance:-19+3*glance,(1+3*glance-3*(1-lid))/lid,0,far?-.92:1,1/lid);
            c.DrawDrawing(iris); c.Pop(); c.Pop();
            c.DrawDrawing(brow);
            c.Pop();
        }

        private void Head(DrawingContext c,double t,double flap)
        {
            // Chin up on takeoff, then glance down towards the landing point.
            double glance=Step(t,.94,1.42);
            double angle=4+2*flap-11*glance;
            double lid=1-.94*Step(t,.82,.892)*(1-Step(t,.90,.99));
            At(c,-86,-22+2*flap,angle,1.02,1.02);
            At(c,6,3,-5+6*Math.Sin(t*8-.7),1,.91); c.DrawDrawing(mane); c.Pop();
            At(c,0,0,4*Math.Sin(t*7)); c.DrawDrawing(ear); c.Pop();
            c.DrawDrawing(face);
            At(c,-56,0,-2,-.45,.80); Eye(c,glance,lid,true); c.Pop();
            At(c,12,2,3,.95,.96); Eye(c,glance,lid,false); c.Pop();
            c.DrawDrawing(muzzle);
            At(c,29,-22,6+4*Math.Sin(6*t),.94,.94);
            c.DrawDrawing(pin);
            Ray(c,-7,-6,2.7+3*Step(Math.Sin(8*t),.6,1));
            c.Pop(); c.Pop();
        }
        private static readonly DrawingGroup torso=Cel(c=>{
            // Soft rounded pearlescent dorsal tufts (instead of sharp saw-teeth).
            Path(c,scale,contour,"M-24,-24 Q-4,-34 8,-44 Q16,-33 34,-36 Q46,-36 52,-30 Q66,-28 74,-22 L72,6 -4,18 Z");
            Path(c,pearl,contour,"M-66,-14 Q-49,-52 14,-36 Q66,-38 86,15 L77,32 Q62,28 48,40 C2,67 -56,55 -68,21 Z");
            Path(c,petals,null,"M-49,-4 Q-18,-34 21,-30 Q58,-34 74,1 L44,8 28,31 -27,28 Z");
            Path(c,scale,null,"M-41,15 C14,18 40,-16 71,6 Q70,29 33,37 C11,55 -28,55 -41,33 Z");
            Path(c,Ink("#FFF4E2"),line,"M-44,19 Q-29,40 26,35 L46,39 Q-4,70 -50,39 Z");
            Path(c,null,Edge("#DCA99D",1.7),"M-20,32 L-27,48 M-5,35 L-10,52 M9,36 L8,53 M22,36 L24,49");
            Path(c,null,light,"M22,22 L28,25 33,22 M18,28 L22,31 25,30 M44,-14 L49,-13 53,-16");
            // Soft neck ruff, gold collar and a four-point star at the throat.
            Path(c,deep,line,"M-28,-31 Q2,-16 -22,23 L-40,34 -62,19 Z");
            Path(c,null,shine,"M-22,-20 Q-7,0 -32,25");
            Path(c,pearl,line,"M-26,-18 Q-15,-9 -20,1 L-10,0 Q-13,12 -24,17 L-18,22 Q-28,31 -42,31 L-36,38 Q-48,40 -61,27 L-59,3 Z");
            Path(c,gold,gilt,"M-36,9 L-19,23 -37,45 -51,26 Z");
            Path(c,sea,thin,"M-36,14 L-24,24 -37,39 -47,26 Z");
            Path(c,glint,null,"M-36,15 L-34,24 -25,24 -34,27 -37,39 -38,28 -47,26 -39,23 Z");
        });

        // Cute plush tucked baby-dragon forepaw (soft rounded cat-dragon toes, no spiky lizard claws!).
        private static readonly DrawingGroup foreleg=Cel(c=>{
            Path(c,pearl,contour,"M-13,-7 C-8,-20 9,-16 15,-4 C21,7 14,18 6,24 C4,34 -6,42 -18,40 C-28,38 -31,29 -25,22 L-19,10 C-21,2 -17,-3 -13,-7 Z");
            Path(c,petals,null,"M-10,-8 Q9,-4 5,9 L-2,27 -13,27 Q-5,17 -10,5 Z");
            Path(c,tuft,line,"M8,-9 L21,-13 Q20,-3 13,0 L19,3 9,7 1,-2 Z");
            Path(c,deep,line,"M-19,11 Q-5,13 6,21 L2,29 -23,20 Z");
            Path(c,null,shine,"M-18,15 Q-4,17 4,24");
            // Soft rounded 3-toe plush paw curve
            Path(c,pearl,line,"M-17,22 C-26,23 -31,32 -24,38 C-20,42 -14,42 -11,39 C-7,43 1,41 3,34 C4,28 -2,22 -17,22 Z");
            Path(c,null,lilac,"M-21,31 Q-19,35 -17,37 M-12,32 Q-10,36 -9,38");
            Path(c,null,light,"M-22,27 L-18,26 M-13,28 L-10,29");
        });

        // Sleek graceful tucked hind paw.
        private static readonly DrawingGroup hindleg=Cel(c=>{
            Path(c,tuft,contour,"M-13,-15 C14,-21 21,2 19,12 L28,25 C31,34 25,43 13,43 C3,43 -2,37 1,30 C-25,28 -28,4 -13,-15 Z");
            Path(c,pearl,null,"M-20,10 C-24,-10 -6,-19 8,-11 Q15,-6 15,2 Q4,-2 -4,11 Q-13,11 -18,17 Z");
            Path(c,null,frost,"M-15,-1 Q-12,-8 -5,-9");
            Path(c,scale,line,"M13,7 L29,2 24,13 33,15 24,21 Z");
            Path(c,gold,gilt,"M6,25 L23,19 28,24 8,32 Z");
            // Dainty rounded hind paw
            Path(c,pearl,line,"M8,31 C20,23 31,29 30,38 C29,44 21,46 15,44 C9,46 1,42 3,35 C4,32 6,31 8,31 Z");
            Path(c,null,lilac,"M13,37 Q14,41 16,42 M21,36 Q22,40 24,41");
        });

        private static readonly DrawingGroup tail=Cel(c=>{
            // Sleek soft rounded ridge tufts along the graceful tail.
            Path(c,tuft,contour,"M-14,-18 Q2,-27 12,-17 Q24,-22 33,-10 Q46,-13 52,-2 L47,9 Q17,8 -14,15 Z");
            Path(c,pearl,line,"M-17,-17 C18,-22 24,14 60,7 L66,23 C39,34 15,8 -10,16 Z");
            Path(c,scale,null,"M-6,6 Q10,-8 33,10 Q49,20 61,14 L61,22 C36,27 22,7 -5,13 Z");
            Path(c,null,lilac,"M18,-8 L22,5 33,2 M32,3 L37,15 48,9 M47,11 L52,21 60,14");
            Path(c,null,light,"M3,-11 L12,-8 M24,0 L27,3");
        });
        private static readonly DrawingGroup tassel=Cel(c=>{
            Path(c,pearl,contour,"M-11,-10 C8,-9 28,-18 35,-46 L47,-41 Q44,5 -10,9Z");
            Path(c,scale,null,"M-3,0 Q33,-1 39,-35 L44,-34 Q37,-1 1,5Z");
            Path(c,gold,line,"M26,-27 L37,-40 49,-37 46,-21Z");
            Path(c,deep,line,"M30,-28 L22,-49 34,-46 43,-68 52,-48 66,-52 48,-30Z");
            Path(c,sea,line,"M41,-29 Q20,-40 26,-60 L36,-55 Q32,-68 48,-85 Q49,-65 56,-63 L63,-70 Q74,-46 41,-29Z");
            Path(c,nacre,thin,"M40,-32 Q30,-40 32,-51 L41,-46 46,-66 52,-49 59,-54 Q61,-42 40,-32Z");
            Path(c,gold,gilt,"M47,-67 L50,-51 64,-45 49,-42 41,-26 39,-42 25,-49 41,-51Z");
            Path(c,white,null,"M46,-60 L44,-47 28,-49 41,-50Z M44,-47 L59,-45 48,-43 41,-30Z");
        });
        // The wing membrane is a small night sky. The stars move with the
        // outer spar, so the constellation never slides across the fabric.
        private static readonly DrawingGroup fan=Cel(c=>{
            Path(c,wing,contour,"M-17,8 C10,-42 92,-56 149,-45 Q111,-11 139,4 Q95,8 98,41 Q64,33 54,66 Q22,42 -24,83 L-38,67Z");
            Path(c,Ink("#AD888AFF"),null,"M0,5 Q58,-38 136,-42 Q119,-35 101,-22 Q66,-10 36,22 Q21,17 5,32Z");
            Path(c,deep,null,"M-4,19 Q12,-6 36,-14 Q84,-36 114,-34 Q62,-16 49,-4 L100,-2 Q43,-3 20,22 Q22,11 30,4Z");
            Path(c,Ink("#8DD599FF"),null,"M-11,66 C33,23 76,26 89,28 Q63,33 53,58 Q19,37 -11,66Z");
            Path(c,null,rim,"M53,-15 L68,-20 76,-16 98,-25 M34,22 L56,20 66,26");
            for(int i=0;i<24;i++)
            {
                double x=23+(i*47%71), y=4+(i*13%19)-x*.35;
                Oval(c,i%3==0?mint:white,x,y,i%4==0?1.3:.67,.86);
            }
            Oval(c,glint,53,-15,1.7,1.7);
            Oval(c,white,68,-20,1.4,1.4);
            Oval(c,mint,76,-16,1.6,1.6);
            Path(c,glint,null,"M98,-32 L99,-26 104,-25 99,-24 98,-17 97,-24 92,-25 97,-26Z");
            Path(c,pearl,contour,"M-9,9 Q15,-39 81,-48 Q121,-51 160,-49 L131,-35 138,-42 Q62,-37 16,3 L3,12Z");
            Path(c,scale,null,"M7,4 Q40,-38 110,-42 Q59,-34 18,3Z");
            Path(c,tuft,line,"M1,2 Q67,-11 143,4 Q118,4 104,16 L107,6 Q62,-2 13,8Z");
            Path(c,pearl,line,"M6,6 Q59,3 100,43 L87,39 Q55,15 3,11Z");
            Path(c,tuft,line,"M5,10 Q48,25 55,67 L43,57 Q41,34 0,15Z");
            Path(c,null,shine,"M12,-8 Q55,-45 130,-45 M13,4 Q82,-6 121,4 M19,11 Q64,17 85,35");
            Path(c,pearl,contour,"M-9,15 L-12,-10 Q-3,-32 10,-40 Q5,-18 15,-10 L33,-11 18,4 19,16 4,24Z");
            Path(c,petals,null,"M-6,-4 Q7,-24 10,-12 L6,-10 23,-9 15,-1 8,-1 5,13Z");
            c.DrawEllipse(gold,line,new Point(2,4),10,10);
            c.DrawEllipse(deep,null,new Point(2,4),7,7);
            Path(c,glint,null,"M2,-7 L5,1 14,4 5,6 2,15 0,7 -9,4 -1,1Z");
        });
        private static readonly DrawingGroup arm=Cel(c=>{
            Path(c,wing,contour,"M-8,7 L21,-69 39,-74 Q66,-32 45,-4 Q16,-12 9,18Z");
            Path(c,pearl,contour,"M-10,5 Q-13,-44 23,-79 L36,-69 Q10,-32 16,-9 L5,5Z");
            Path(c,scale,null,"M-3,0 Q-3,-47 29,-69 Q10,-44 9,-21Z");
            Path(c,gold,gilt,"M7,-58 L27,-45 23,-37 3,-49Z");
            Path(c,pearl,line,"M-17,2 Q-12,-27 2,-37 L3,-23 21,-39 17,-21 36,-23 Q34,-12 11,-2 L24,0 Q2,15 -17,2Z");
            Path(c,tuft,null,"M-14,1 L5,-13 0,-6 25,-17 Q14,-3 -14,1Z");
        });
        private void Wing(DrawingContext c,double x,double y,double pulse,bool far,double opening)
        {
            double angle=(far?-26:0)+pulse*(far?21:32)+36*(1-opening);
            double size=far?.80:.95;
            At(c,x,y,angle,size,size*(.89-.11*pulse));
            At(c,29,-69,-angle*.47+13*pulse,1,.80+.20*opening);
            c.DrawDrawing(fan);
            c.Pop();
            c.DrawDrawing(arm);
            c.Pop();
        }

        internal void Soar(DrawingContext c,double t,double spread,bool facingRight,double pitch)
        {
            celestial.Soar(c,t,spread,facingRight,pitch);
        }
    }
}
