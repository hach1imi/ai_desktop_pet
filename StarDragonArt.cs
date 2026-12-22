using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HakimiDesktopPet
{
    // Astra / Celestial Winter Star-Dragon (Slender Divine Wyrm + Iridescent Aurora Silk).
    // Shared 2x cached immutable art layers + zero-alloc dynamic 60fps halo, ribbons, and joints.
    internal sealed class StarDragonArt
    {
        static Color C(string value) { return (Color)ColorConverter.ConvertFromString("#" + value); }
        static Brush Flat(string value) { var b = new SolidColorBrush(C(value)); b.Freeze(); return b; }
        static Brush Silk(double angle, params string[] colors)
        {
            var b = new LinearGradientBrush(C(colors[0]), C(colors[colors.Length - 1]), angle);
            for (int i = 1; i < colors.Length - 1; ++i)
                b.GradientStops.Add(new GradientStop(C(colors[i]), (double)i / (colors.Length - 1)));
            b.Freeze();
            return b;
        }
        static Brush Halo(string value)
        {
            var a = C(value);
            var b = new RadialGradientBrush(a, Color.FromArgb(0, a.R, a.G, a.B));
            b.Freeze();
            return b;
        }
        static Pen Edge(string value, double width)
        {
            var p = new Pen(Flat(value), width)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            p.Freeze();
            return p;
        }

        // Luminous celestial snow-pearl palette (ethereal ivory-white, opal-mint, lavender mist, divine gold)
        static readonly Pen
            outer = Edge("342B64", 1.72),
            inner = Edge("54488A", 1.12),
            seam = Edge("8A7EC0", 0.78),
            ice = Edge("F2FFFFFF", 1.38),
            gleam = Edge("FFF7C2", 1.08),
            glint = Edge("FFFFFF", 0.78),
            rim = Edge("C888FFF6", 1.35),
            bezel = Edge("8A545E", 1.12),
            haloGold = Edge("E8FFE896", 1.55),
            haloCyan = Edge("C48CFFF5", 1.15),
            ribbonMintGlow = Edge("4476FFF2", 8.5),
            ribbonMint = Edge("C88CFFF4", 2.6),
            ribbonLilacGlow = Edge("3EC4AEFF", 7.5),
            ribbonLilac = Edge("C4DFC8FF", 2.2),
            ribbonGoldGlow = Edge("40FFE999", 6.5),
            ribbonGold = Edge("D8FFF3BD", 1.6);

        static readonly Brush
            white = Flat("FFFFFF"),
            ink = Flat("261D4C"),
            gold = Silk(85, "FFFEE0", "FFE28A", "D48358"),
            honey = Flat("FFF7C6"),
            lilac = Flat("CFC7F8"),
            pearl = Flat("F7F5FF"),
            shade = Flat("466F63B5"),
            frost = Silk(75, "FFFFFF", "FDFEFF", "EAE6FF", "BEB6F2"),
            armor = Silk(108, "FFFFFF", "F7F8FF", "D8D2FF", "9E95DB"),
            scale = Silk(80, "FFFFFF", "FCFCFF", "E4E1FF"),
            belly = Silk(90, "FFFFFF", "FFFDF5", "F3EBF8"),
            dark = Silk(104, "CFCBFF", "A8A1E8", "6F63AE", "4E4387"),
            horn = Silk(62, "8C7CD0", "EAE8FF", "FFFFFF", "D4D1FF", "8B83D4"),
            plume = Silk(24, "FFFFFF", "DCEDFF", "C7B8FF", "8A79D8"),
            navy = Silk(90, "464498", "262364"),
            clawIce = Silk(52, "8278B8", "464180", "A99BF2"),
            opal = Silk(65, "FFFFFF", "B5FFF9", "4CE0EC", "6D7DD8"),
            moon = Flat("E3FFFF"),
            halo = Halo("9A8CFFFF"),
            mintAura = Halo("A875FFF2"),
            goldAura = Halo("8CFFF0A8"),
            pearlAura = Halo("6EE8E4FF"),
            eyeHalo = Halo("528B6EFF");

        static void P(DrawingContext d, Brush b, Pen p, string data) { d.DrawGeometry(b, p, Geometry.Parse(data)); }
        static void L(DrawingContext d, Pen p, string data) { P(d, null, p, data); }
        static void O(DrawingContext d, Brush b, double x, double y, double rx, double ry) { d.DrawEllipse(b, null, new Point(x, y), rx, ry); }

        static DrawingGroup Paint(Action<DrawingContext> paint)
        {
            var g = new DrawingGroup();
            using (var d = g.Open()) paint(d);
            g.Freeze();
            return g;
        }

        static void Place(DrawingContext d, Drawing g, double x, double y, double angle = 0, double sx = 1, double sy = 1)
        {
            Matrix m = Matrix.Identity;
            m.Scale(sx, sy);
            m.Rotate(angle);
            m.Translate(x, y);
            d.PushTransform(new MatrixTransform(m));
            d.DrawDrawing(g);
            d.Pop();
        }

        static void Star(DrawingContext d, double x, double y, double radius, Brush color, Pen pen = null)
        {
            Matrix m = Matrix.Identity;
            m.Scale(radius, radius);
            m.Translate(x, y);
            d.PushTransform(new MatrixTransform(m));
            P(d, color, pen, "M0,-1 Q.12,-.13 .84,0 Q.12,.11 0,1 Q-.12,.11 -.84,0 Q-.12,-.13 0,-1 Z");
            d.Pop();
        }

        // Delicate luminous pearl scale sheen (airy, refined — never heavy mecha plating)
        static readonly DrawingGroup fleck = Paint(d =>
        {
            P(d, shade, null, "M-5.5,-1 Q0,-2 7.2,2.8 Q-2.5,7 -5.5,-1 Z");
            P(d, frost, seam, "M-5.5,-1.8 Q-2.5,-4.5 2,-3.6 Q4,-0.8 7.2,1.8 L1.8,3.6 Q-3.8,3.6 -5.5,-1.8 Z");
            P(d, white, null, "M-4.6,-1.8 Q-0.8,-4.2 1.8,-2.8 L-1.8,0 Z");
            L(d, glint, "M-2.6,0 Q0,2.5 4.4,1.8");
        });

        static readonly DrawingGroup glimmer = Paint(d =>
        {
            O(d, mintAura, 0, 0, 11.5, 11.5);
            Star(d, 0, 0, 5.4, white);
        });

        static readonly DrawingGroup jewel = Paint(d =>
        {
            P(d, gold, bezel, "M0,-14.5 L3.2,-4 11.5,0 3.2,3.4 0,14.5 -3.2,3.4 -11.5,0 -3.2,-4 Z");
            P(d, opal, inner, "M0,-9.5 4.2,0 0,9.5 -4.2,0 Z");
            P(d, moon, null, "M0,-8.2 0,0 -3.2,0 Z M0,0 3.2,0 0,8.2 Z");
            Star(d, 0, 0, 5.0, white);
        });

        // Rotating celestial astrolabe ring halo hovering gracefully behind Astra's dragon crown!
        static readonly DrawingGroup divineHalo = Paint(d =>
        {
            O(d, goldAura, 0, 0, 52, 52);
            d.DrawEllipse(null, haloGold, new Point(0, 0), 46, 46);
            d.DrawEllipse(null, haloCyan, new Point(0, 0), 38, 38);
            for (int i = 0; i < 12; ++i)
            {
                double a = i * Math.PI / 6.0;
                double r0 = (i % 3 == 0) ? 33 : 40;
                double r1 = (i % 3 == 0) ? 51 : 46;
                d.DrawLine(i % 3 == 0 ? gleam : haloCyan,
                    new Point(Math.Cos(a) * r0, Math.Sin(a) * r0),
                    new Point(Math.Cos(a) * r1, Math.Sin(a) * r1));
                if (i % 3 == 0)
                    Star(d, Math.Cos(a) * 48, Math.Sin(a) * 48, 5.4, i % 6 == 0 ? honey : moon);
            }
        });

        // =========================================================================
        // 1. NOBLE CELESTIAL DRAGON HEAD, SWEPT CRYSTAL HORNS & RADIANT STAR EYE
        // =========================================================================
        static readonly DrawingGroup crown = Paint(d =>
        {
            // Far slender crystal horn sweeping gracefully back into the wind
            P(d, armor, outer, "M-28,-18 Q-20,-30 -4,-38 C14,-46 22,-65 26,-84 Q32,-58 12,-34 L12,-29 3,-24 -4,-6 Z");
            P(d, shade, null, "M25,-68 Q16,-42 -14,-30 L-7,-18 8,-33 Q22,-47 25,-68 Z");
            L(d, seam, "M10,-50 Q12,-46 18,-44 M1,-41 Q3,-35 9,-34");
            L(d, ice, "M-12,-31 Q16,-44 24,-74");

            // Silky translucent crest fin & swept ear plume
            P(d, dark, inner, "M2,-18 Q32,-38 62,-26 L47,-21 54,-17 11,-9 Z");
            P(d, frost, outer, "M1,-21 L20,-42 15,-32 Q37,-46 58,-46 L40,-28 52,-28 22,-9 Z");

            // Near long sweeping crystal-pearl horn with luminous gold filigree bands
            P(d, horn, outer, "M-5,-19 Q4,-39 23,-42 L29,-46 29,-43 C54,-48 76,-58 92,-83 C84,-54 64,-44 46,-34 L44,-29 33,-26 32,-22 11,-9 Z");
            P(d, shade, null, "M8,-18 Q11,-34 32,-36 C58,-40 72,-55 88,-75 Q74,-44 45,-35 L43,-30 32,-26 31,-22 11,-11 Z");
            L(d, ice, "M7,-27 Q12,-36 25,-38 M32,-41 C50,-44 68,-53 84,-68");
            L(d, seam, "M68,-59 Q73,-58 74,-55 M56,-51 Q62,-50 63,-44 M42,-46 Q49,-43 50,-37");
            P(d, gold, bezel, "M15,-39 Q26,-36 30,-23 L24,-19 Q21,-32 11,-35 Z");
            P(d, gold, bezel, "M41,-45 Q49,-42 52,-32 L48,-30 Q45,-39 37,-42 Z");
            L(d, gleam, "M16,-36 Q23,-33 26,-26 M42,-43 Q47,-40 49,-34");
            Star(d, 20, -33, 4.2, white);
            Star(d, 76, -69, 3.2, moon);

            P(d, frost, inner, "M9,-7 C32,-29 54,-16 74,-31 Q60,-9 36,-7 L46,-2 13,6 Z");
            P(d, plume, null, "M20,-6 C42,-20 50,-11 66,-24 Q50,-8 20,-6 Z");
        });

        static readonly DrawingGroup skull = Paint(d =>
        {
            // Refined slender celestial dragon profile (luminous pearl contours, sleek graceful snout)
            P(d, frost, outer, "M-71,15.5 Q-74,8.5 -65,5.5 L-66,1 -57.5,2 Q-49,0.5 -48,-5.5 L-42,-5.5 Q-31,-12 -28,-20 L-19,-18.5 -8,-31 -8,-25 Q3,-26 11,-33 L8,-25 23,-25 18,-19 34,-21 Q33,-16 24,-11 L43,-10 27,1 40,2 23,13 15,25 -5,28 -26,19.5 -43,16.5 -60,20.5 -68,18.5 Z");
            P(d, armor, null, "M-68,11.5 L-56,7.5 -44,7.5 -28,-4.5 -16,0.5 -28,10.5 -46,11.5 -60,16.5 -68,15.5 Z");
            P(d, white, null, "M-68,8.5 -57,3.5 -46,1.5 -29,-13 -29,-8.5 -44,4.5 -54,5.5 Z");
            P(d, white, null, "M-44,-3.5 -32,-12 -28,-18 -21,-16.5 -34,-5.5 Z M-18,-17.5 -10,-27 -11,-21 -2,-24 -12,-17 Z");
            P(d, shade, null, "M-28,2 L-19,-9 -1,-13 20,-12 -2,7 -13,11 -24,9 -35,12 Z");
            // Delicate sculpted nostril
            P(d, ink, null, "M-65.5,12.5 Q-62,6.5 -57,9.2 L-54.5,10.8 Q-60,10 -64.5,14.2 Z");
            L(d, ice, "M-46,1.5 Q-42,-0.5 -38,-4.5 M-64,9.5 Q-61,6 -56,7.8");

            // Serene noble smile with delicate pearl fangs
            P(d, ink, inner, "M-66,16.5 Q-57,20 -40,15.2 Q-31,12.8 -21,15.2 Q-26,23 -37,24 L-58,22.5 Z");
            P(d, Flat("CC8BB2"), null, "M-51,21 Q-41,17.2 -25,17.2 Q-33,23 -51,21 Z");
            P(d, scale, inner, "M-65,18.5 Q-57,24 -42,21 Q-28,18.5 -20,15.8 L-6,12 -1,19.5 -16,29 -17,36 -26,31 Q-35,26.5 -49,26.5 Q-62,28 -65,18.5 Z");
            P(d, lilac, null, "M-58,22 Q-47,24 -33,20.5 L-19,17.5 -26,25.5 -18,25.5 -18,31.5 -28,28.5 Q-32,24.5 -49,25 Z");
            P(d, white, inner, "M-58,17.2 L-53.5,16.6 Q-54.5,20.5 -55.8,21.5 Z M-43,15.4 L-39.2,14.8 Q-39.5,18.6 -40.5,20.2 Z");
            L(d, inner, "M-68,15.8 Q-61,19.2 -50,15.8 Q-34,11.5 -23,15 L-18,13.2");

            // Graceful pearlescent cheek feathers & sweeping silver brow ridge
            P(d, frost, inner, "M-22,12 C-4,13 2,-7 26,-6 L20,-1 45,-5 33,5 48,6 22,15 33,18 6,22 11,29 -6,25 -14,31 -13,23 Z");
            P(d, white, null, "M-18,14 C-2,13 9,-5 22,-4 L8,4 Q22,-2 33,-1 L15,7 25,8 Q9,9 4,12 L6,14 -9,15 -5,18 -12,18 Z");
            L(d, ice, "M-12,16 Q6,11 19,3 M2,18 L16,17");
            Place(d, fleck, 1, 10, -21, 0.52, 0.52);
            Place(d, fleck, 9, 7, -25, 0.40, 0.36);

            // Luminous arched brow
            P(d, white, inner, "M-32,0 Q-28,-10 -20,-13 L-10,-20 -11,-15 Q0,-20 16,-22 L9,-16 24,-18 C11,-9 5,-8 -6,-6 Q-15,-4 -23,3 Z");
            L(d, ice, "M-27,-5 Q-14,-12 6,-17");

            // Astra's iconic celestial navy-gold ribbon bow & luminous star-opal brooch!
            P(d, navy, inner, "M20,-8 Q40,-22 57,-17 L48,-11 Q35,-13 22,-4 Z");
            P(d, navy, inner, "M21,-5 Q41,-6 54,4 L44,5 Q34,-1 20,-1 Z");
            L(d, gleam, "M24,-9 Q38,-17 51,-15 M24,-4 Q37,-4 48,2");
            P(d, opal, bezel, "M20,-2 Q24,3 20,7 Q16,3.5 20,-2 Z");
            O(d, white, 19.3, 1.5, 0.9, 1.2);
            O(d, goldAura, 19, -9, 15, 15);
            Place(d, jewel, 19, -9, 14, 0.90, 0.96);
            Star(d, 31, -15, 3.2, honey);
        });

        static readonly DrawingGroup pupil = Paint(d =>
        {
            O(d, eyeHalo, -11, -0.5, 21, 12);
            P(d, ink, null, "M-27,2.4 Q-13,-8.2 1.5,-7.8 L7.5,-11 Q1,0.5 -5,6 Q-15,12 -27,2.4 Z");
            P(d, white, null, "M-24,2.2 Q-14,-4.8 -1,-5.8 Q-8.5,11.6 -24,2.2 Z");
            P(d, Silk(90, "2B126B", "9142FA", "FFB5FF"), null, "M-21,1.2 Q-14.5,-3.8 -5.5,-4.8 Q-4.8,5 -12.8,6.8 Q-19,7.2 -21,1.2 Z");
            P(d, Flat("D678FFFA"), null, "M-18.5,3.8 Q-13,6.8 -7.5,3.4 Q-11.5,7.2 -18.5,3.8 Z");
            P(d, ink, null, "M-15.4,-1.8 L-11.8,-2.6 -13.4,5.4 Z");
            O(d, white, -10.0, -1.8, 1.75, 1.55);
            Star(d, -16.0, -0.4, 2.5, honey);
            O(d, moon, -17.0, 2.7, 1.1, 1.0);
            L(d, Edge("FFE3FF", 1.2), "M-17.5,3.6 Q-13,5.6 -9.2,3.4");
            L(d, Edge("F0D8FF", 0.95), "M-24,4.4 Q-13,10.6 -4,4.4");
        });

        static readonly DrawingGroup mane = Paint(d =>
        {
            // Longer, silkier snow-white & aurora-cyan wind-swept divine mane!
            P(d, plume, outer, "M-4,-8 C24,-40 62,-12 108,-48 Q86,-20 72,-16 C98,-20 108,-36 144,-24 104,-26 84,6 56,-2 Q68,4 102,-8 64,12 44,6 L66,20 32,14 40,28 8,11 Z");
            P(d, white, null, "M6,-11 Q22,-25 64,-22 L46,-18 Q78,-16 96,-30 Q78,-14 56,-14 L70,-12 34,-10 Q56,0 68,-3 L44,0 16,-3 Z");
            L(d, ice, "M52,-11 C80,-6 96,-32 132,-24");
            L(d, rim, "M36,2 C68,20 106,-12 138,0");
            P(d, plume, seam, "M16,-12 Q58,-38 64,-30 C96,-56 112,-40 134,-50 Q130,-42 106,-40 C72,-35 66,-16 16,-12 Z");
            L(d, ice, "M44,-22 C74,-22 82,-44 112,-43");
            L(d, rim, "M52,-23 C88,-39 92,-57 134,-50");
            Star(d, 114, -44, 4.2, honey);
            P(d, plume, inner, "M16,4 C52,18 82,-16 114,-4 Q90,-7 80,4 C64,20 44,18 16,4 Z");
            L(d, rim, "M24,6 C56,26 98,-16 126,10");
            Star(d, 96, 4, 4.2, moon);
        });

        // =========================================================================
        // 2. SLENDER ELONGATED S-CURVE WYRM BODY & GRACEFUL PEARL LIMBS
        // =========================================================================
        static readonly DrawingGroup body = Paint(d =>
        {
            // Silky sweeping celestial dorsal plumes rising along the elongated arched neck & spine
            P(d, plume, outer, "M-134,-66 Q-112,-84 -92,-92 L-96,-77 Q-80,-76 -56,-82 L-72,-64 Q-56,-62 -36,-66 L-52,-48 Q-32,-44 -16,-48 L-28,-35 -2,-35 6,-22 32,-24 46,-18 72,-26 62,-14 86,-14 78,2 -46,12 Z");
            P(d, white, null, "M-100,-70 L-66,-78 -86,-64 Z M-76,-54 L-46,-62 -64,-48 Z M-48,-40 L-22,-46 -38,-35 Z");

            // Slender, graceful, swan-necked S-curve pearl body (longer neck, slimmer waist!)
            P(d, frost, outer,
                "M-156,-68 C-134,-94 -102,-80 -78,-58 C-46,-30 -24,-26 -2,-25 " +
                "Q22,-25 48,-16 Q68,-18 88,-5 L96,17 Q66,18 52,21 Q38,20 18,30 " +
                "C-14,44 -64,40 -84,6 Q-114,-40 -144,-42 Z");
            // Sculpted luminous pearl-lavender flank shading & subtle ribcage volume (3D, never flat!)
            P(d, armor, null,
                "M-108,-62 Q-84,-60 -58,-38 L-20,-22 14,-9 Q36,0 66,-6 L88,3 89,16 " +
                "C52,15 38,20 18,30 Q-10,41 -42,32 Q-12,30 -34,11 L-60,12 Z");
            P(d, frost, seam, "M-20,3 Q4,-9 38,-4 Q29,18 10,25 L-13,30 Q-5,20 -20,3 Z");
            // Luminous snow-ivory ventral ribbon curving gracefully from throat to waist
            P(d, belly, seam,
                "M-148,-58 Q-116,-62 -88,-24 Q-64,8 -44,22 Q-24,36 12,32 Q-30,48 -64,28 Q-78,22 -90,4 Q-118,-40 -144,-38 Z");
            // Delicate pearl throat/chest ridges (sleek, luminous, not blocky)
            L(d, seam, "M-122,-32 L-108,-20 M-108,-16 L-94,-4 M-96,-2 L-82,10 M-84,10 L-70,22 M-68,21 L-52,31 M-48,29 L-32,36");
            L(d, ice, "M-112,-20 L-96,-34 M-98,-6 L-78,-22 M-88,8 L-66,-10 M-76,19 L-60,7 M-58,28 L-42,18");

            // Flowing feathery neck-mane locks hugging the elegant swan neck
            P(d, frost, inner,
                "M-126,-54 Q-98,-62 -86,-75 L-79,-66 -84,-59 Q-68,-57 -60,-62 L-72,-47 " +
                "Q-54,-44 -45,-47 L-59,-35 -38,-33 Q-48,-24 -58,-21 L-58,-29 Q-66,-24 -79,-23 L-74,-38 Q-88,-35 -98,-30 L-93,-44 -116,-39 Z");
            P(d, white, null, "M-108,-48 L-90,-67 -92,-57 -68,-60 -82,-49 -88,-51 Z M-76,-42 L-50,-46 -66,-37 -65,-41 Z");

            // Shingled luminous pearl flank scales wrapping naturally around the rib cage
            for (int row = 0; row < 4; row++)
                for (int i = 0; i < 4; i++)
                {
                    double x = -11 + 10.5 * i + (row % 2) * 4.5;
                    double y = 2 + 6.4 * row - 0.17 * x - 0.009 * x * x;
                    double s = 0.88 - 0.055 * row - 0.05 * i;
                    Place(d, fleck, x, y, -3 - x * 0.65, s, s);
                }
            L(d, ice, "M-14,24 Q12,21 26,14 M-44,-22 Q-12,-24 22,-16");

            // Divine golden starlight collar & radiant opal breastplate star!
            P(d, gold, bezel, "M-96,-4 Q-82,-6 -62,-32 L-58,-25 Q-72,-2 -93,2 Z");
            L(d, gleam, "M-92,-2 Q-78,-5 -61,-28");
            O(d, mintAura, -82, -6, 30, 26);
            O(d, goldAura, -82, -6, 18, 18);
            Place(d, jewel, -83, -6, -14, 1.08, 1.24);
        });

        // Strong, well-proportioned dragon forelimb in luminous snow-pearl & gold filigree (proper muscular shoulder, elbow, forearm & talons).
        static readonly DrawingGroup fore = Paint(d =>
        {
            P(d, frost, outer, "M-12,-13 Q1,-22 17,-10 L26,-12 20,-2 23,8 16,8 Q16,19 10,24 L-18,39 -29,36 -27,28 -6,12 Q-21,8 -12,-13 Z");
            P(d, armor, null, "M16,0 Q12,15 -1,16 L-24,32 -28,34 -19,37 10,22 Q16,19 16,9 L23,9 Z");
            P(d, frost, inner, "M-12,6 C-21,-16 -7,-24 12,-27 L8,-20 18,-19 15,-10 22,-12 Q16,1 7,6 L8,-1 -1,4 -3,-5 Z");
            P(d, white, null, "M-14,-10 Q-12,-22 7,-25 L-5,-11 -6,-16 Z");
            P(d, scale, seam, "M-14,-10 Q-8,-19 5,-20 L2,-13 12,-15 Q11,-9 4,-6 L-5,-4 Z");
            P(d, scale, inner, "M-10,12 L-4,7 8,12 17,11 13,18 20,18 7,25 -2,22 -6,27 -16,24 Z");
            L(d, seam, "M-5,12 L0,17 12,17 M-1,21 L7,20");
            Place(d, fleck, -6, -7, -25, 0.66, 0.66); Place(d, fleck, 3, -9, -25, 0.66, 0.64);
            Place(d, fleck, -2, -2, -25, 0.59, 0.66); Place(d, fleck, 7, -4, -25, 0.52, 0.58);
            Place(d, fleck, 0, 4, -25, 0.45, 0.48);
            L(d, ice, "M-15,21 L-9,14 -6,15 M-11,24 L-5,19");
            // Sleek pearlescent bracer plates with fine golden edge highlight
            P(d, frost, inner, "M-23,26 L-18,19 -9,23 -7,32 -14,36 -17,29 Z");
            P(d, frost, inner, "M-32,30 L-27,24 -16,29 -15,38 -22,41 -25,34 Z");
            L(d, gleam, "M-27,25 L-17,29 M-18,20 L-10,24");
            // Broad, powerful sculpted snow-pearl dragon forepaw & curled amethyst crystal talons
            P(d, frost, outer, "M-24,36 Q-19,34 -13,39 L-9,45 -17,43 -18,51 -25,53 -34,50 -40,44 -35,33 -30,30 Z");
            P(d, clawIce, inner,
                "M-39,39 Q-47,44 -43,54 Q-40,48 -35,47 L-33,40 Z " +
                "M-32,44 Q-37,51 -31,59 L-27,51 -25,46 Z " +
                "M-22,45 Q-26,54 -19,57 L-16,49 -17,45 Z " +
                "M-15,37 Q-6,35 -6,44 L-13,42 Z");
            P(d, scale, seam, "M-39,40 L-38,36 -32,32 -27,37 -31,43 Z M-32,44 L-29,38 -23,38 -21,46 -26,48 Z M-23,45 L-19,40 -15,43 -16,48 Z");
            L(d, glint, "M-43,50 L-40,45 M-32,50 L-31,48 M-21,51 L-20,48");
        });

        // Strong, well-proportioned dragon hindlimb in luminous snow-pearl (natural muscular thigh, hock & talons — no toothpick legs!).
        static readonly DrawingGroup hind = Paint(d =>
        {
            P(d, frost, null, "M-21,-12 Q-8,-29 16,-19 L34,-25 30,-15 44,-17 30,-2 20,15 32,22 44,37 56,36 51,43 60,47 50,49 43,58 33,50 31,41 11,32 Q-15,27 -21,14 Q-29,1 -21,-12 Z");
            L(d, outer, "M-14,-19 Q-4,-27 16,-19 L34,-25 30,-15 44,-17 30,-2 20,15 32,22 44,37 56,36 51,43 60,47 50,49 43,58 33,50 31,41 11,32 Q-10,27 -18,17");
            L(d, seam, "M-18,17 Q-26,3 -20,-11 Q-18,-15 -14,-19");
            P(d, frost, inner, "M-20,-10 Q-7,-23 11,-27 L26,-21 13,-14 14,-5 Z");
            L(d, seam, "M-17,-10 Q-13,-17 -4,-19 L1,-16 9,-20 14,-14");
            P(d, armor, null, "M15,-16 Q31,-6 14,9 L11,14 22,21 37,37 48,41 39,42 41,51 34,47 33,41 11,30 Q-9,30 -19,15 C-1,23 21,8 15,-16 Z");
            P(d, scale, seam, "M-21,3 Q-21,-17 3,-18 L15,-10 10,-7 16,-4 Q10,12 -4,12 L-11,19 Z");
            P(d, white, null, "M-20,1 Q-17,-15 -3,-15 L-9,-8 -4,-3 -13,-3 -15,7 Z");
            P(d, white, inner, "M13,-15 L32,-22 24,-11 37,-14 22,0 17,-8 10,-8 Z");
            Place(d, fleck, -9, -9, 32, 0.68, 0.61); Place(d, fleck, -1, -12, 35, 0.61, 0.57);
            Place(d, fleck, 7, -9, 27, 0.55, 0.58); Place(d, fleck, -14, -3, 28, 0.57, 0.54);
            Place(d, fleck, -4, -4, 32, 0.76, 0.75); Place(d, fleck, 5, -2, 26, 0.72, 0.71);
            Place(d, fleck, -10, 3, 29, 0.62, 0.60); Place(d, fleck, -2, 4, 32, 0.58, 0.58);
            L(d, ice, "M-17,8 Q-12,14 2,10");
            P(d, frost, inner, "M15,12 L23,13 33,9 27,20 34,20 37,31 29,30 20,22 Z");
            P(d, scale, seam, "M28,29 L38,26 42,35 35,35 39,39 31,38 Z");
            L(d, gleam, "M29,29 L38,27");
            P(d, clawIce, inner, "M36,48 Q36,57 48,62 L45,53 Z M45,51 Q49,59 58,60 L52,49 Z M50,46 Q57,53 64,52 L57,45 Z");
            P(d, frost, seam, "M38,43 L42,47 42,54 37,51 Z M43,46 L46,43 54,49 50,53 Z M48,43 L52,41 59,46 55,48 Z");
        });

        // =========================================================================
        // 3. LONG FLOWING CELESTIAL STAR TAIL & LUMINOUS AURORA TAIL PLUME
        // =========================================================================
        static readonly DrawingGroup train = Paint(d =>
        {
            P(d, frost, outer, "M-8,-13 Q10,-21 28,-11 Q45,-3 60,10 Q76,22 95,24 L86,31 89,38 74,43 Q58,41 34,29 L-4,12 Z");
            P(d, armor, null, "M0,2 Q22,3 46,19 Q68,33 84,32 L76,37 83,38 74,42 Q54,38 28,26 Z");
            P(d, plume, inner, "M4,-11 L23,-26 22,-14 42,-19 37,-9 57,-9 52,-1 69,4 54,8 33,-3 16,-6 Z");
            P(d, white, null, "M18,-10 L39,-16 22,-8 Z M38,-8 L54,-8 43,-4 Z");
            L(d, seam, "M38,-2 L30,7 33,15 M50,3 L43,13 46,21 M63,11 L55,21 58,28 M73,19 L66,27 68,34");
            L(d, ice, "M30,9 Q44,15 54,22 M58,23 L72,29");
            Place(d, fleck, 28, -2, 15, 0.70, 0.62);
            Place(d, fleck, 46, 5, 28, 0.66, 0.60);
            Place(d, fleck, 58, 10, 30, 0.62, 0.56);
        });

        static readonly DrawingGroup curl = Paint(d =>
        {
            // Longer sweeping pearlescent tail curve with seamless root overlap
            P(d, frost, null, "M-19,-7 C12,-4 46,-10 66,-44 L78,-35 Q53,22 -16,11 C-23,9 -23,-6 -19,-7 Z");
            L(d, outer, "M-15,-8 C14,-4 46,-10 66,-44 L78,-35 Q53,22 -15,11");
            P(d, armor, null, "M-15,2 Q34,14 72,-36 Q46,18 -13,10 Z");
            P(d, plume, inner, "M-14,-7 L-8,-18 -1,-10 10,-21 15,-10 25,-21 32,-13 43,-27 47,-15 Q20,-3 -14,-7 Z");
            L(d, seam, "M0,-5 L5,4 M14,-6 L19,3 M28,-9 L33,-1 M41,-15 L46,-7 M52,-23 L57,-16 M60,-32 L65,-25");
            L(d, ice, "M-6,-4 Q38,1 65,-38");
            Place(d, fleck, 18, -5, -13, 0.54, 0.44);
            Place(d, fleck, 30, -9, -18, 0.50, 0.46);
            Place(d, fleck, 41, -14, -22, 0.48, 0.44);
            P(d, gold, bezel, "M59,-36 L64,-43 78,-36 74,-29 Z");
            L(d, gleam, "M63,-37 L73,-32");
        });

        static readonly DrawingGroup fin = Paint(d =>
        {
            // Expanded celestial aurora tail fan with luminous opal star & trailing filament wisps!
            O(d, mintAura, 6, -34, 42, 46);
            O(d, goldAura, 4, -28, 24, 24);
            P(d, frost, outer, "M-9,-1 Q2,-22 -6,-44 Q11,-38 12,-9 L7,7 Z");
            P(d, plume, inner, "M-6,-20 Q-10,-58 -32,-88 Q-7,-78 5,-56 Q16,-82 32,-92 L21,-52 36,-64 Q32,-26 8,-10 Z");
            P(d, opal, inner, "M-4,-15 Q-2,-44 -16,-68 L4,-48 23,-76 15,-42 28,-52 Q21,-22 5,-13 Z");
            L(d, ice, "M7,-17 Q4,-52 21,-68");
            L(d, rim, "M0,-42 Q-4,-74 -32,-96 M24,-66 Q38,-72 44,-94");
            Place(d, jewel, 4, -28, 10, 1.38, 1.62);
            Star(d, 34, -66, 5.8, moon);
            Star(d, -16, -84, 4.2, honey);
            Star(d, 14, -82, 3.2, white);
        });

        // =========================================================================
        // 4. EXPANDED STAINED-GLASS AURORA GALAXY WINGS (With Luminous Rim & Starlight!)
        // =========================================================================
        static readonly DrawingGroup sail = Paint(d =>
        {
            // Expanded, more majestic celestial wing sweep (12% grander silhouette!)
            const string edge = "M0,-102 C40,-148 122,-182 200,-196 C164,-158 164,-130 194,-108 Q140,-112 168,-54 Q114,-68 124,-10 Q78,-34 66,18 Q33,-10 0,4 Z";
            P(d, Silk(66, "2D2668", "463FA0", "7B78DE", "C5BCFF", "E0FBFF"), outer, edge);
            d.PushClip(Geometry.Parse(edge));
            // Luminous aurora borealis ribbons glowing inside the starry galaxy wing
            O(d, Halo("D084FAFF"), 118, -142, 102, 76);
            O(d, Halo("C84E42B4"), 72, -88, 86, 78);
            O(d, Halo("72FFEBA6"), 148, -155, 62, 48);
            P(d, Flat("7C8CEEFF"), null, "M-6,-76 Q42,-20 114,-106 C154,-152 180,-128 206,-182 Q188,-102 114,-78 Q48,-66 30,-10 Z");
            P(d, Flat("5AE6FFFF"), null, "M32,-74 C88,-118 98,-80 178,-172 Q120,-76 56,-66 Z");
            L(d, Edge("B2B8FFF8", 1.45), "M14,-46 C74,-98 134,-60 180,-174 M26,-48 C92,-90 156,-80 192,-162");
            // Soft recessed folds + glowing crescent edge shimmer along scallops
            P(d, Flat("74292066"), null,
                "M5,-91 Q72,-112 156,-114 Q68,-102 5,-80 Z " +
                "M4,-91 Q88,-90 162,-58 Q68,-88 30,-80 Z " +
                "M3,-92 Q88,-54 118,-18 Q60,-64 25,-70 Z " +
                "M0,-95 Q56,-36 64,10 Q38,-56 0,-69 Z");
            P(d, Flat("78E6FCFF"), null,
                "M172,-170 Q138,-142 112,-132 Q158,-136 184,-118 Q166,-144 172,-170 Z " +
                "M170,-108 Q150,-98 106,-94 Q150,-80 160,-66 Q152,-96 170,-108 Z " +
                "M144,-56 Q124,-56 90,-66 Q116,-38 120,-18 Q114,-52 144,-56 Z " +
                "M106,-14 Q80,-18 54,-50 Q68,-10 70,6 Q78,-16 106,-14 Z");

            var rand = new Random(417);
            for (int i = 0; i < 96; ++i)
            {
                double x = 14 + rand.NextDouble() * 172, y = -186 + rand.NextDouble() * 184;
                double r = 0.38 + 0.68 * rand.NextDouble();
                O(d, i % 4 == 0 ? honey : (i % 3 == 0 ? moon : white), x, y, r, r);
            }
            // Crisp golden-cyan constellation astrolabe filigree!
            L(d, Edge("D8F8FCFF", 0.82),
                "M26,-42 L44,-66 72,-56 92,-88 126,-96 144,-140 166,-150 M44,-66 L70,-108 96,-126 112,-156");
            Star(d, 92, -88, 8.6, honey);
            Star(d, 44, -66, 5.4, moon);
            Star(d, 126, -96, 5.0, white);
            Star(d, 144, -140, 7.2, white);
            Star(d, 70, -108, 4.2, honey);
            Star(d, 112, -156, 5.4, moon);
            Star(d, 82, -34, 4.4, white);
            Star(d, 58, -18, 3.0, moon);
            d.Pop();

            // Iridescent glowing edge trace along wing trailing scallops
            L(d, Edge("EBFAFFFF", 1.25),
                "M189,-189 Q144,-138 190,-110 M182,-107 Q136,-104 166,-56 M162,-53 Q112,-66 122,-14 M118,-10 Q80,-28 66,14");

            // Slender pearlescent leaded-glass wing fingers
            P(d, frost, inner, "M0,-103 C44,-124 134,-134 194,-108 C148,-120 74,-116 8,-93 L1,-91 Z");
            P(d, scale, inner, "M1,-100 C68,-108 138,-84 168,-54 Q96,-94 4,-91 Z");
            P(d, frost, inner, "M2,-98 Q78,-84 124,-10 Q74,-70 4,-88 Z");
            P(d, scale, inner, "M-1,-96 Q56,-64 66,18 Q43,-60 0,-80 Z");
            L(d, ice, "M12,-105 Q76,-128 162,-115 M20,-97 Q94,-95 148,-68 M16,-91 Q72,-70 110,-30 M12,-83 Q42,-56 58,-15");

            // Sweeping luminous snow-pearl leading wing crest + opal inlay
            P(d, frost, outer, "M-5,-102 C22,-140 102,-180 204,-200 L189,-185 Q118,-168 48,-124 L4,-88 Z");
            P(d, white, null, "M6,-107 Q58,-168 196,-196 Q118,-178 40,-132 L12,-104 Z");
            L(d, rim, "M124,-180 Q162,-192 203,-200");
            P(d, opal, inner, "M18,-118 Q54,-152 84,-158 Q62,-148 38,-124 L36,-132 Z");
            P(d, frost, inner, "M-4,-103 Q4,-120 48,-150 L38,-134 56,-138 32,-115 30,-119 8,-95 Z");
            P(d, white, null, "M4,-107 Q14,-124 42,-144 L20,-118 26,-122 Z");

            // Sleek pearlescent radial arm with feathered wrist & tapered shoulder (cleanly blended into back!)
            P(d, frost, null, "M-11,-5 Q-15,-20 -10,-43 Q-2,-70 -9,-98 L-20,-116 -10,-112 Q-8,-126 4,-140 L4,-114 14,-120 11,-105 21,-106 11,-88 Q10,-72 8,-45 L6,-14 10,-4 -2,2 Z");
            L(d, outer, "M-11,-5 Q-15,-20 -10,-43 Q-2,-70 -9,-98 L-20,-116 -10,-112 Q-8,-126 4,-140 L4,-114 14,-120 11,-105 21,-106 11,-88 Q10,-72 8,-45 L6,-14");
            P(d, white, null, "M-10,-6 Q-11,-33 0,-63 L-4,-99 1,-90 1,-106 9,-110 4,-98 12,-102 4,-83 3,-53 Z");
            P(d, gold, bezel, "M-7,-87 L1,-82 9,-92 8,-85 1,-77 -7,-81 Z");
            P(d, opal, inner, "M0,-90 L4.5,-82 1,-73 -3.5,-81 Z");
            L(d, glint, "M0,-87 L1,-79");
            L(d, ice, "M-7,-58 L-3,-75 M-10,-42 L-7,-52");
            // Feathered pearl shoulder plumes blending gracefully over wing root
            P(d, white, inner, "M-13,-26 L-9,-44 -4,-33 8,-50 7,-28 16,-36 10,-15 18,-17 7,-5 -3,0 -12,-8 Z");
            Place(d, fleck, -7, -13, -34, 0.66, 0.72);
            Place(d, fleck, 0, -18, -32, 0.56, 0.50);
        });

        // 2x raster-cached immutable art layers for ultra-fast, razor-crisp 60fps flight
        private sealed class Parts
        {
            internal readonly Drawing Sail, FarSail, Fore, Hind, FarFore, FarHind, Train, Curl, Fin, Body, Mane, Head, Eye, HaloRing;
            internal long Bytes { get; private set; }

            private Drawing Far(Drawing lit, Brush tint)
            {
                return Layer(Paint(d =>
                {
                    d.DrawDrawing(lit);
                    d.PushOpacityMask(new DrawingBrush(lit));
                    d.DrawRectangle(tint, null, lit.Bounds);
                    d.Pop();
                }));
            }

            public Parts()
            {
                Sail = Layer(sail);
                FarSail = Far(Sail, Silk(75, "1E2E3888", "66424A9E", "92312862"));
                Fore = Layer(fore);
                Hind = Layer(hind);
                var tint = Flat("5A594AA6");
                FarFore = Far(Fore, tint);
                FarHind = Far(Hind, tint);
                Train = Layer(train);
                Curl = Layer(curl);
                Fin = Layer(fin);
                Body = Layer(body);
                Mane = Layer(mane);
                Head = Layer(Paint(d => { d.DrawDrawing(crown); d.DrawDrawing(skull); }));
                Eye = Layer(pupil);
                HaloRing = Layer(divineHalo);
            }

            private Drawing Layer(Drawing drawing)
            {
#if PURE_VECTOR
                return drawing;
#else
                const int density = 2;
                Rect b = drawing.Bounds;
                double left = Math.Floor(b.Left) - 1, top = Math.Floor(b.Top) - 1;
                int w = (int)(Math.Ceiling(b.Right) - left) + 1, h = (int)(Math.Ceiling(b.Bottom) - top) + 1;
                var v = new DrawingVisual();
                using (var d = v.RenderOpen())
                {
                    d.PushTransform(new TranslateTransform(-left, -top));
                    d.DrawDrawing(drawing);
                    d.Pop();
                }
                RenderTargetBitmap target;
                try
                {
                    target = new RenderTargetBitmap(w * density, h * density, 96 * density, 96 * density, PixelFormats.Pbgra32);
                    target.Render(v);
                    target.Freeze();
                }
                catch (InvalidOperationException) { return drawing; }
                catch (System.Runtime.InteropServices.COMException) { return drawing; }
                Bytes += 4L * target.PixelWidth * target.PixelHeight;
                var g = new DrawingGroup();
                RenderOptions.SetBitmapScalingMode(g, BitmapScalingMode.HighQuality);
                using (var d = g.Open()) d.DrawImage(target, new Rect(left, top, w, h));
                g.Freeze();
                return g;
#endif
            }
        }

        private static class Layers
        {
            internal static readonly Parts Art = new Parts();
            static Layers() { }
        }

        internal static long WarmUp() { return Layers.Art.Bytes; }

        private readonly MatrixTransform[] joints = new MatrixTransform[36];
        private int used;

        public StarDragonArt()
        {
            for (int i = 0; i < joints.Length; ++i) joints[i] = new MatrixTransform();
        }

        void At(DrawingContext d, double x, double y, double degrees, double sx = 1, double sy = 1, double sweep = 0)
        {
            var m = new Matrix(sx, sweep, 0, sy, 0, 0);
            if (degrees != 0) m.Rotate(degrees);
            m.Translate(x, y);
            var j = joints[used++];
            j.Matrix = m;
            d.PushTransform(j);
        }

        void Wing(DrawingContext d, double phase, bool back, double spread)
        {
            double power = 0.5 - 0.5 * Math.Cos(phase);
            power *= 0.76 + 0.24 * power;
            double wrist = 0.5 - 0.5 * Math.Cos(phase - 0.62);
            double fold = 1.0 - spread;
            double angle = (back ? -30 : -2) + (back ? 28 : 39) * power + fold * 18;
            double length = (back ? 0.82 : 1.02) * (0.99 - 0.27 * power - 0.22 * fold);
            double span = (back ? 0.76 : 0.95) * (1.0 - 0.15 * power);
            At(d, back ? -22 : -6, back ? -31 : -17, angle, span, length, 0.13 * (wrist - power));
            d.DrawDrawing(back ? Layers.Art.FarSail : Layers.Art.Sail);
            if (!back)
            {
                Shine(d, 144, -140, 0.48 + 0.72 * PearlDragon.Step(Math.Cos(phase - 0.3), 0.25, 1));
                Shine(d, 92, -88, 0.35 + 0.68 * PearlDragon.Step(Math.Cos(phase - 1.4), 0.30, 1));
                Shine(d, 82, -34, 0.28 + 0.65 * PearlDragon.Step(Math.Cos(phase - 2.1), 0.35, 1));
            }
            d.Pop();
        }

        void Shine(DrawingContext d, double x, double y, double amount)
        {
            if (used >= joints.Length) return;
            At(d, x, y, 0, amount, amount);
            d.DrawDrawing(glimmer);
            d.Pop();
        }

        // Flowing translucent divine silk sash (仙气羽衣飘带) with soft aurora glow + bright core + trailing star motes!
        void CelestialRibbon(DrawingContext d, double startX, double startY, double length, double amp, double freq, double speed, double t, double phaseOffset, Pen glowPen, Pen corePen, bool stars)
        {
            const int segs = 16;
            Point prev = new Point(startX, startY);
            for (int i = 1; i <= segs; ++i)
            {
                double u = (double)i / segs;
                double x = startX + u * length;
                double wave = Math.Sin(t * speed - u * freq + phaseOffset) * amp * (0.20 + 1.05 * u);
                double arc = -Math.Sin(u * Math.PI) * amp * 0.52;
                Point cur = new Point(x, startY + wave + arc);
                double alpha = Math.Sin(Math.Min(1.0, u * 4.5) * Math.PI * 0.5) * (1.0 - u * 0.84);
                d.PushOpacity(alpha);
                d.DrawLine(glowPen, prev, cur);
                d.DrawLine(corePen, prev, cur);
                d.Pop();
                if (stars && (i == 5 || i == 10 || i == 14))
                {
                    Shine(d, cur.X, cur.Y, (0.42 - u * 0.22) * (0.75 + 0.25 * Math.Sin(t * 7 + i)));
                }
                prev = cur;
            }
        }

        internal void Soar(DrawingContext d, double t, double spread, bool facingRight, double pitch)
        {
            used = 0;
            double phase = (t - 1.074) * 8.2;
            double stroke = Math.Cos(phase - 0.78);
            double look = PearlDragon.Step(t, 0.98, 1.74);

            // Soft luminous celestial pearl & aurora aura behind the soaring white dragon
            O(d, pearlAura, 0, -24, 182, 98);

            // Keep the full elongated dragon + expanded wingtips comfortably inside FlightSprite's 520x414 window!
            At(d, facingRight ? 26 : -26, 12 + 4.5 * stroke, pitch, (facingRight ? -1 : 1) * 0.94, 0.94);

            // Back flowing divine aurora silk sashes trailing from her crown & shoulder!
            CelestialRibbon(d, -118, -70, 260, 20, 6.2, 8.8, t, 0.0, ribbonLilacGlow, ribbonLilac, true);
            CelestialRibbon(d, -86, -16, 250, 17, 5.6, 8.2, t, 1.7, ribbonGoldGlow, ribbonGold, false);

            // Slowly rotating celestial astrolabe ring halo glowing clearly behind her snowy crown!
            d.PushOpacity(0.86 * spread);
            At(d, -124, -96 + stroke * 2, (t * 26.0) % 360.0, 0.96, 0.96);
            d.DrawDrawing(Layers.Art.HaloRing);
            d.Pop();
            d.Pop();

            // 1. Far majestic aurora wing & well-proportioned far dragon limbs
            Wing(d, phase + 0.35, true, spread);
            At(d, -68, 4, 14 + stroke * 7, 0.94, 1.12); d.DrawDrawing(Layers.Art.FarFore); d.Pop();
            At(d, 34, 13, 12 + stroke * 5, 0.96, 0.89); d.DrawDrawing(Layers.Art.FarHind); d.Pop();

            // 2. Elongated 3-joint undulating pearl tail & radiant aurora tail fan
            At(d, 68, 0, 2 + 7 * Math.Sin(t * 6.2));
            At(d, 78, 30, 3 + 10 * Math.Sin(t * 6.2 - 1.0), 1.12, 1.08);
            At(d, 68, -38, 4 + 12 * Math.Sin(t * 6.2 - 2.0) + 6 * stroke);
            d.DrawDrawing(Layers.Art.Fin);
            Shine(d, 4, -28, 1.32 + 0.34 * Math.Sin(7.4 * t));
            d.Pop();
            d.DrawDrawing(Layers.Art.Curl);
            d.Pop();
            d.DrawDrawing(Layers.Art.Train);
            d.Pop();

            // 3. Slender S-curve snow-pearl wyrm body & glowing opal chest star
            d.DrawDrawing(Layers.Art.Body);

            // 4. Sculpted muscular near hind limb sweeping cleanly below the tail line
            At(d, 60, 8, -8 + stroke * 4, 1.04, 1.02); d.DrawDrawing(Layers.Art.Hind); d.Pop();

            // 5. Near majestic stained-glass aurora wing
            Wing(d, phase, false, spread);

            // 6. Sculpted muscular near forelimb below the glowing chest star
            At(d, -36, 11, -18 + 7 * stroke - 8 * (1 - spread), 1.05, 1.14); d.DrawDrawing(Layers.Art.Fore); d.Pop();

            // 7. Front luminous aurora-mint celestial silk sash weaving gracefully past her flank!
            CelestialRibbon(d, -84, -8, 275, 22, 6.4, 9.2, t, 3.2, ribbonMintGlow, ribbonMint, true);

            // 8. Regal elongated swan-neck dragon head, wind mane, crystal horns & star eye!
            double shut = PearlDragon.Step(t, 0.735, 0.796) * (1 - PearlDragon.Step(t, 0.80, 0.88));
            At(d, -152, -74 + stroke * 2, 3.5 + 2.2 * stroke - 10 * look, 1.0, 1.0);
            At(d, 0, 2, 7 * Math.Sin(phase - 0.8)); d.DrawDrawing(Layers.Art.Mane); d.Pop();
            d.DrawDrawing(Layers.Art.Head);
            Shine(d, 19, -9, 0.50 + 0.82 * PearlDragon.Step(Math.Cos(t * 6 - 0.45), 0.50, 1));
            At(d, 0, shut, 0, 1, 1 - 0.90 * shut); d.DrawDrawing(Layers.Art.Eye);
            Shine(d, -10.0, -1.8, 0.16 + 0.42 * PearlDragon.Step(Math.Cos(phase), 0.44, 1));
            d.Pop();
            d.Pop();

            d.Pop();
        }
    }
}
