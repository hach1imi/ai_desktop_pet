using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HakimiDesktopPet
{
    public sealed partial class PetWindow
    {
        private sealed partial class HakimiDock
        {
            // Arm once on a real foreground transition; composer reflows update destination smoothly.
            private bool launch, flying, returning, away;
            private Viewbox seat;
            private StarCatBeacon beacon;
            private Window shuttle;
            private IntPtr shuttleHandle;
            private HakimiFlightSprite flightVisual;
            private HakimiFlightPath arc;
            private double began, dx, dy, nextFrame, lastFrame;
            private Point destination, aim, lastAirPos;
            private bool hasLastAirPos;
            private Point lastDockPoint;
            private bool hasLastDockPoint;
            private bool lastSnow, lastLight;

            private void Journey(double now, double dpiX, double dpiY, int stripTop, double wDip, int dockMode, bool snow, bool isLight)
            {
                EnsureBeacon();
                dx = dpiX;
                dy = dpiY;
                lastSnow = snow;
                lastLight = isLight;

                double seatX = returning || launch
                    ? HakimiSky.InitialSeat(wDip, dockMode)
                    : sky.CurrentXDip(wDip, dockMode);
                destination = new Point(
                    anchor.Left + seatX * dx,
                    stripTop + (HakimiSky.Feet - HakimiSky.CenterAboveFeet) * dy);
                lastDockPoint = destination;
                hasLastDockPoint = true;

                if (launch)
                {
                    launch = false;
                    StartOutbound(now, wDip, dockMode, snow, isLight);
                }

                away = true;
                seat.Opacity = 0;
                beacon.Margin = seat.Margin;
                beacon.Visibility = Visibility.Visible;
                beacon.Tick(now, flying ? now - began : 2.0);
            }

            private void EnsureBeacon()
            {
                if (beacon != null) return;
                seat = (Viewbox)pet._slots[0].Children[0];
                beacon = new StarCatBeacon
                {
                    IsHitTestVisible = false,
                    Visibility = Visibility.Collapsed,
                    Height = seat.Height,
                    VerticalAlignment = VerticalAlignment.Top
                };
                pet._slots[0].Children.Add(beacon);
            }

            private void EnsureShuttle()
            {
                if (flightVisual != null) return;
                flightVisual = new HakimiFlightSprite(pet.TryArt);
                shuttle = Overlay(flightVisual, HakimiFlightSprite.WidthDip, HakimiFlightSprite.HeightDip, "Hakimi · 星板飞跃", out shuttleHandle);
                shuttle.Closed += delegate { shuttleHandle = IntPtr.Zero; };
            }

            private void StartOutbound(double now, double wDip, int dockMode, bool snow, bool isLight)
            {
                bool wasReturning = flying && returning;
                Point resumeFrom = lastAirPos;
                if (flying) StopFlightTimer(false);

                EnsureShuttle();
                if (shuttleHandle == IntPtr.Zero) return;

                sky.ResetToSeat(wDip, dockMode);
                destination = new Point(
                    anchor.Left + HakimiSky.InitialSeat(wDip, dockMode) * dx,
                    destination.Y);

                Point from;
                double height;
                bool atHome = DepartureHome(out from, out height);
                if (wasReturning && hasLastAirPos)
                {
                    // Mid-air U-turn back to Antigravity without snapping!
                    from = resumeFrom;
                    height = 96;
                }
                else if (!atHome)
                {
                    from = new Point(destination.X + (dockMode == 2 ? 1 : -1) * Math.Min(0.6 * anchor.Width, 420 * dx), destination.Y - 52 * dy);
                    height = 96;
                }

                ImageSource departImg = atHome && !wasReturning
                    ? pet._hakimiImage.Source
                    : pet.TryArt("hakimi_happy.png");
                flightVisual.Start(departImg, height, true, CurrentHakimiMood(), snow, isLight);
                aim = destination;
                lastFrame = now;
                arc = new HakimiFlightPath(from, destination, dx, dy, SystemParameters.VirtualScreenTop * dy, false);
                flying = true;
                returning = false;
                sky.InFlight = true;
                began = now;
                nextFrame = 0;
                CompositionTarget.Rendering += FlightFrame;
                Advance(now);
            }

            private void StartReturnOrHome()
            {
                if (returning) return;
                if (!away)
                {
                    StopFlightTimer(true);
                    return;
                }

                // If pet window is hidden/minimized/closing or we have no valid departure spot, snap home cleanly.
                Point home;
                double homeHeight;
                if (stopped || !pet._settings.HakimiLeap || !DepartureHome(out home, out homeHeight))
                {
                    ReturnHomeImmediate();
                    return;
                }

                Point from;
                if (flying && hasLastAirPos)
                {
                    from = lastAirPos;
                }
                else if (hasLastDockPoint)
                {
                    from = lastDockPoint;
                }
                else
                {
                    ReturnHomeImmediate();
                    return;
                }

                // If already very close to home, just settle back cleanly.
                if ((home - from).Length < 40 * Math.Max(1.0, dx))
                {
                    ReturnHomeImmediate();
                    return;
                }

                double now = pet._animClock.Elapsed.TotalSeconds;
                if (flying) StopFlightTimer(false);
                EnsureShuttle();
                if (shuttleHandle == IntPtr.Zero)
                {
                    ReturnHomeImmediate();
                    return;
                }

                sky.InFlight = false;
                sky.LandedAt = -100;
                flightVisual.Start(pet._hakimiImage.Source ?? pet.TryArt("hakimi_happy.png"), homeHeight, false, CurrentHakimiMood(), lastSnow, lastLight);
                destination = home;
                aim = home;
                lastFrame = now;
                arc = new HakimiFlightPath(from, home, dx, dy, SystemParameters.VirtualScreenTop * dy, true);
                flying = true;
                returning = true;
                began = now;
                nextFrame = 0;
                CompositionTarget.Rendering += FlightFrame;
                Advance(now);
            }

            private bool DepartureHome(out Point center, out double height)
            {
                center = new Point();
                height = 0;
                if (!pet.IsVisible || pet.WindowState == WindowState.Minimized || !pet._hakimiImage.IsVisible ||
                    pet._hakimiImage.Source == null || PresentationSource.FromVisual(pet._hakimiImage) == null)
                    return false;
                double w = pet._hakimiImage.ActualWidth, h = pet._hakimiImage.ActualHeight;
                if (w < 1 || h < 1) return false;
                double scaleY = dy > 0.1 ? dy : 1.0;
                center = pet._hakimiImage.PointToScreen(new Point(w * 0.5, h * 0.5));
                Point bottom = pet._hakimiImage.PointToScreen(new Point(w * 0.5, h));
                height = Math.Max(64, Math.Min(236, (bottom - center).Length * 2.0 / scaleY));
                return true;
            }

            private void FlightFrame(object sender, EventArgs args)
            {
                if (stopped || !flying) return;
                double now = pet._animClock.Elapsed.TotalSeconds;
                if (now < nextFrame) return;

                if (!returning)
                {
                    if (target != GetForegroundWindow() || IsIconic(target))
                    {
                        launch = true;
                        Conceal();
                        return;
                    }
                }
                else
                {
                    // Update home point dynamically in case user dragged the pet window during return!
                    Point homeNow;
                    double unusedH;
                    if (DepartureHome(out homeNow, out unusedH))
                    {
                        destination = homeNow;
                    }
                    else
                    {
                        ReturnHomeImmediate();
                        return;
                    }
                    if (beacon != null && beacon.Visibility == Visibility.Visible)
                    {
                        beacon.Tick(now, 2.0);
                    }
                }

                Advance(now);
            }

            private void Advance(double now)
            {
                nextFrame = (Math.Floor(now * 60.0) + 1.0) / 60.0;
                double elapsed = now - began;
                if (elapsed >= arc.Duration || shuttleHandle == IntPtr.Zero)
                {
                    if (returning)
                    {
                        ReturnHomeImmediate();
                    }
                    else
                    {
                        StopFlightTimer(true);
                        if (sky != null)
                        {
                            sky.InFlight = false;
                            sky.LandedAt = now;
                            sky.InvalidateVisual();
                        }
                    }
                    return;
                }

                double follow = Math.Min(0.078, Math.Max(0.001, (arc.Duration - elapsed) * 0.27));
                aim += (destination - aim) * (1.0 - Math.Exp(-(now - lastFrame) / follow));
                lastFrame = now;
                Point p = arc.Position(elapsed, aim);
                lastAirPos = p;
                hasLastAirPos = true;

                int x = (int)Math.Round(p.X - HakimiFlightSprite.OriginX * dx);
                int y = (int)Math.Round(p.Y - HakimiFlightSprite.OriginY * dy);
                if (!SetWindowPos(shuttleHandle, new IntPtr(-1), x, y, 0, 0, 0x0011))
                {
                    if (returning) ReturnHomeImmediate();
                    else StopFlightTimer(true);
                    return;
                }

                flightVisual.Tick(now, elapsed, arc.Duration, arc.Right, arc.Pitch(elapsed, aim));
                if (!shuttle.IsVisible && (returning || GetForegroundWindow() == target)) shuttle.Show();
            }

            private void StopFlightTimer(bool hideShuttle)
            {
                if (flying)
                {
                    CompositionTarget.Rendering -= FlightFrame;
                    flying = false;
                }
                returning = false;
                if (sky != null) sky.InFlight = false;
                if (hideShuttle && shuttle != null && shuttle.IsVisible) shuttle.Hide();
            }

            private void ReturnHomeImmediate()
            {
                StopFlightTimer(true);
                hasLastAirPos = false;
                if (!away) return;
                away = false;
                if (seat != null) seat.Opacity = 1;
                if (beacon != null) beacon.Visibility = Visibility.Collapsed;
                if (sky != null) sky.LandedAt = -100;
            }

            private void DisposeJourney()
            {
                ReturnHomeImmediate();
                if (beacon != null) pet._slots[0].Children.Remove(beacon);
                if (shuttleHandle != IntPtr.Zero && shuttle != null) shuttle.Close();
            }
        }
    }

    // Floating Cat-Ear Twin-Star Crest displayed in Hakimi's desktop seat while she is on Antigravity.
    internal sealed class StarCatBeacon : FrameworkElement
    {
        private readonly NeonBoard board = new NeonBoard();
        private readonly MatrixTransform placement = new MatrixTransform();
        private double time, age;

        internal void Tick(double now, double sinceLaunch)
        {
            time = now;
            age = sinceLaunch;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext c)
        {
            double s = Math.Min(ActualWidth / 186.0, ActualHeight / 194.0) * (0.22 + 0.78 * NeonBoard.Step(age, 0.04, 0.36));
            double flash = 1.0 - NeonBoard.Step(age, 0.16, 0.64);
            placement.Matrix = new Matrix(s, 0, 0, s, ActualWidth * 0.5, ActualHeight * 0.48);
            c.PushTransform(placement);
            board.DrawCrest(c, time, flash);
            c.Pop();
        }
    }

    // Smooth parabolic trajectory in physical pixels across single or multiple monitors.
    internal struct HakimiFlightPath
    {
        public readonly double Duration;
        public readonly bool Right;
        private readonly Point start;
        private readonly double lift;

        public HakimiFlightPath(Point from, Point to, double dx, double dy, double screenTop, bool fastReturn)
        {
            start = from;
            Right = to.X >= from.X;
            double scaleX = dx > 0.1 ? dx : 1.0;
            double scaleY = dy > 0.1 ? dy : 1.0;
            double distance = (to - from).Length / scaleX;
            Duration = fastReturn
                ? 0.88 + Math.Min(0.42, distance / 2600.0)
                : 1.32 + Math.Min(0.95, distance / 2200.0);
            double clearance = Math.Max(0, Math.Min(from.Y, to.Y) - screenTop - 190.0 * scaleY);
            double desiredLift = fastReturn
                ? (96.0 + Math.Min(150.0, distance * 0.12)) * scaleY
                : (132.0 + Math.Min(195.0, distance * 0.15)) * scaleY;
            lift = Math.Min(clearance, desiredLift);
        }

        public Point Position(double elapsed, Point end)
        {
            double takeoffDelay = Math.Min(0.14, Duration * 0.10);
            double u = NeonBoard.Unit((elapsed - takeoffDelay) / (Duration - takeoffDelay));
            double t = u * u * (3.0 - 2.0 * u);
            return new Point(
                start.X + (end.X - start.X) * t,
                start.Y + (end.Y - start.Y) * t - 4.0 * lift * u * (1.0 - u));
        }

        public double Pitch(double elapsed, Point end)
        {
            Vector v = Position(elapsed + 0.01, end) - Position(elapsed - 0.01, end);
            return (Right ? 1.0 : -1.0) * 12.0 * Math.Sin(Math.Atan2(v.Y, Math.Abs(v.X)));
        }
    }

    // Small click-through shuttle visual that rides along the flight path.
    internal sealed class HakimiFlightSprite : FrameworkElement
    {
        internal const int WidthDip = 480, HeightDip = 380, OriginX = 240, OriginY = 210;
        private readonly NeonBoard board = new NeonBoard();
        private readonly NeonBoard burstCrest = new NeonBoard();
        private readonly BitmapSource surfArt;
        private readonly HakimiSky arrival;
        private ImageSource seatImage;
        private string arrivalMood = "happy";
        private double time, age, duration, pitch, seatHeight;
        private bool outbound, right, snow, lightTheme;

        private readonly TranslateTransform origin = new TranslateTransform(OriginX, OriginY);
        private readonly ScaleTransform reveal = new ScaleTransform();
        private readonly ScaleTransform burst = new ScaleTransform();
        private readonly Brush portalGlow = MakeGlow("#DC8B7CFF");
        private readonly Brush flashCore = MakeGlow("#F2FFFFFF");

        private static Brush MakeGlow(string hex)
        {
            Color c = (Color)ColorConverter.ConvertFromString(hex);
            var g = new RadialGradientBrush(c, Color.FromArgb(0, c.R, c.G, c.B));
            g.Freeze();
            return g;
        }

        internal HakimiFlightSprite(Func<string, BitmapSource> art)
        {
            surfArt = art("hakimi_antigravity.png") ?? art("hakimi_working.png") ?? art("hakimi_happy.png");
            arrival = new HakimiSky(art);
            IsHitTestVisible = false;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        }

        internal void Start(ImageSource homeImg, double homeHeight, bool isOutbound, string mood, bool snowing, bool isLight)
        {
            seatImage = homeImg;
            seatHeight = homeHeight;
            outbound = isOutbound;
            arrivalMood = mood ?? "happy";
            snow = snowing;
            lightTheme = isLight;
        }

        internal void Tick(double now, double elapsed, double seconds, bool facingRight, double angle)
        {
            time = now;
            age = elapsed;
            duration = seconds;
            right = facingRight;
            pitch = angle;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext c)
        {
            c.PushTransform(origin);
            double remaining = duration - age;
            double up = NeonBoard.Step(age, 0.12, 0.42);
            double down = NeonBoard.Step(remaining, 0.12, 0.40);
            double flight = Math.Min(up, down);

            if (flight > 0)
            {
                c.PushOpacity(flight);
                double scale = 0.30 + 0.70 * flight;
                reveal.ScaleX = reveal.ScaleY = scale;
                c.PushTransform(reveal);
                board.DrawFlight(c, time, age, flight, right, pitch, surfArt);
                c.Pop();
                c.Pop();
            }

            // Starting morph: desktop Hakimi (outbound) OR docked composer Hakimi (return)
            if (up < 1)
            {
                if (outbound && seatImage != null && seatImage.Width > 0 && seatImage.Height > 0)
                {
                    double squat = age < 0.14 ? Math.Sin(age * Math.PI / 0.14) : 0;
                    double size = seatHeight * (1.0 - 0.80 * up);
                    double f = size / Math.Max(seatImage.Width, seatImage.Height);
                    double w = seatImage.Width * f * (1.0 + 0.11 * squat);
                    double h = seatImage.Height * f * (1.0 - 0.18 * squat);
                    c.PushOpacity(1.0 - up);
                    c.DrawImage(seatImage, new Rect(-w * 0.5, -h * 0.5 + 0.09 * size * squat, w, h));
                    c.Pop();
                }
                else if (!outbound)
                {
                    c.PushOpacity(1.0 - up);
                    arrival.Arrival(c, time, arrivalMood, snow, lightTheme);
                    c.Pop();
                }
            }

            // Ending morph: docked composer Hakimi (outbound) OR desktop Hakimi (return)
            if (down < 1)
            {
                if (outbound)
                {
                    c.PushOpacity(1.0 - down);
                    arrival.Arrival(c, time, arrivalMood, snow, lightTheme);
                    c.Pop();
                }
                else if (seatImage != null && seatImage.Width > 0 && seatImage.Height > 0)
                {
                    double size = seatHeight * (0.25 + 0.75 * (1.0 - down));
                    double f = size / Math.Max(seatImage.Width, seatImage.Height);
                    double w = seatImage.Width * f;
                    double h = seatImage.Height * f;
                    c.PushOpacity(1.0 - down);
                    c.DrawImage(seatImage, new Rect(-w * 0.5, -h * 0.5, w, h));
                    c.Pop();
                }
            }

            // Starlight portal flare during takeoff & landing morphs
            if (flight > 0 && flight < 1)
            {
                double flash = Math.Sin(Math.PI * flight);
                c.PushOpacity(flash * 0.92);
                c.DrawEllipse(portalGlow, null, new Point(), 118, 108);
                c.DrawEllipse(flashCore, null, new Point(), 76, 72);
                burst.ScaleX = burst.ScaleY = 0.55 + flash * 0.62;
                c.PushTransform(burst);
                burstCrest.DrawCrest(c, time, flash);
                c.DrawEllipse(flashCore, null, new Point(), 92, 9);
                c.Pop();
                c.Pop();
            }

            c.Pop();
        }
    }
}
