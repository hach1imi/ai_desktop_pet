using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HakimiDesktopPet
{
    // Starlight Neon Hakimi strip hovering directly above Antigravity's composer box.
    // Pre-frozen brushes/pens/geometries and reusable transforms keep rendering zero-allocation.
    internal sealed class HakimiSky : FrameworkElement
    {
        internal const int SkyHeight = 114;
        private const double Ridge = SkyHeight - 4;
        internal const double Feet = Ridge - 2;
        internal const double CenterAboveFeet = 42;
        internal bool InFlight;
        internal double LandedAt = -100;
        private readonly ScaleTransform landing = new ScaleTransform();

        // Mood state codes:
        // 0=happy, 1=working, 2=fond, 3=cheer, 4=hiss, 5=empty, 6=aba
        private readonly BitmapSource happy, happyBlink, working;
        private readonly BitmapSource fond1, fond2, cheer1, cheer2;
        private readonly BitmapSource hiss1, hiss2, empty1, empty2, aba1, aba2;

        private double time, lastTime = -1, change = -10, fade = 1;
        private int pose = -1, prior;
        private int mode; // 0=patrol, 1=right, 2=left
        private bool snowy, lightTheme;

        // Smooth integrated patrol & chased-star state
        private double posX = -1;
        private double facing = 1;
        private double stepPhase;
        private double turnHop;
        private double starX = -1;
        private double starY = Ridge - 38;

        // Blink scheduler
        private double nextBlink = 2.6, blinkEnd = -1;
        private bool doubleBlink;

        // Cached terrain per width
        private double span;
        private Geometry snowBank;
        private readonly Geometry[] streaks = new Geometry[3];

        // Reusable transforms (zero per-frame allocations)
        private readonly TranslateTransform dock = new TranslateTransform();
        private readonly TranslateTransform body = new TranslateTransform();
        private readonly RotateTransform lean = new RotateTransform(0, 0, -10);
        private readonly ScaleTransform squish = new ScaleTransform(1, 1, 0, 0);
        private readonly TranslateTransform haloOffset = new TranslateTransform(0, -6);
        private readonly ScaleTransform haloPlane = new ScaleTransform(1, 0.24);
        private readonly RotateTransform haloSpin = new RotateTransform();
        private readonly RotateTransform starSpin = new RotateTransform();
        private readonly TranslateTransform starPos = new TranslateTransform();
        private readonly TranslateTransform[] glints = new TranslateTransform[112];
        private readonly ScaleTransform[] sizes = new ScaleTransform[112];
        private int slot;

        private struct Spark { public double X, Y, Rate, Size, Phase; }
        private readonly Spark[] stars = new Spark[56];

        // Signature Hakimi Starlight Neon Palette (Dark & Light variants)
        private static readonly Brush
            periwinkle = Paint("#8B7CFF"),
            rosePink = Paint("#F472B6"),
            amberGold = Paint("#FBBF24"),
            starCyan = Paint("#93C5FD"),
            lavender = Paint("#C4B5FD"),
            frostWhite = Paint("#F8FAFC"),
            iceSnow = Paint("#DDF0FF"),
            iceSnowLight = Paint("#E0F2FE"),
            violetRich = Paint("#7C3AED"),
            roseRich = Paint("#EC4899"),
            amberRich = Paint("#F59E0B"),
            cyanRich = Paint("#3B82F6");

        private static readonly Brush
            hazeDark = Glow("#5E241C54"),
            hazeLight = Glow("#308B7CFF"),
            auraDark = Glow("#588B7CFF"),
            auraLight = Glow("#388B7CFF"),
            roseAura = Glow("#44F472B6"),
            cyanGlow = Glow("#7A7DD3FC"),
            amberGlow = Glow("#6CFBBF24"),
            shadowDark = Glow("#66201944"),
            shadowLight = Glow("#3A6366F1");

        private static readonly Pen[] threadsDark =
        {
            Line("#7A93C5FD", 1.15),
            Line("#72F472B6", 1.05),
            Line("#5EFBBF24", 0.85)
        };
        private static readonly Pen[] threadsLight =
        {
            Line("#786366F1", 1.15),
            Line("#6CEB4899", 1.05),
            Line("#64D97706", 0.85)
        };

        private static readonly Pen
            constellationDark = Line("#76C4B5FD", 0.8),
            constellationLight = Line("#6A7C3AED", 0.85),
            frostDark = Line("#B8FFFFFF", 0.75),
            frostLight = Line("#9C93C5FD", 0.85),
            shootDark = Line("#D6F472B6", 1.15),
            shootLight = Line("#C47C3AED", 1.15),
            haloCyan = Line("#D093C5FD", 1.05),
            haloPink = Line("#C4F472B6", 0.85),
            haloGold = Line("#DCFBBF24", 0.95),
            comicRose = Line("#F43F5E", 1.55);

        private static readonly Geometry jewel = Shape("M0,-1 C.16,-.26 .24,-.18 .86,0 C.24,.16 .16,.24 0,1 C-.16,.24 -.24,.16 -.86,0 C-.24,-.18 -.16,-.26 0,-1 Z");
        private static readonly Geometry heart = Shape("M0,3.2 C-4.4,0 -5.2,-4.0 -2.2,-4.6 C-.7,-4.9 0,-3.5 0,-2.6 C0,-3.5 .7,-4.9 2.2,-4.6 C5.2,-4.0 4.4,0 0,3.2 Z");
        private static readonly DrawingGroup neonHalo = BuildNeonHalo();

        public HakimiSky(Func<string, BitmapSource> art)
        {
            happy = art("hakimi_happy.png");
            happyBlink = art("hakimi_happy_blink.png");
            working = art("hakimi_working.png");
            fond1 = art("hakimi_fond.png");
            fond2 = art("hakimi_fond_f2.png");
            cheer1 = art("hakimi_cheer.png");
            cheer2 = art("hakimi_cheer_f2.png");
            hiss1 = art("hakimi_hiss.png");
            hiss2 = art("hakimi_hiss_f2.png");
            empty1 = art("hakimi_empty.png");
            empty2 = art("hakimi_empty_f2.png");
            aba1 = art("hakimi_aba.png");
            aba2 = art("hakimi_aba_f2.png");

            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
            ClipToBounds = true;

            var rng = new Random(729);
            for (int i = 0; i < stars.Length; ++i)
            {
                stars[i] = new Spark
                {
                    X = rng.NextDouble(),
                    Y = rng.NextDouble(),
                    Rate = 0.48 + rng.NextDouble() * 0.95,
                    Size = 0.55 + rng.NextDouble() * 0.95,
                    Phase = rng.NextDouble() * 6.283
                };
            }
            for (int i = 0; i < glints.Length; ++i)
            {
                glints[i] = new TranslateTransform();
                sizes[i] = new ScaleTransform();
            }
        }

        private static Brush Paint(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        private static Brush Glow(string hex)
        {
            var c = (Color)ColorConverter.ConvertFromString(hex);
            var b = new RadialGradientBrush(c, Color.FromArgb(0, c.R, c.G, c.B));
            b.Freeze();
            return b;
        }

        private static Pen Line(string hex, double width)
        {
            var p = new Pen(Paint(hex), width);
            p.StartLineCap = p.EndLineCap = PenLineCap.Round;
            p.LineJoin = PenLineJoin.Round;
            p.Freeze();
            return p;
        }

        private static Geometry Shape(string data)
        {
            var g = Geometry.Parse(data);
            g.Freeze();
            return g;
        }

        private static Point P(double x, double y) { return new Point(x, y); }

        private static Point Polar(int i, int total, double radius)
        {
            double a = i * 2.0 * Math.PI / total;
            return P(Math.Cos(a) * radius, Math.Sin(a) * radius);
        }

        private static DrawingGroup BuildNeonHalo()
        {
            var g = new DrawingGroup();
            using (var c = g.Open())
            {
                c.DrawEllipse(null, haloCyan, P(0, 0), 58, 58);
                c.DrawEllipse(null, haloPink, P(0, 0), 49, 49);
                c.DrawEllipse(null, haloGold, P(0, 0), 41, 41);
                for (int i = 0; i < 36; ++i)
                {
                    bool major = (i % 6) == 0;
                    c.DrawLine(major ? haloGold : haloPink, Polar(i, 36, major ? 44 : 52), Polar(i, 36, 57));
                    if (major)
                    {
                        c.DrawLine(haloCyan, Polar(i, 36, 41), Polar((i + 12) % 36, 36, 41));
                        c.DrawEllipse((i % 12) == 0 ? rosePink : amberGold, null, Polar(i, 36, 59.5), 2.5, 2.5);
                    }
                }
            }
            g.Freeze();
            return g;
        }

        private static int ParseMood(string mood)
        {
            if (mood == "working") return 1;
            if (mood == "fond") return 2;
            if (mood == "cheer") return 3;
            if (mood == "hiss") return 4;
            if (mood == "empty" || mood == "lowIdle" || mood == "rest") return 5;
            if (mood == "aba") return 6;
            return 0; // happy / hungry
        }

        internal void Animate(double t, string mood, int dockMode, bool snow, bool isLight, bool hover)
        {
            int state = ParseMood(mood);
            if (pose != state)
            {
                prior = pose < 0 ? state : pose;
                pose = state;
                change = t;
            }

            double dt = lastTime < 0 ? 0.033 : Math.Max(0, Math.Min(0.08, t - lastTime));
            lastTime = t;
            time = t;
            mode = dockMode;
            snowy = snow;
            lightTheme = isLight;

            fade += ((hover ? 0.08 : 1.0) - fade) * 0.34;

            // Natural idle eye-blink scheduler for happy mood
            if (t >= nextBlink && t >= blinkEnd)
            {
                blinkEnd = t + 0.13;
                int h = ((int)(t * 89)) & 15;
                if (!doubleBlink && h < 4)
                {
                    doubleBlink = true;
                    nextBlink = blinkEnd + 0.14;
                }
                else
                {
                    doubleBlink = false;
                    nextBlink = blinkEnd + 3.1 + h * 0.16;
                }
            }

            UpdatePatrol(dt, ActualWidth);
            InvalidateVisual();
        }

        private void UpdatePatrol(double dt, double w)
        {
            if (w < 200) return;
            double margin = Math.Min(64, w * 0.22);
            double minX = margin;
            double maxX = Math.Max(minX + 10, w - margin);

            if (posX < 0)
            {
                posX = InitialSeat(w, mode);
                facing = mode == 2 ? 1 : -1;
                starX = Math.Max(24, Math.Min(w - 24, posX + facing * 54));
            }

            bool settling = InFlight || (time - LandedAt < 0.38);
            bool canPatrol = !settling && (mode == 0) && (pose == 0 || pose == 2 || pose == 3);
            if (canPatrol && w >= 240)
            {
                double speed = pose == 3 ? 56.0 : (pose == 2 ? 28.0 : 42.0);
                posX += facing * speed * dt;
                stepPhase += dt * (pose == 3 ? 9.6 : 7.4);
                if (posX >= maxX)
                {
                    posX = maxX;
                    facing = -1;
                    turnHop = 1.0;
                }
                else if (posX <= minX)
                {
                    posX = minX;
                    facing = 1;
                    turnHop = 1.0;
                }
            }
            else if (mode == 1 || mode == 2)
            {
                double anchorX = mode == 2 ? Math.Min(98, w * 0.28) : w - Math.Min(98, w * 0.28);
                posX += (anchorX - posX) * Math.Min(1.0, dt * 6.5);
                facing = mode == 2 ? 1 : -1;
            }
            else
            {
                if (posX < minX) posX = minX;
                if (posX > maxX) posX = maxX;
            }

            turnHop = Math.Max(0, turnHop - dt * 3.8);

            // Chased / companion star position with graceful swoop on turnarounds
            double lead = canPatrol ? 56.0 : 46.0;
            double targetStarX = Math.Max(22, Math.Min(w - 22, posX + facing * lead));
            double targetStarY = Ridge - (canPatrol ? 36.0 : 46.0) - Math.Sin(time * 4.0) * 7.5 - turnHop * 18.0;
            if (starX < 0) { starX = targetStarX; starY = targetStarY; }
            else
            {
                double follow = Math.Min(1.0, dt * 7.5);
                starX += (targetStarX - starX) * follow;
                starY += (targetStarY - starY) * follow;
            }
        }

        private void BuildTerrain(double w)
        {
            span = w;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(P(14, Ridge + 1), true, true);
                c.QuadraticBezierTo(P(24, Ridge - 5), P(34, Ridge - 4), true, false);
                int n = Math.Max(4, (int)(w / 22));
                double step = (w - 68) / n;
                for (int i = 1; i <= n; ++i)
                {
                    double x = 34 + step * i;
                    c.QuadraticBezierTo(P(x - step * 0.5, Ridge - 4 + Math.Sin(i * 6.1) * 2.0),
                        P(x, Ridge - 4 + Math.Cos(i * 3.3)), true, false);
                }
                c.QuadraticBezierTo(P(w - 24, Ridge - 5), P(w - 14, Ridge + 1), true, false);
            }
            g.Freeze();
            snowBank = g;

            for (int i = 0; i < 3; ++i)
            {
                var line = new StreamGeometry();
                using (var c = line.Open())
                {
                    c.BeginFigure(P(18, Ridge - 0.5), false, false);
                    c.BezierTo(P(w * 0.28, Ridge - 13 + i * 5.5), P(w * 0.68, Ridge + 8 - i * 5.5), P(w - 18, Ridge - 1), true, false);
                }
                line.Freeze();
                streaks[i] = line;
            }
        }

        private void Flash(DrawingContext c, double x, double y, double r, Brush color)
        {
            if (slot >= glints.Length) return;
            var offset = glints[slot];
            var scale = sizes[slot++];
            offset.X = x;
            offset.Y = y;
            scale.ScaleX = scale.ScaleY = r;
            c.PushTransform(offset);
            c.PushTransform(scale);
            c.DrawGeometry(color, null, jewel);
            c.Pop();
            c.Pop();
        }

        internal static double InitialSeat(double w, int dockMode)
        {
            double pos = Math.Min(98, w * 0.28);
            return dockMode == 2 ? pos : w - pos;
        }

        internal double CurrentXDip(double w, int dockMode)
        {
            if (posX < 0) return InitialSeat(w, dockMode);
            return Math.Max(48, Math.Min(w - 48, posX));
        }

        internal void ResetToSeat(double w, int dockMode)
        {
            posX = InitialSeat(w, dockMode);
            facing = dockMode == 2 ? 1 : -1;
            stepPhase = 0;
            turnHop = 0;
            starX = Math.Max(24, Math.Min(w - 24, posX + facing * 54));
            starY = Ridge - 38;
        }

        internal void Arrival(DrawingContext c, double t, string mood, bool snow, bool isLight)
        {
            time = t;
            snowy = snow;
            lightTheme = isLight;
            slot = 0;
            int st = ParseMood(mood);
            dock.X = 0;
            dock.Y = CenterAboveFeet;
            c.PushTransform(dock);
            DrawHakimi(c, st, 0);
            c.Pop();
        }

        protected override void OnRender(DrawingContext c)
        {
            double w = ActualWidth;
            if (w < 200 || pose < 0) return;
            if (Math.Abs(span - w) > 0.5) BuildTerrain(w);
            if (posX < 0) UpdatePatrol(0.033, w);
            slot = 0;

            double x = Math.Max(48, Math.Min(w - 48, posX));
            c.PushOpacity(fade);

            // Soft base horizon glow & Hakimi starlight aura
            c.DrawEllipse(lightTheme ? hazeLight : hazeDark, null, P(w * 0.5, Ridge), w * 0.52, 20);
            c.DrawEllipse(lightTheme ? auraLight : auraDark, null, P(x, Ridge - 18), 112, 60);
            if (!lightTheme) c.DrawEllipse(roseAura, null, P(x + facing * 14, Ridge - 24), 68, 38);

            DrawSkyAtmosphere(c, w, x);

            // Twin-color neon aurora ribbons kissing the composer rim
            Pen[] threads = lightTheme ? threadsLight : threadsDark;
            for (int i = 0; i < 3; ++i) c.DrawGeometry(null, threads[i], streaks[i]);
            if (snowy) c.DrawGeometry(lightTheme ? iceSnowLight : iceSnow, lightTheme ? frostLight : frostDark, snowBank);

            if (InFlight) { c.Pop(); return; }

            // Chased / companion star (hidden during aba/empty/hiss so mood reads clearly)
            if (pose == 0 || pose == 1 || pose == 2 || pose == 3)
            {
                DrawChasedStar(c);
            }

            // Hakimi actor with landing squash-and-stretch + spark burst
            dock.X = x;
            dock.Y = Feet;
            c.PushTransform(dock);
            double phase = Math.Min(1.0, (time - change) / 0.30);
            int state = phase < 0.45 ? prior : pose;
            double dip = prior != pose ? Math.Sin(phase * Math.PI) : 0;
            double landAge = Math.Max(0, time - LandedAt);
            bool landingPop = landAge < 0.60;
            if (landingPop)
            {
                double pulse = Math.Sin(landAge * 20.0) * Math.Exp(-landAge * 7.5);
                landing.ScaleX = 1.0 + 0.16 * pulse;
                landing.ScaleY = 1.0 - 0.28 * pulse;
                double lp = landAge / 0.60;
                for (int i = 0; i < 10; ++i)
                {
                    double sx = (i % 2 == 0 ? -1 : 1) * (12 + 4.5 * i + lp * 54);
                    double sy = -3 - (i % 3 + 1) * 30 * lp * (1.0 - lp);
                    Brush col = (i % 3 == 0) ? (lightTheme ? roseRich : rosePink)
                              : (i % 3 == 1) ? (lightTheme ? amberRich : amberGold)
                              : (lightTheme ? cyanRich : starCyan);
                    Flash(c, sx, sy, 5.2 * (1.0 - lp), col);
                }
                c.PushTransform(landing);
            }
            c.PushOpacity(1.0 - dip * 0.72);
            DrawHakimi(c, state, dip);
            c.Pop();
            if (landingPop) c.Pop();
            c.Pop();

            c.Pop();
        }

        private void DrawSkyAtmosphere(DrawingContext c, double w, double hakimiX)
        {
            Brush rose = lightTheme ? roseRich : rosePink;
            Brush gold = lightTheme ? amberRich : amberGold;
            Brush cyan = lightTheme ? cyanRich : starCyan;
            Brush violet = lightTheme ? violetRich : lavender;
            Pen link = lightTheme ? constellationLight : constellationDark;

            // Signature Heterochromia Twin-Star Constellation (fades softly if Hakimi patrols right over it)
            if (w > 330)
            {
                double cx = mode == 2 ? w - 62 : 62;
                double dist = Math.Abs(hakimiX - cx);
                double fadeNear = Math.Max(0.18, Math.Min(1.0, (dist - 36) / 72.0));
                double dir = mode == 2 ? -1 : 1;

                c.PushOpacity(fadeNear * (lightTheme ? 0.78 : 0.92));
                Point p0 = P(cx, Ridge - 26 + Math.Sin(time * 1.1) * 1.4);
                Point p1 = P(cx + dir * 24, Ridge - 42 + Math.Cos(time * 1.2) * 1.2);
                Point p2 = P(cx + dir * 48, Ridge - 24 + Math.Sin(time * 1.3 + 1.0) * 1.3);
                Point p3 = P(cx + dir * 74, Ridge - 38 + Math.Cos(time * 1.1 + 0.5) * 1.2);
                Point p4 = P(cx + dir * 98, Ridge - 18);

                c.DrawLine(link, p0, p1);
                c.DrawLine(link, p1, p2);
                c.DrawLine(link, p2, p3);
                c.DrawLine(link, p3, p4);

                // Heterochromia twin stars: Rose-Pink & Golden-Amber!
                c.DrawEllipse(roseAura, null, p1, 14, 14);
                c.DrawEllipse(amberGlow, null, p3, 14, 14);
                Flash(c, p0.X, p0.Y, 3.0, cyan);
                Flash(c, p1.X, p1.Y, 5.4 + Math.Sin(time * 2.5) * 0.6, rose);
                Flash(c, p2.X, p2.Y, 3.2, violet);
                Flash(c, p3.X, p3.Y, 5.4 + Math.Cos(time * 2.5) * 0.6, gold);
                Flash(c, p4.X, p4.Y, 2.6, cyan);
                c.Pop();
            }

            // Ambient stardust or winter snow drifting across full composer width
            int count = Math.Min(stars.Length, (int)(w / 14));
            for (int i = 0; i < count; ++i)
            {
                Spark s = stars[i];
                double drift = (s.Y + time * (snowy ? 0.085 : 0.068) * s.Rate) % 1.0;
                double sy = snowy
                    ? Ridge - (1.0 - drift) * 98.0
                    : Ridge - drift * 82.0 - 4.0;
                double sx = 12 + s.X * (w - 24) + 6.5 * Math.Sin(time * s.Rate + s.Phase);
                double intensity = Math.Sin(Math.PI * drift) * (0.68 + 0.32 * Math.Sin(time * 2.2 + s.Phase));
                c.PushOpacity(intensity * (snowy ? 0.86 : (lightTheme ? 0.58 : 0.72)));

                if (i % 6 == 0)
                {
                    Brush col = (i % 18 == 0) ? rose : (i % 12 == 0) ? gold : cyan;
                    Flash(c, sx, sy, 3.4 * s.Size, col);
                }
                else
                {
                    Brush dot = snowy ? (lightTheme ? starCyan : frostWhite) : (i % 3 == 0 ? rose : i % 2 == 0 ? violet : cyan);
                    c.DrawEllipse(dot, null, P(sx, sy), s.Size, s.Size);
                }
                c.Pop();
            }

            // Periodic neon shooting star
            double q = (time + 3.5) % 11.5;
            if (q < 1.25)
            {
                double u = q / 1.25;
                double sx = w * (0.80 - 0.50 * u);
                double sy = 10 + u * 70;
                c.PushOpacity(Math.Sin(Math.PI * u) * (lightTheme ? 0.82 : 0.95));
                Pen trail = lightTheme ? shootLight : shootDark;
                for (int i = 0; i < 10; ++i)
                {
                    c.PushOpacity(1.0 - i / 10.0);
                    c.DrawLine(trail, P(sx + 6 * i, sy - 2 * i), P(sx + 6 * i + 6, sy - 2 * i - 2));
                    c.Pop();
                }
                Flash(c, sx, sy, 5.8, lightTheme ? amberRich : frostWhite);
                c.Pop();
            }
        }

        private void DrawChasedStar(DrawingContext c)
        {
            double pulse = 1.0 + 0.14 * Math.Sin(time * 5.2);
            Brush core = lightTheme ? amberRich : amberGold;
            Brush halo = lightTheme ? cyanRich : starCyan;

            // Trailing sparkles behind the star
            for (int i = 1; i <= 3; ++i)
            {
                double tx = starX - facing * (i * 11.0);
                double ty = starY + Math.Sin(time * 4.5 - i * 0.9) * 4.0;
                c.PushOpacity(0.55 - i * 0.14);
                Flash(c, tx, ty, (3.4 - i * 0.6), i % 2 == 0 ? (lightTheme ? roseRich : rosePink) : halo);
                c.Pop();
            }

            c.DrawEllipse(amberGlow, null, P(starX, starY), 16 * pulse, 16 * pulse);
            c.DrawEllipse(cyanGlow, null, P(starX, starY), 10 * pulse, 10 * pulse);

            starPos.X = starX;
            starPos.Y = starY;
            starSpin.Angle = (time * 58.0) % 360.0;
            c.PushTransform(starPos);
            c.PushTransform(starSpin);
            Flash(c, 0, 0, 7.6 * pulse, core);
            Flash(c, 0, 0, 3.6 * pulse, frostWhite);
            c.Pop();
            c.Pop();
        }

        private BitmapSource PickSprite(int state)
        {
            if (state == 1) return working ?? happy;
            if (state == 2) return (((int)(time / 0.28)) & 1) == 1 ? (fond2 ?? fond1 ?? happy) : (fond1 ?? happy);
            if (state == 3) return (((int)(time / 0.22)) & 1) == 1 ? (cheer2 ?? cheer1 ?? happy) : (cheer1 ?? happy);
            if (state == 4) return (((int)(time / 0.18)) & 1) == 1 ? (hiss2 ?? hiss1 ?? happy) : (hiss1 ?? happy);
            if (state == 5) return (((int)(time / 0.68)) & 1) == 1 ? (empty2 ?? empty1 ?? happy) : (empty1 ?? happy);
            if (state == 6) return (((int)(time / 0.42)) & 1) == 1 ? (aba2 ?? aba1 ?? happy) : (aba1 ?? happy);
            // state == 0 (happy) with natural blink
            if (time < blinkEnd && happyBlink != null) return happyBlink;
            return happy;
        }

        private void DrawHakimi(DrawingContext c, int state, double dip)
        {
            BitmapSource frame = PickSprite(state);
            if (frame == null) return;

            bool work = state == 1;
            bool fond = state == 2;
            bool cheer = state == 3;
            bool hiss = state == 4;
            bool empty = state == 5;
            bool aba = state == 6;
            bool patrolling = (mode == 0) && (state == 0 || fond || cheer);

            double wave = Math.Sin(time * (work ? 2.9 : cheer ? 4.4 : 2.1));
            double trotArc = patrolling ? Math.Abs(Math.Sin(stepPhase)) : 0;

            double size = hiss ? 80 : (work ? 83 : (empty || aba ? 81 : 84));
            double rise = work
                ? 9.5 + wave * 3.0
                : patrolling
                    ? trotArc * (cheer ? 7.5 : 5.2) + turnHop * 6.5
                    : cheer
                        ? Math.Abs(wave) * 7.0
                        : hiss
                            ? Math.Abs(Math.Sin(time * 24.0)) * 2.5
                            : 0.5;

            // Soft ground shadow + starlight foot glow
            double shadowScale = Math.Max(0.65, 1.0 - rise * 0.018);
            c.DrawEllipse(lightTheme ? shadowLight : shadowDark, null, P(0, -1), 42 * shadowScale, 6.0 * shadowScale);
            c.DrawEllipse(work ? cyanGlow : roseAura, null, P(0, -2.5), 48 * shadowScale, 5.5 * shadowScale);

            // Zero-gravity spinning Neon Star Halo when working!
            if (work)
            {
                haloSpin.Angle = (time * 42.0) % 360.0;
                c.PushTransform(haloOffset);
                c.PushTransform(haloPlane);
                c.PushTransform(haloSpin);
                c.DrawDrawing(neonHalo);
                c.Pop();
                c.Pop();
                c.Pop();
            }

            // Compute cute expressiveness WITHOUT horizontally flipping heterochromia eyes!
            double jitterX = hiss ? Math.Sin(time * 42.0) * 1.8 : 0;
            body.X = jitterX;
            body.Y = -rise + dip * 5.0;

            double leanDeg = patrolling
                ? facing * 4.2 + Math.Sin(stepPhase) * 3.4
                : work
                    ? wave * 2.4
                    : aba
                        ? wave * 4.8
                        : empty
                            ? wave * 2.2
                            : hiss
                                ? Math.Sin(time * 28.0) * 3.5
                                : wave * 2.0;
            lean.Angle = leanDeg;

            double sy = 1.0 + (patrolling ? (trotArc - 0.35) * 0.045 : wave * 0.016) - dip * 0.07;
            double sx = 1.0 - (sy - 1.0) * 0.65;
            squish.ScaleX = sx;
            squish.ScaleY = sy;

            c.PushTransform(body);
            c.PushTransform(squish);
            c.PushTransform(lean);

            double artW = size * frame.PixelWidth / frame.PixelHeight;
            double top = -size;
            c.DrawImage(frame, new Rect(-artW * 0.5, top, artW, size));

            // Glowing holo-tablet pulse while working
            if (work)
            {
                double cy = top + size * 0.66;
                c.DrawEllipse(cyanGlow, null, P(2, cy), 22 + wave * 4.0, 14 + wave * 2.5);
                Flash(c, 2, cy, 5.2 + wave * 1.4, frostWhite);
            }

            // Tiny twinkling holiday star-lights near cat ears in snow mode
            if (snowy)
            {
                for (int k = 0; k < 2; ++k)
                {
                    double sign = k == 0 ? -1 : 1;
                    double ex = artW * 0.29 * sign;
                    double ey = top + size * 0.14;
                    bool lit = ((int)(time * 3.2) + k) % 2 == 0;
                    Brush bulb = k == 0 ? (lightTheme ? roseRich : rosePink) : (lightTheme ? amberRich : amberGold);
                    if (lit) c.DrawEllipse(k == 0 ? roseAura : amberGlow, null, P(ex, ey), 7.5, 7.5);
                    Flash(c, ex, ey, lit ? 4.2 : 2.6, bulb);
                }
            }

            c.Pop();
            c.Pop();
            c.Pop();

            // Mood-specific floating FX above / around Hakimi
            if (work)
            {
                for (int i = 0; i < 7; ++i)
                {
                    double u = (time * 0.46 + i / 7.0) % 1.0;
                    double px = (i % 2 == 0 ? 1 : -1) * (34 + u * 14 + 8 * Math.Sin(i + u * 4.2));
                    Brush col = (i % 3 == 0) ? (lightTheme ? roseRich : rosePink)
                              : (i % 3 == 1) ? (lightTheme ? amberRich : amberGold)
                              : (lightTheme ? cyanRich : starCyan);
                    Flash(c, px, -10 - u * 74, Math.Sin(u * Math.PI) * 4.8, col);
                }
            }
            else if (fond)
            {
                for (int i = 0; i < 3; ++i)
                {
                    double u = (time * 0.52 + i / 3.0) % 1.0;
                    double hx = (i - 1) * 24 + Math.Sin(time * 3 + i) * 5;
                    double hy = -58 - u * 36;
                    c.PushOpacity(Math.Sin(u * Math.PI));
                    if (slot < glints.Length)
                    {
                        var offset = glints[slot];
                        var sc = sizes[slot++];
                        offset.X = hx;
                        offset.Y = hy;
                        sc.ScaleX = sc.ScaleY = 0.85 + u * 0.35;
                        c.PushTransform(offset);
                        c.PushTransform(sc);
                        c.DrawGeometry(lightTheme ? roseRich : rosePink, null, heart);
                        c.Pop();
                        c.Pop();
                    }
                    c.Pop();
                }
            }
            else if (cheer)
            {
                for (int i = 0; i < 6; ++i)
                {
                    double u = (time * 0.68 + i / 6.0) % 1.0;
                    double ang = -Math.PI * 0.15 - (i / 5.0) * Math.PI * 0.7;
                    double rad = 34 + u * 36;
                    Brush col = (i % 2 == 0) ? (lightTheme ? amberRich : amberGold) : (lightTheme ? roseRich : rosePink);
                    Flash(c, Math.Cos(ang) * rad, -46 + Math.Sin(ang) * rad, Math.Sin(u * Math.PI) * 5.2, col);
                }
            }
            else if (hiss)
            {
                // Playful comic spark lines beside ears
                for (int k = 0; k < 2; ++k)
                {
                    double sign = k == 0 ? -1 : 1;
                    double pulse = 0.5 + 0.5 * Math.Sin(time * 16.0 + k * 2.0);
                    c.PushOpacity(0.55 + pulse * 0.45);
                    c.DrawLine(comicRose, P(sign * 34, -72), P(sign * 46, -80));
                    c.DrawLine(comicRose, P(sign * 38, -62), P(sign * 50, -64));
                    c.Pop();
                }
            }
            else if (aba)
            {
                // 3 dizzy orbiting golden & rose stars overhead
                for (int i = 0; i < 3; ++i)
                {
                    double a = time * 2.3 + i * 2.094;
                    Flash(c, Math.Cos(a) * 32, -85 + Math.Sin(a) * 4.5, 4.6,
                        i == 1 ? (lightTheme ? roseRich : rosePink) : (lightTheme ? amberRich : amberGold));
                }
            }
        }
    }
}
