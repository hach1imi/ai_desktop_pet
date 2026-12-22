using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HakimiDesktopPet
{
    // Pure vector cels for Hakimi's desktop seat Star-Cat Crest and Anti-Gravity Hoverboard flight.
    // All brushes, pens, and static DrawingGroups are frozen once; transforms are reused per frame.
    internal sealed class NeonBoard
    {
        private static Color C(string s) { return (Color)ColorConverter.ConvertFromString(s); }

        private static Brush Ink(string s)
        {
            var b = new SolidColorBrush(C(s));
            b.Freeze();
            return b;
        }

        private static Brush Wash(string a, string b, string c, double angle)
        {
            var g = new LinearGradientBrush(C(a), C(c), angle);
            g.GradientStops.Add(new GradientStop(C(b), 0.55));
            g.Freeze();
            return g;
        }

        private static Brush Glow(string tint)
        {
            Color v = C(tint);
            var g = new RadialGradientBrush(v, Color.FromArgb(0, v.R, v.G, v.B));
            g.Freeze();
            return g;
        }

        private static Pen Edge(string color, double width)
        {
            var p = new Pen(Ink(color), width)
            {
                LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            p.Freeze();
            return p;
        }

        private static DrawingGroup Cel(Action<DrawingContext> strokes)
        {
            var g = new DrawingGroup();
            using (var c = g.Open()) strokes(c);
            g.Freeze();
            return g;
        }

        private static void Path(DrawingContext c, Brush fill, Pen line, string d)
        {
            c.DrawGeometry(fill, line, Geometry.Parse(d));
        }

        private static void Oval(DrawingContext c, Brush b, double x, double y, double rx, double ry)
        {
            c.DrawEllipse(b, null, new Point(x, y), rx, ry);
        }

        public static double Unit(double v) { return Math.Max(0, Math.Min(1, v)); }

        public static double Step(double t, double from, double to)
        {
            double u = Unit((t - from) / (to - from));
            return u * u * (3.0 - 2.0 * u);
        }

        private static readonly Brush
            white = Ink("#FFFFFF"),
            frost = Ink("#F4F8FF"),
            rose = Ink("#F472B6"),
            roseDeep = Ink("#DB2777"),
            amber = Ink("#FBBF24"),
            amberLight = Ink("#FEF08A"),
            cyan = Ink("#7DD3FC"),
            periwinkle = Ink("#8B7CFF"),
            earPink = Wash("#FFD1E8", "#F9A8D4", "#F472B6", 90),
            crestBody = Wash("#EDE9FE", "#A78BFA", "#5B44B8", 90),
            crestInner = Wash("#4C3894", "#32256B", "#1E1644", 90),
            tailGrad = Wash("#C4B5FD", "#8B7CFF", "#E879F9", 45),
            boardDeck = Wash("#E0F2FE", "#60A5FA", "#4F46E5", 90),
            boardCore = Wash("#31266B", "#1E1B4B", "#0F172A", 90),
            thrusterFire = Wash("#FFFBEB", "#FBBF24", "#F472B6", 0),
            violetFog = Glow("#A88B7CFF"),
            roseGlow = Glow("#96F472B6"),
            amberGlow = Glow("#A8FBBF24"),
            cyanGlow = Glow("#B87DD3FC"),
            whiteFlare = Glow("#EBFFFFFF");

        private static readonly Pen
            outline = Edge("#26194A", 2.2),
            outlineThin = Edge("#2F1E5B", 1.35),
            ringCyan = Edge("#9E93C5FD", 1.15),
            ringViolet = Edge("#8CC4B5FD", 0.95),
            ringGold = Edge("#C8FDE68A", 1.1),
            ringRose = Edge("#B8F472B6", 1.1),
            sheen = Edge("#D8FFFFFF", 1.35),
            smilePen = Edge("#E9D5FF", 1.5),
            trailPink = Edge("#CCF472B6", 2.4),
            trailGold = Edge("#CCFBBF24", 2.1),
            trailCyan = Edge("#D47DD3FC", 2.6),
            streakCyan = Edge("#D093C5FD", 1.25),
            streakRose = Edge("#C8F472B6", 1.15),
            streakGold = Edge("#D0FBBF24", 1.15);

        private static readonly DrawingGroup sparkWhite = Cel(c =>
            Path(c, frost, null, "M0,-1 C.16,-.24 .24,-.16 .88,0 C.24,.16 .16,.24 0,1 C-.16,.24 -.24,.16 -.88,0 C-.24,-.16 -.16,-.24 0,-1 Z"));
        private static readonly DrawingGroup sparkRose = Cel(c =>
            Path(c, rose, null, "M0,-1 C.16,-.24 .24,-.16 .88,0 C.24,.16 .16,.24 0,1 C-.16,.24 -.24,.16 -.88,0 C-.24,-.16 -.16,-.24 0,-1 Z"));
        private static readonly DrawingGroup sparkAmber = Cel(c =>
            Path(c, amber, null, "M0,-1 C.16,-.24 .24,-.16 .88,0 C.24,.16 .16,.24 0,1 C-.16,.24 -.24,.16 -.88,0 C-.24,-.16 -.16,-.24 0,-1 Z"));
        private static readonly DrawingGroup sparkCyan = Cel(c =>
            Path(c, cyan, null, "M0,-1 C.16,-.24 .24,-.16 .88,0 C.24,.16 .16,.24 0,1 C-.16,.24 -.24,.16 -.88,0 C-.24,-.16 -.16,-.24 0,-1 Z"));

        // Cat-Ear Twin-Star Medallion left behind in Hakimi's desktop pet seat.
        private static readonly DrawingGroup catMedallion = Cel(c =>
        {
            // Curled starlight cat tail sweeping below-right
            Path(c, tailGrad, outline,
                "M12,26 C32,33 49,21 44,5 C42,-1 35,0 35,7 C35,15 24,20 11,17 Z");
            // Outer cat-head silhouette with pointed cat ears
            Path(c, crestBody, outline,
                "M-28,-8 L-34,-36 C-34,-39 -30,-40 -26,-37 L-10,-24 " +
                "C-4,-26 4,-26 10,-24 L26,-37 C30,-40 34,-39 34,-36 L28,-8 " +
                "C34,6 28,26 0,31 C-28,26 -34,6 -28,-8 Z");
            // Inner pastel-pink ear triangles
            Path(c, earPink, outlineThin, "M-27,-12 L-30,-31 L-15,-20 Z");
            Path(c, earPink, outlineThin, "M27,-12 L30,-31 L15,-20 Z");
            // Deep starry crystal face facet
            Path(c, crestInner, ringViolet,
                "M-21,-5 C-18,-17 18,-17 21,-5 C25,8 19,21 0,24 C-19,21 -25,8 -21,-5 Z");
            // Top glass highlight arc
            Path(c, null, sheen, "M-15,-12 Q0,-17 15,-12");
            // Cute tiny cat-mouth 'w' sparkle
            Path(c, null, smilePen, "M-4.5,12 Q-2.2,15 0,12.2 Q2.2,15 4.5,12");
            // Hairpin accent diamond near right ear
            Path(c, amberLight, outlineThin, "M22,-22 L26,-16 32,-14 26,-11 22,-5 18,-11 12,-14 18,-16 Z");
        });

        // Sleek Anti-Gravity Neon Hoverboard facing right (+X). Flipped horizontally when flying left.
        private static readonly DrawingGroup hoverDeck = Cel(c =>
        {
            // Thruster tail flames (rear = -X)
            Path(c, thrusterFire, null,
                "M-56,2 C-74,-5 -92,-2 -106,3 C-90,7 -74,10 -56,6 Z");
            Path(c, white, null,
                "M-56,3 C-68,0 -78,1 -86,3.5 C-76,5.5 -66,6 -56,5 Z");
            // Rear thruster pod
            Path(c, boardCore, outline,
                "M-60,-2 L-44,-4 L-44,9 L-60,7 Z");
            // Main aerodynamic cyber-hoverboard hull
            Path(c, boardDeck, outline,
                "M-52,1 C-48,-8 -14,-11 24,-9 C46,-8 64,-3 72,2 C62,9 36,13 -8,12 C-34,11 -49,8 -52,1 Z");
            // Recessed dark tech core deck
            Path(c, boardCore, ringCyan,
                "M-42,1 C-36,-5 -8,-7 24,-5 C42,-4 54,-1 59,2 C49,6 28,8 -8,8 C-28,7 -38,5 -42,1 Z");
            // Neon top rail sheen
            Path(c, null, sheen, "M-32,-4 Q12,-8 52,-1");
            // Cute cat-ear front winglet fins on the nose
            Path(c, rose, outlineThin, "M52,-4 L63,-14 L64,-2 Z");
            Path(c, amber, outlineThin, "M42,-6 L50,-14 L53,-4 Z");
            // Glowing anti-gravity repulsor pads underneath
            Oval(c, cyan, -22, 11, 14, 3.2);
            Oval(c, rose, 24, 10, 14, 3.2);
            Oval(c, white, -22, 11, 7, 1.5);
            Oval(c, white, 24, 10, 7, 1.5);
        });

        // Reusable transforms so animations allocate zero objects per frame.
        private readonly MatrixTransform[] joints = new MatrixTransform[96];
        private int idx;

        public NeonBoard()
        {
            for (int i = 0; i < joints.Length; ++i) joints[i] = new MatrixTransform();
        }

        private void At(DrawingContext c, double x, double y, double angle, double sx, double sy)
        {
            Matrix m = Matrix.Identity;
            if (sx != 1 || sy != 1) m.Scale(sx, sy);
            if (angle != 0) m.Rotate(angle);
            if (x != 0 || y != 0) m.Translate(x, y);
            var j = joints[idx++];
            j.Matrix = m;
            c.PushTransform(j);
        }

        private void Star(DrawingContext c, DrawingGroup kind, double x, double y, double size, double angle)
        {
            if (idx >= joints.Length) return;
            At(c, x, y, angle, size, size);
            c.DrawDrawing(kind);
            c.Pop();
        }

        // Renders the floating Cat-Ear Twin-Star Crest in Hakimi's desktop seat (or takeoff flash).
        public void DrawCrest(DrawingContext c, double t, double power)
        {
            idx = 0;
            double bob = Math.Sin(2.5 * t);
            At(c, 0, 4.2 * bob, 0, 1, 1);

            // Soft layered nebula aura
            Oval(c, violetFog, 0, 2, 74, 68);
            Oval(c, roseGlow, -14, -2, 42 + 2.5 * bob, 42 + 3 * bob);
            Oval(c, amberGlow, 14, -2, 42 - 2.5 * bob, 42 + 3 * bob);

            // Rotating starry halo ring
            At(c, 0, 0, (t * 22.0) % 360.0, 1, 1);
            c.DrawEllipse(null, ringCyan, new Point(), 49, 49);
            c.DrawEllipse(null, ringViolet, new Point(), 44, 44);
            for (int i = 0; i < 6; ++i)
            {
                double a = i * Math.PI / 3.0;
                DrawingGroup sg = (i % 3 == 0) ? sparkRose : (i % 3 == 1) ? sparkAmber : sparkCyan;
                Star(c, sg, 49 * Math.Cos(a), 49 * Math.Sin(a), (i % 2 == 0) ? 6.2 : 3.8, 0);
            }
            c.Pop();

            // Tilted 3D anti-gravity orbit ring + twin orbiting micro-stars
            At(c, 0, 2, -16 + 3.2 * bob, 1, 1);
            c.DrawEllipse(null, ringGold, new Point(), 62, 18);
            double o1 = t * 2.4;
            double o2 = o1 + Math.PI;
            Star(c, sparkRose, 62 * Math.Cos(o1), 18 * Math.Sin(o1), 5.5, 0);
            Star(c, sparkAmber, 62 * Math.Cos(o2), 18 * Math.Sin(o2), 5.5, 0);
            c.Pop();

            // Center Cat-Head Medallion + Heterochromia Twin Stars (Rose-Pink left, Golden-Amber right!)
            At(c, 0, -2, 3.2 * bob, 1 + 0.035 * bob, 1 - 0.02 * bob);
            c.DrawDrawing(catMedallion);

            double twinkle = 1.0 + 0.14 * Math.Sin(t * 4.6);
            Oval(c, roseGlow, -10.5, 1.5, 11 * twinkle, 11 * twinkle);
            Oval(c, amberGlow, 10.5, 1.5, 11 * twinkle, 11 * twinkle);
            Star(c, sparkRose, -10.5, 1.5, 7.2 * twinkle, 0);
            Star(c, sparkWhite, -10.5, 1.5, 3.2 * twinkle, 0);
            Star(c, sparkAmber, 10.5, 1.5, 7.2 * twinkle, 0);
            Star(c, sparkWhite, 10.5, 1.5, 3.2 * twinkle, 0);
            c.Pop();

            // Materialize burst flare on takeoff
            if (power > 0.02)
            {
                c.PushOpacity(power);
                Oval(c, whiteFlare, 0, 0, 64 * power, 64 * power);
                Oval(c, cyanGlow, 0, 0, 88 * power, 16 * power);
                Star(c, sparkWhite, 0, 0, 22 * power, t * 40);
                c.Pop();
            }

            c.Pop();
        }

        // Renders Hakimi surfing across the desktop on her Anti-Gravity Neon Hoverboard.
        public void DrawFlight(DrawingContext c, double t, double age, double flight, bool right, double pitch, BitmapSource surfSprite)
        {
            idx = 0;
            double dir = right ? 1.0 : -1.0;
            double bob = Math.Sin(t * 9.5) * 3.0;

            // 1. Wide ambient neon slipstream glow
            Oval(c, violetFog, -dir * 26, -8, 152, 74);
            Oval(c, cyanGlow, -dir * 12, 16, 112, 34);

            // 2. Oriented flight frame (tilted with trajectory pitch)
            At(c, 0, bob, pitch, 1, 1);

            // Expanding anti-gravity propulsion rings trailing behind the board
            for (int r = 0; r < 3; ++r)
            {
                double u = (age * 2.4 + r / 3.0) % 1.0;
                double rx = -dir * (56 + u * 118);
                double ry = 22 + Math.Sin(u * 5.0 + r) * 4.0;
                c.PushOpacity((1.0 - u) * 0.72 * flight);
                c.DrawEllipse(null, r == 0 ? ringCyan : (r == 1 ? ringRose : ringGold),
                    new Point(rx, ry), 7 + u * 11, 16 + u * 18);
                c.Pop();
            }

            // Twin heterochromia + cyan neon speed streaks & stardust behind the board
            for (int k = 0; k < 20; ++k)
            {
                double u = (age * 2.0 + k * 0.618034) % 1.0;
                double sy = (Math.Sin(4.3 * k) * 36 + 6 * Math.Sin(9 * u + k)) * (1.0 + 0.45 * u);
                double sx = -dir * (38 + 188 * u);
                double len = -dir * (10 + (k % 5) * 4);
                c.PushOpacity(Math.Sin(u * Math.PI) * 0.9);
                Pen p = (k % 3 == 0) ? streakCyan : (k % 3 == 1) ? streakRose : streakGold;
                c.DrawLine(p, new Point(sx, sy), new Point(sx + len, sy + 0.8));
                if (k % 3 == 0)
                {
                    DrawingGroup sg = (k % 9 == 0) ? sparkRose : (k % 6 == 0) ? sparkAmber : sparkCyan;
                    Star(c, sg, sx, sy, 3.6 + (k % 3), 0);
                }
                c.Pop();
            }

            // Twin waving neon comet ribbons streaming from the hoverboard thrusters
            for (int s = 0; s < 3; ++s)
            {
                Pen rp = s == 0 ? trailCyan : (s == 1 ? trailPink : trailGold);
                double baseY = 27 + (s - 1) * 5.8;
                c.PushOpacity(0.84 * flight);
                const int segs = 16;
                for (int seg = 0; seg < segs; ++seg)
                {
                    double u0 = (double)seg / segs;
                    double u1 = (double)(seg + 1) / segs;
                    double x0 = -dir * (56 + u0 * 140);
                    double x1 = -dir * (56 + u1 * 140);
                    double y0 = baseY + Math.Sin(t * 14.0 - u0 * 7.0 + s * 1.9) * (2.6 + u0 * 6.5);
                    double y1 = baseY + Math.Sin(t * 14.0 - u1 * 7.0 + s * 1.9) * (2.6 + u1 * 6.5);
                    c.PushOpacity(1.0 - u0 * 0.90);
                    c.DrawLine(rp, new Point(x0, y0), new Point(x1, y1));
                    c.Pop();
                }
                c.Pop();
            }

            // Pulsing exhaust glow at the rear thruster
            double flamePulse = 1.0 + 0.18 * Math.Sin(t * 28.0);
            Oval(c, amberGlow, -dir * 66, 28, 24 * flamePulse, 11 * flamePulse);
            Oval(c, roseGlow, -dir * 78, 28, 18 * flamePulse, 8 * flamePulse);

            // 3. Sleek Vector Hoverboard under Hakimi's boots (flipped to point along direction of travel)
            At(c, 0, 26, 0, dir, 1);
            c.DrawDrawing(hoverDeck);
            c.Pop();

            // 4. Hakimi surfing on top (NEVER horizontally mirrored so heterochromia stays true!)
            if (surfSprite != null && surfSprite.PixelHeight > 0)
            {
                double size = 104;
                double w = size * surfSprite.PixelWidth / surfSprite.PixelHeight;
                At(c, 0, -24, dir * 6.5 + Math.Sin(t * 8.0) * 2.5, 1, 1);
                c.DrawImage(surfSprite, new Rect(-w * 0.5, -size * 0.5, w, size));
                // Glowing cyan pulse on her holographic tablet
                Oval(c, cyanGlow, 2, 10, 18 + Math.Sin(t * 7.0) * 3, 12);
                Star(c, sparkWhite, 2, 10, 4.8, t * 50);
                c.Pop();
            }

            // 5. Little golden-cyan guide star zipping ahead of the hoverboard nose!
            double leadX = dir * (84 + Math.Sin(t * 7.0) * 6.0);
            double leadY = -12 + Math.Cos(t * 6.2) * 8.0;
            Oval(c, amberGlow, leadX, leadY, 17, 17);
            Oval(c, cyanGlow, leadX, leadY, 10, 10);
            Star(c, sparkAmber, leadX, leadY, 7.8, (t * 95.0) % 360.0);
            Star(c, sparkWhite, leadX, leadY, 3.6, (t * 95.0) % 360.0);

            c.Pop();
        }
    }
}
