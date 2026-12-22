using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HakimiDesktopPet
{
    public sealed partial class PetWindow
    {
        private sealed partial class NightDock
        {
            // Arm once on a real foreground change. A new UIA rectangle (typing,
            // resizing or attaching a file) is just a new destination, not a takeoff.
            private enum Leg { None, Outbound, Inbound }
            private Leg leg;
            private bool flying { get { return leg!=Leg.None; } }
            private bool returning { get { return leg==Leg.Inbound; } }
            private bool launch, away, seasonalSnow;
            private Point lastPoint;
            private CometRoute route;
            private Viewbox seat;
            private StarCrystal crystal;
            private Window shuttle;
            private IntPtr shuttleHandle;
            private FlightSprite sprite;
            private FlightPath arc;
            private double began, dx, dy, nextFrame;
            private Point destination,aim;
            private double lastFrame;

            private void Journey(double now,double dpiX,double dpiY,int stripTop,bool snow)
            {
                if (crystal==null)
                {
                    seat=(Viewbox)pet._slots[1].Children[0];
                    crystal=new StarCrystal { IsHitTestVisible=false, Visibility=Visibility.Collapsed,
                        Height=seat.Height, VerticalAlignment=VerticalAlignment.Top };
                    pet._slots[1].Children.Add(crystal);
                }
                bool left=pet._settings.NightLeft;
                dx=dpiX; dy=dpiY;
                destination=new Point(anchor.Left+NightSky.Seat(anchor.Width/dx,left)*dx,
                                      stripTop+(NightSky.Feet-NightSky.CenterAboveFeet)*dy);
                seasonalSnow=snow;
                if (launch || returning)
                {
                    launch=false;
                    if (sprite==null)
                    {
                        sprite=new FlightSprite(pet.TryArt);
                        shuttle=Overlay(sprite,FlightSprite.WidthDip,FlightSprite.HeightDip,"Astra · 化龙",out shuttleHandle);
                        shuttle.Closed+=delegate { shuttleHandle=IntPtr.Zero; };
                    }
                    if (shuttleHandle!=IntPtr.Zero)
                    {
                        bool redirect=returning && now-began<route.Hit;
                        if (returning) FinishFlight(false);
                        Point from=lastPoint;
                        double height=92;
                        bool atHome=!redirect && Departure(out from,out height);
                        if (!redirect && !atHome)
                        {
                            // In single-pet mode there may be no Astra slot.
                            from=new Point(destination.X+(left?1:-1)*Math.Min(.6*anchor.Width,420*dx),destination.Y-48*dy);
                            height=92;
                        }
                        sprite.Start(atHome ? pet._dragon.Source : pet.TryArt("astra_happy.png"),height,left,snow,redirect,pet._settings.DragonStyle);
                        // Do not charge the very first PNG decode or vector warm-up
                        // to the take-off animation.
                        now=pet._animClock.Elapsed.TotalSeconds;
                        aim=destination;
                        lastFrame=now;
                        arc=new FlightPath(from,destination,dx,dy,SystemParameters.VirtualScreenTop*dy);
                        leg=Leg.Outbound;
                        sky.InFlight=true;
                        began=redirect ? now-.16 : now;
                        nextFrame=0;
                        CompositionTarget.Rendering+=FlightFrame;
                        Advance(now);
                    }
                }
                away=true;
                // Hide the complete actor (including pose crossfades and Santa hat).
                // Keep its layout and hit target, nameplate and quota panel intact.
                seat.Opacity=0;
                crystal.Margin=seat.Margin;
                crystal.Visibility=Visibility.Visible;
                crystal.Tick(now,flying ? now-began : 2);
            }

            private bool Departure(out Point center,out double height)
            {
                center=new Point(); height=0;
                if (!pet.IsVisible || pet.WindowState==WindowState.Minimized || !pet._dragon.IsVisible ||
                    pet._dragon.Source==null || PresentationSource.FromVisual(pet._dragon)==null) return false;
                double w=pet._dragon.ActualWidth,h=pet._dragon.ActualHeight;
                if (w<1 || h<1) return false;
                center=pet._dragon.PointToScreen(new Point(w*.5,h*.5));
                Point bottom=pet._dragon.PointToScreen(new Point(w*.5,h));
                height=Math.Max(60,Math.Min(242,(bottom-center).Length*2/dy));
                return true;
            }

            private bool HomePoint(double now,out Point home)
            {
                home=new Point();
                if (stopped || shuttleHandle==IntPtr.Zero || !pet.IsVisible ||
                    pet.WindowState==WindowState.Minimized || !crystal.IsVisible ||
                    crystal.ActualWidth<1 || PresentationSource.FromVisual(crystal)==null) return false;
                home=crystal.PointToScreen(crystal.Heart(now));
                return true;
            }

            private void Recall()
            {
                if (!away || returning) return;
                double now=pet._animClock.Elapsed.TotalSeconds;
                Point home;
                Point start=flying ? lastPoint : destination;
                if (!HomePoint(now,out home) || (flying && now-began<.2) || (home-start).Length<32*dx)
                {
                    ReturnHome();
                    return;
                }

                // Keep the current airborne pose for the first flash if interrupted.
                sprite.Recall(flying,sky.DockPose,pet._settings.NightLeft,seasonalSnow);
                route=new CometRoute(start,home,dx,dy,SystemParameters.VirtualScreenTop*dy);
                if (!flying) CompositionTarget.Rendering+=FlightFrame;
                leg=Leg.Inbound;
                sky.InFlight=false;
                began=now;
                nextFrame=0;
                AdvanceRecall(now);
            }

            private bool MoveShuttle(Point point)
            {
                lastPoint=point;
                int x=(int)Math.Round(point.X-FlightSprite.OriginX*dx);
                int y=(int)Math.Round(point.Y-FlightSprite.OriginY*dy);
                return SetWindowPos(shuttleHandle,new IntPtr(-1),x,y,0,0,0x0011); // NOACTIVATE | NOSIZE
            }

            private void AdvanceRecall(double now)
            {
                double elapsed=now-began;
                Point home;
                if (elapsed>=route.Duration || !HomePoint(now,out home) ||
                    !MoveShuttle(route.Position(elapsed,home)))
                {
                    ReturnHome();
                    return;
                }
                // The real desktop actor can change pose or be dragged during the
                // return. Reveal that actor, not a snapshot taken at takeoff.
                double impact=elapsed-route.Hit;
                seat.Opacity=CometRoute.Reveal(impact);
                crystal.Receive(now,impact);
                sprite.TickHome(now,elapsed,route,home);
                if (!shuttle.IsVisible) shuttle.Show();
            }

            private void FlightFrame(object sender,EventArgs args)
            {
                if (stopped || !flying) return;
                // Throttle on WPF's presentation clock. Dispatcher jitter must not
                // drop a frame merely because its callback ran a little early.
                double now=pet._animClock.Elapsed.TotalSeconds;
                var render=args as RenderingEventArgs;
                double stamp=render==null ? now : render.RenderingTime.TotalSeconds;
                if (stamp+.001<nextFrame) return;
                if (nextFrame==0 || stamp-nextFrame>=1.0/60) nextFrame=stamp;
                nextFrame+=1.0/60;
                if (returning) { AdvanceRecall(now); return; }
                if (target!=GetForegroundWindow() || IsIconic(target))
                {
                    launch=true;
                    Conceal(true);
                    return;
                }
                Advance(now);
            }

            private void Advance(double now)
            {
                double elapsed=now-began;
                if (elapsed>=arc.Duration || shuttleHandle==IntPtr.Zero)
                {
                    FinishFlight();
                    sky.LandedAt=now;
                    sky.InvalidateVisual();
                    return;
                }
                // Reflowing text can move the composer between two UIA samples.
                // Steer towards the new point, with exact alignment on the last frame.
                double follow=Math.Min(.078,Math.Max(.001,(arc.Duration-elapsed)*.27));
                aim+=(destination-aim)*(1-Math.Exp(-(now-lastFrame)/follow));
                lastFrame=now;
                Point p=arc.Position(elapsed,aim);
                if (!MoveShuttle(p))
                { FinishFlight(); return; }
                sprite.Tick(now,elapsed,arc.Duration,arc.Right,arc.Pitch(elapsed,aim));
                if (!shuttle.IsVisible && GetForegroundWindow()==target) shuttle.Show();
            }

            private void FinishFlight(bool hide=true)
            {
                if (!flying) return;
                CompositionTarget.Rendering-=FlightFrame;
                leg=Leg.None;
                sky.InFlight=false;
                if (hide && shuttle.IsVisible) shuttle.Hide();
            }

            private void ReturnHome()
            {
                FinishFlight();
                if (!away) return;
                away=false;
                seat.Opacity=1;
                crystal.Opacity=1;
                crystal.Visibility=Visibility.Collapsed;
                sky.LandedAt=-100;
            }

            private void DisposeJourney()
            {
                ReturnHome();
                if (crystal!=null) pet._slots[1].Children.Remove(crystal);
                if (shuttleHandle!=IntPtr.Zero) shuttle.Close();
            }
        }
    }

    internal sealed class StarCrystal : FrameworkElement
    {
        private readonly PearlDragon actor=new PearlDragon();
        private readonly MatrixTransform placement=new MatrixTransform();
        private double time,age,receiving;
        private double Scale { get { return Math.Min(ActualWidth/186,ActualHeight/194); } }
        internal void Tick(double now,double sinceLaunch)
        {
            time=now; age=sinceLaunch; receiving=0; Opacity=1; InvalidateVisual();
        }
        internal Point Heart(double now)
        {
            return new Point(ActualWidth*.5,ActualHeight*.48+Scale*4*Math.Sin(now*2.6));
        }
        internal void Receive(double now,double impact)
        {
            time=now; age=2;
            receiving=PearlDragon.Step(impact,-.22,.01);
            Opacity=1-PearlDragon.Step(impact,.02,.23);
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext c)
        {
            double s=Scale*(.2+.8*PearlDragon.Step(age,.04,.36))*(1+.18*receiving)*(.3+.7*Opacity);
            double flash=Math.Max(receiving,1-PearlDragon.Step(age,.16,.64));
            placement.Matrix=new Matrix(s,0,0,s,ActualWidth*.5,ActualHeight*.48);
            c.PushTransform(placement);
            actor.Gem(c,time,flash);
            c.Pop();
        }
    }

    // The comet hits the crystal before the end of the animation. The last
    // third of a second belongs to the ring of sparks and the live character.
    internal struct CometRoute
    {
        internal readonly double Hit;
        internal double Duration { get { return Hit+.34; } }
        private readonly Point start;
        private readonly double lift,dx,dy;

        internal CometRoute(Point from,Point to,double scaleX,double scaleY,double top)
        {
            start=from; dx=scaleX; dy=scaleY;
            double distance=(to-from).Length/dx;
            Hit=.78+Math.Min(.55,distance/2800);
            lift=Math.Min(Math.Max(0,Math.Min(from.Y,to.Y)-top-58*dy),(94+Math.Min(168,distance*.16))*dy);
        }

        internal static double Reveal(double impact) { return PearlDragon.Step(impact,.04,.26); }
        internal Point Position(double elapsed,Point home)
        {
            double u=PearlDragon.Unit((elapsed-.14)/(Hit-.14));
            double h=u*u*(2.45-1.45*u);
            return new Point(start.X+(home.X-start.X)*h,start.Y+(home.Y-start.Y)*h-4*lift*u*(1-u));
        }

        internal Vector Offset(double elapsed,double lookback,Point home)
        {
            Vector d=Position(elapsed-lookback,home)-Position(elapsed,home);
            return new Vector(d.X/dx,d.Y/dy);
        }
    }

    // Interpolate in physical screen pixels, including negative desktop coordinates.
    // Keep a short take-off on the spot, then a raised arc with a soft approach.
    internal struct FlightPath
    {
        public readonly double Duration;
        public readonly bool Right;
        private readonly Point start;
        private readonly double lift;
        public FlightPath(Point from,Point to,double dx,double dy,double screenTop)
        {
            start=from;
            Right=to.X>=from.X;
            double distance=(to-from).Length/dx;
            Duration=1.65+Math.Min(1.22,distance/2050);
            double clearance=Math.Max(0,Math.Min(from.Y,to.Y)-screenTop-300*dy);
            lift=Math.Min(clearance,(142+Math.Min(210,distance*.16))*dy);
        }
        public Point Position(double elapsed,Point end)
        {
            double u=PearlDragon.Unit((elapsed-.16)/(Duration-.16));
            double t=u*u*(3-2*u);
            // Ease the lift too: the landing strip is stationary at hand-off.
            return new Point(start.X+(end.X-start.X)*t,start.Y+(end.Y-start.Y)*t-4*lift*t*(1-t));
        }
        public double Pitch(double elapsed,Point end)
        {
            Vector v=Position(elapsed+.01,end)-Position(elapsed-.01,end);
            return (Right?1:-1)*11*Math.Sin(Math.Atan2(v.Y,Math.Abs(v.X)));
        }
    }
    // Only a small, non-activating window follows the path. Never allocate a
    // transparent texture spanning both monitors.
    internal sealed class FlightSprite : FrameworkElement
    {
        internal const int WidthDip=820, HeightDip=660, OriginX=410, OriginY=370;
        private readonly PearlDragon actor=new PearlDragon();
        private readonly PearlDragon crystal=new PearlDragon();
        private readonly NightSky arrival;
        private ImageSource girl;
        private double time,age,duration,pitch,initialSize;
        private bool right,left,snow;
        private readonly TranslateTransform origin=new TranslateTransform(OriginX,OriginY);
        private readonly ScaleTransform reveal=new ScaleTransform();
        private readonly RotateTransform turn=new RotateTransform();
        private readonly ScaleTransform burst=new ScaleTransform();
        private readonly Brush mist=new RadialGradientBrush(Color.FromArgb(232,127,251,236),Color.FromArgb(0,119,147,255));
        private readonly Brush light=new RadialGradientBrush(Colors.White,Color.FromArgb(0,196,251,255));
        private readonly Brush violetAura=MakeAura();
        private readonly Pen tide=new Pen(new SolidColorBrush(Color.FromRgb(125,248,240)),1.2);
        private readonly Pen dusk=new Pen(new SolidColorBrush(Color.FromRgb(192,163,255)),.8);
        private readonly Pen gold=new Pen(new SolidColorBrush(Color.FromRgb(255,232,167)),1.2);
        private static readonly Pen boltGlow=MakeBoltPen(Color.FromArgb(128,176,112,255),5.2);
        private static readonly Pen boltArc=MakeBoltPen(Color.FromArgb(228,194,142,255),2.1);
        private static readonly Pen boltCore=MakeBoltPen(Color.FromArgb(245,250,242,255),1.0);
        private static readonly Pen starTrailMint=MakeBoltPen(Color.FromArgb(82,126,250,234),1.4);
        private static readonly Pen starTrailLilac=MakeBoltPen(Color.FromArgb(70,196,168,255),1.1);
        private static readonly Brush mintCoreGlow=MakeRadial(Color.FromArgb(185,112,255,236),Color.FromArgb(0,112,255,236));
        private static readonly Brush eyeFlashGlow=MakeRadial(Color.FromArgb(225,214,158,255),Color.FromArgb(0,174,108,255));
        private static readonly Brush starSoftAura=MakeRadial(Color.FromArgb(92,158,218,255),Color.FromArgb(0,156,128,255));
        private readonly BitmapSource[] starDragonCycle;
        private readonly BitmapSource starRoar, starSoft, starBlinkEye;
        private readonly BitmapSource[] dragonMangaFrames;
        private readonly BitmapSource[] dragonPaintFrames;
        private bool useStar;
        private BitmapSource[] legacyFrames;
        private readonly MatrixTransform dragonXform=new MatrixTransform();
        // Shared 768 x 620 artboard. Keep coordinates in source pixels even when
        // the cached bitmaps are decoded at a smaller size by TryArt.
        private static Point StarPoint(double x,double y)
        {
            return new Point((x-384)*396/768,(y-310)*320/620);
        }
        // F1..F5, roar, soft. Each tail star and wing tip follows its own cel.
        private static readonly Point[] starTailPts={
            StarPoint(169,443), StarPoint(159,366), StarPoint(136,367),
            StarPoint(139,300), StarPoint(182,159), StarPoint(156,393), StarPoint(159,367)
        };
        private static readonly Point[] starWingPts={
            StarPoint(159,49), StarPoint(92,112), StarPoint(105,261),
            StarPoint(128,453), StarPoint(84,436), StarPoint(89,139), StarPoint(133,229)
        };
        private static readonly int[] starCycleIdx={ 0, 1, 2, 3, 4, 3, 2, 1 };
        private static Brush MakeRadial(Color inner,Color outer)
        {
            var b=new RadialGradientBrush(inner,outer);
            b.Freeze();
            return b;
        }
        private static Brush MakeAura()
        {
            return MakeRadial(Color.FromArgb(120,174,118,255),Color.FromArgb(0,126,96,245));
        }
        private static Pen MakeBoltPen(Color c,double width)
        {
            var b=new SolidColorBrush(c); b.Freeze();
            var p=new Pen(b,width){ StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round, LineJoin=PenLineJoin.Round };
            p.Freeze();
            return p;
        }
        private static BitmapSource FrozenArt(Func<string,BitmapSource> art,string name)
        {
            var img=art(name);
            if (img!=null && !img.IsFrozen)
            {
                if (!img.CanFreeze) return null;
                img.Freeze();
            }
            return img;
        }
        private static BitmapSource[] LoadFrames(Func<string,BitmapSource> art,string prefix)
        {
            var f1=FrozenArt(art,prefix+"_f1.png");
            var f2=FrozenArt(art,prefix+"_f2.png");
            var f3=FrozenArt(art,prefix+"_f3.png");
            return (f1!=null && f2!=null && f3!=null) ? new BitmapSource[] { f1, f2, f3, f2 } : null;
        }
        private static BitmapSource[] LoadStarCycle(Func<string,BitmapSource> art)
        {
            var f1=FrozenArt(art,"astra_star_f1.png");
            var f2=FrozenArt(art,"astra_star_f2.png");
            var f3=FrozenArt(art,"astra_star_f3.png");
            var f4=FrozenArt(art,"astra_star_f4.png");
            var f5=FrozenArt(art,"astra_star_f5.png");
            if (f1==null || f2==null || f3==null || f4==null || f5==null) return null;
            return new BitmapSource[] { f1, f2, f3, f4, f5 };
        }
        internal FlightSprite(Func<string,BitmapSource> art)
        {
            arrival=new NightSky(art);
            starDragonCycle=LoadStarCycle(art);
            starRoar=FrozenArt(art,"astra_star_roar.png");
            starSoft=FrozenArt(art,"astra_star_soft.png");
            starBlinkEye=FrozenArt(art,"astra_star_blink_eye.png");
            dragonPaintFrames=LoadFrames(art,"astra_dragon_paint");
            dragonMangaFrames=LoadFrames(art,"astra_dragon");
            for(int i=0;i<glints.Length;i++) glints[i]=new MatrixTransform();
            IsHitTestVisible=false;
            RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
        }
        internal void Start(ImageSource source,double height,bool onLeft,bool snowing,bool fromComet=false,int style=0)
        {
            useStar=style==0 && starDragonCycle!=null && starRoar!=null && starSoft!=null && starBlinkEye!=null;
            legacyFrames=style==1 ? dragonPaintFrames : style==2 ? dragonMangaFrames : null;
            // Missing cels must not silently switch to another painted style.
            if (!useStar && legacyFrames==null) StarDragonArt.WarmUp();
            inbound=false;
            redirect=fromComet;
            girl=source;
            initialSize=height;
            left=onLeft;
            snow=snowing;
        }
        internal void Tick(double now,double elapsed,double seconds,bool facingRight,double angle)
        {
            time=now; age=elapsed; duration=seconds; right=facingRight; pitch=angle;
            InvalidateVisual();
        }

        // Reuse the travelling window and transform pool in either direction.
        private bool inbound, interrupted, redirect;
        private int dockState;
        private CometRoute route;
        private Point home;
        private double recallAge, recallTime;
        private readonly ScaleTransform gather=new ScaleTransform();
        private readonly ScaleTransform coreSize=new ScaleTransform();
        private readonly RotateTransform coreSpin=new RotateTransform();
        private readonly Pen ray=new Pen(new SolidColorBrush(Color.FromRgb(226,255,255)),1.8);
        private static readonly Geometry star=Geometry.Parse("M0,-25 Q3,-6 7,-5 L21,0 7,4 Q3,7 0,25 Q-3,7 -7,4 L-21,0 -7,-5 Q-3,-6 0,-25Z");
        private static readonly Geometry facet=Geometry.Parse("M0,-21 L0,0 -17,0 -4,-4Z M17,0 L0,0 0,21 4,4Z");
        private static readonly Brush aqua=new SolidColorBrush(Color.FromRgb(100,246,222));
        private readonly MatrixTransform[] glints=new MatrixTransform[20];
        private int glintCount;
        private static readonly Pen[] tailPens=TailPens();
        private static Pen[] TailPens()
        {
            var pens=new Pen[30];
            for(int i=0;i<pens.Length;i++)
            {
                double p=1-i/(double)pens.Length;
                var b=new SolidColorBrush(Color.FromArgb((byte)(180*p),(byte)(185-84*p),(byte)(141+104*p),252));
                pens[i]=new Pen(b,1+10*p*p){ StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round };
                pens[i].Freeze();
            }
            return pens;
        }

        internal void Recall(bool inAir,int pose,bool onLeft,bool snowing)
        {
            interrupted=inAir; dockState=pose;
            left=onLeft; snow=snowing;
        }
        internal void TickHome(double now,double elapsed,CometRoute path,Point end)
        {
            inbound=true;
            recallTime=now; recallAge=elapsed; route=path; home=end;
            InvalidateVisual();
        }

        private void DrawHome(DrawingContext c)
        {
            glintCount=0;
            double p=PearlDragon.Step(recallAge,0,.22);
            double impact=recallAge-route.Hit;
            if (p<1)
            {
                c.PushOpacity(1-p);
                gather.ScaleX=1-.91*p;
                gather.ScaleY=1-.72*p;
                c.PushTransform(gather);
                if (interrupted) Outbound(c);
                else arrival.Arrival(c,recallTime,left,snow,dockState);
                c.Pop(); c.Pop();
            }
            if (recallAge>.14 && impact<.16) Tail(c,impact);
            if (impact<.08)
            {
                double flare=Math.Sin(Math.PI*p);
                double alpha=PearlDragon.Step(p,0,.75)*(1-PearlDragon.Step(impact,-.035,.08));
                c.PushOpacity(alpha);
                c.DrawEllipse(light,null,new Point(),77*flare,53*flare);
                Core(c,(1+.55*flare)*(.55+.45*alpha),recallTime);
                c.Pop();
            }
            if (impact>-.06) Impact(c,impact);
        }

        private void Core(DrawingContext c,double size,double now)
        {
            coreSize.ScaleX=coreSize.ScaleY=size;
            coreSpin.Angle=(now*195)%360;
            c.PushTransform(coreSize);
            c.DrawEllipse(mist,null,new Point(),47,47);
            c.DrawEllipse(light,null,new Point(),46,5);
            c.PushTransform(coreSpin);
            c.DrawEllipse(null,gold,new Point(),15,15);
            c.DrawGeometry(Brushes.White,gold,star);
            c.DrawGeometry(aqua,null,facet);
            c.DrawEllipse(Brushes.White,null,new Point(),4,4);
            c.Pop(); c.Pop();
        }

        private void Tail(DrawingContext c,double impact)
        {
            // Sample the actual curved trajectory in DIP units. On long dual-screen
            // journeys shorten the time interval, never the size of the window.
            double span=Math.Min(.26,recallAge-.14);
            for(int k=0;k<5;k++)
            {
                double d=route.Offset(recallAge,span,home).Length;
                if (d<=132) break;
                span*=125/d;
            }
            Vector last=new Vector();
            Point top=new Point(),bottom=new Point();
            c.PushOpacity(1-PearlDragon.Step(impact,0,.16));
            for(int i=0;i<tailPens.Length;i++)
            {
                double f=(i+1.0)/tailPens.Length;
                Vector v=route.Offset(recallAge,span*f,home);
                double d=v.Length;
                if (d>133) break;
                if (d<.2) continue;
                Vector normal=new Vector(-v.Y/d,v.X/d);
                double width=Math.Min(d*.22,6+10*f);
                double a=width*Math.Sin(f*5+recallAge*9);
                double b=width*Math.Cos(f*6+recallAge*8);
                Point q=new Point(v.X,v.Y);
                if (i%2==0)
                {
                    c.PushOpacity(.29*(1-f));
                    c.DrawEllipse(mist,null,q,19-10*f,19-10*f);
                    c.Pop();
                }
                c.DrawLine(tailPens[i],new Point(last.X,last.Y),q);
                c.PushOpacity(1-f*f);
                c.DrawLine(tide,top,q+normal*a);
                c.DrawLine(dusk,bottom,q-normal*b);
                top=q+normal*a; bottom=q-normal*b;
                if (i%6==3) Twinkle(c,q+normal*(a*1.9),5+2*Math.Sin(i+recallAge*19),gold);
                c.Pop();
                last=v;
            }
            c.Pop();
        }

        private void Twinkle(DrawingContext c,Point p,double r,Pen pen)
        {
            if (glintCount>=glints.Length) return;
            var transform=glints[glintCount++];
            transform.Matrix=new Matrix(r/25,0,0,r/25,p.X,p.Y);
            c.PushTransform(transform);
            c.DrawGeometry(pen.Brush,null,star);
            c.Pop();
        }

        private void Impact(DrawingContext c,double impact)
        {
            double u=PearlDragon.Unit((impact+.06)/.4);
            double bloom=1-(1-u)*(1-u);
            c.PushOpacity(Math.Sin(Math.PI*Math.Sqrt(u)));
            c.DrawEllipse(mist,null,new Point(),91,86);
            c.DrawEllipse(light,null,new Point(),93,7);
            double radius=13+64*bloom;
            c.DrawEllipse(null,tide,new Point(),radius,radius);
            c.DrawEllipse(null,gold,new Point(),radius*.80,radius*.80);
            for(int i=0;i<14;i++)
            {
                double angle=i*Math.PI/7+.4*bloom, r=radius*(1+.27*(i%3));
                Twinkle(c,new Point(Math.Cos(angle)*r,Math.Sin(angle)*r),4+i%6,i%3==0?gold:i%3==1?ray:tide);
            }
            c.Pop();
        }

        protected override void OnRender(DrawingContext c)
        {
            c.PushTransform(origin);
            if (inbound) DrawHome(c);
            else Outbound(c);
            c.Pop();
        }

        private void Outbound(DrawingContext c)
        {
            double remaining=duration-age;
            double up=PearlDragon.Step(age,.18,.48);
            double down=PearlDragon.Step(remaining,.16,.48);
            double flight=Math.Min(up,down);
            if (flight>0)
            {
                c.PushOpacity(flight);
                double scale=.28+1.24*flight;
                reveal.ScaleX=reveal.ScaleY=scale;
                c.PushTransform(reveal);
                if (useStar)
                {
                    c.DrawEllipse(starSoftAura,null,new Point(0,-14),150,82);
                    DrawStarDragon(c,age,duration,flight,right,pitch);
                }
                else
                {
                    c.DrawEllipse(legacyFrames!=null && legacyFrames==dragonMangaFrames ? violetAura : mist,null,new Point(0,-20),168,94);
                    Starlight(c);
                    if (legacyFrames!=null) DrawDragonSprite(c,legacyFrames,age,flight,right,pitch);
                    else actor.Soar(c,age,flight,right,pitch);
                }
                c.Pop(); c.Pop();
            }
            if (up<1 && redirect)
            {
                c.PushOpacity(1-up);
                Core(c,1,time);
                c.Pop();
            }
            else if (up<1 && girl!=null && girl.Width>0 && girl.Height>0)
            {
                double squat=age<.16?Math.Sin(age*Math.PI/.16):0;
                double size=initialSize*(1-.86*up);
                double f=size/Math.Max(girl.Width,girl.Height);
                double w=girl.Width*f*(1+.10*squat),h=girl.Height*f*(1-.19*squat);
                c.PushOpacity(1-up);
                c.DrawImage(girl,new Rect(-w/2,-h/2+.095*size*squat,w,h));
                c.Pop();
            }
            if (down<1)
            {
                c.PushOpacity(1-down);
                arrival.Arrival(c,time,left,snow);
                c.Pop();
            }
            if (flight>0 && flight<1)
            {
                double flash=Math.Sin(Math.PI*flight);
                c.PushOpacity(flash);
                c.DrawEllipse(mist,null,new Point(),132,122);
                c.DrawEllipse(light,null,new Point(),85,82);
                burst.ScaleX=burst.ScaleY=.6+flash*.68;
                c.PushTransform(burst);
                crystal.Gem(c,time,flash);
                c.DrawEllipse(light,null,new Point(),94,9);
                c.Pop(); c.Pop();
            }
        }

        // Keep the 18 glints but avoid pushing a compositing layer per line.
        private const int FadeSteps=64;
        private static readonly Pen[] starlightPens=StarlightPens();
        private static Pen[] StarlightPens()
        {
            var pens=new Pen[FadeSteps*3];
            Color[] colors={ Color.FromRgb(125,248,240), Color.FromRgb(192,163,255), Color.FromRgb(255,232,167) };
            for(int j=0;j<colors.Length;j++)
            for(int i=0;i<FadeSteps;i++)
            {
                var color=colors[j];
                color.A=(byte)Math.Round(255.0*i/(FadeSteps-1));
                var p=new Pen(new SolidColorBrush(color),j==1 ? .8 : 1.2);
                p.Freeze();
                pens[j*FadeSteps+i]=p;
            }
            return pens;
        }

        private void Starlight(DrawingContext c)
        {
            turn.Angle=pitch;
            c.PushTransform(turn);
            for(int k=0;k<18;k++)
            {
                double u=(age*1.85+k*.618034)%1;
                double y=(Math.Sin(4.6*k)*38+6*Math.Sin(8*u+k))*(1+.5*u);
                double x=(right?-1:1)*(32+182*u);
                double r=(right?-1:1)*(8+k%6*3);
                int opacity=(int)Math.Round((FadeSteps-1)*Math.Sin(u*Math.PI));
                var pen=starlightPens[(k%3)*FadeSteps+opacity];
                c.DrawLine(pen,new Point(x,y),new Point(x+r,y+1));
                if (k%4==0) c.DrawLine(pen,new Point(x,y-3),new Point(x,y+3));
            }
            c.Pop();
        }

        private static double BoltHash(int seed)
        {
            unchecked
            {
                int h=seed*73856093 ^ (seed>>3)*19349663;
                h=(h^(h>>13))*1274126177;
                return ((h & 0x7fffffff)/(double)0x7fffffff)*2.0-1.0;
            }
        }

        private static void DrawBolt(DrawingContext c,Point a,Point b,int seed,double jag)
        {
            Vector d=b-a;
            double len=d.Length;
            if (len<4) return;
            Vector n=new Vector(-d.Y/len,d.X/len);
            Point p0=a;
            const int segs=4;
            for(int s=1;s<=segs;s++)
            {
                double f=s/(double)segs;
                double off=s==segs ? 0 : BoltHash(seed*17+s)*jag;
                Point p1=new Point(a.X+d.X*f+n.X*off, a.Y+d.Y*f+n.Y*off);
                c.DrawLine(boltGlow,p0,p1);
                c.DrawLine(boltArc,p0,p1);
                c.DrawLine(boltCore,p0,p1);
                p0=p1;
            }
        }

        private void DrawDragonSprite(DrawingContext c,BitmapSource[] frames,double t,double spread,bool facingRight,double angle)
        {
            double beat=(t*2.35)%1.0;
            int fi=((int)(beat*4.0)) & 3;
            double wave=Math.Sin(beat*6.283185307);
            double cosW=Math.Cos(beat*6.283185307);
            double bobY=-8.5*wave;
            double bodyPitch=angle+3.2*cosW;
            double thrust=1.0+0.032*wave;
            Matrix m=Matrix.Identity;
            m.Scale((facingRight?1.0:-1.0)*thrust,thrust);
            m.Rotate(bodyPitch);
            m.Translate(0,-18+bobY);
            dragonXform.Matrix=m;
            c.PushTransform(dragonXform);
            c.DrawImage(frames[fi],new Rect(-198,-160,396,320));
            // Crackling anime violet lightning arcs around wings, horns and tail
            int tick=(int)(t*13.5);
            double wingY=fi==0 ? -108 : fi==2 ? 86 : -44;
            c.PushOpacity(.55+.45*spread);
            DrawBolt(c,new Point(-118,wingY),new Point(-26,wingY+36),tick+11,14);
            DrawBolt(c,new Point(58,wingY*.7-14),new Point(134,-28),tick+37,11);
            DrawBolt(c,new Point(-156,28),new Point(-78,52),tick+73,10);
            if ((tick & 1)==0)
                DrawBolt(c,new Point(108,-62),new Point(162,-22),tick+101,8);
            c.Pop();
            // Twinkling four-point manga star sparkles around the dragon
            glintCount=0;
            for(int k=0;k<6;k++)
            {
                double p=(t*1.6+k*.1667)%1.0;
                double sx=-145+k*56+18*Math.Sin(t*3.2+k*2.1);
                double sy=-92+(k%3)*74+14*Math.Cos(t*2.7+k*1.7);
                double r=(4.5+(k%3)*2.2)*Math.Sin(Math.PI*p);
                if (r>1.2) Twinkle(c,new Point(sx,sy),r,k%3==0 ? dusk : k%3==1 ? ray : gold);
            }
            c.Pop();
        }

        // Reserve time outside both transformation flashes, even on a 1.65s hop.
        // Fit whole beats between them: every cruise starts at F1 and ends at F2.
        private struct StarPhase
        {
            internal readonly double Start,End,Period;
            internal StarPhase(double seconds)
            {
                double u=PearlDragon.Unit((seconds-1.65)/1.22);
                Start=.60+.08*u;
                End=seconds-(.57+.08*u);
                double span=Math.Max(.32,End-Start);
                Period=span/Math.Max(1,Math.Round(span*2.1));
            }
            internal int Cel(double t)
            {
                if (t<Start) return 5;
                if (t>=End) return 6;
                return starCycleIdx[(int)((t-Start)*8/Period)&7];
            }
            internal bool Blink(double t)
            {
                // A single 100ms blink while the wings sweep down.
                return Math.Abs(t-(Start+.53*(End-Start)))<.05;
            }
        }

        private void DrawStarDragon(DrawingContext c,double t,double total,double spread,bool facingRight,double angle)
        {
            var phase=new StarPhase(total);
            int index=phase.Cel(t);
            double direction=facingRight ? 1 : -1;
            double settle=PearlDragon.Step(t,phase.End,total-.22);
            double charge=0,bobY,bodyPitch,thrust;
            BitmapSource frame;
            Matrix m=Matrix.Identity;
            if (index==5)
            {
                frame=starRoar;
                // The roar sheet places the shoulders and tail 27 source pixels lower.
                m.Translate(1.4,-14);
                charge=Math.Sin(Math.PI*PearlDragon.Step(t,.32,phase.Start));
                bobY=-5*charge;
                bodyPitch=angle-direction*3.5*charge;
                thrust=1+.03*charge;
            }
            else if (index==6)
            {
                frame=starSoft;
                bobY=3*settle;
                bodyPitch=angle*(1-.65*settle)+direction*1.5*settle;
                thrust=1-.025*settle;
            }
            else
            {
                frame=starDragonCycle[index];
                double wave=Math.Sin((t-phase.Start)*2*Math.PI/phase.Period);
                bobY=-4.5*wave;
                bodyPitch=angle+direction*1.5*wave;
                thrust=1+.012*wave;
            }

            m.Scale(direction*thrust,thrust);
            m.Rotate(bodyPitch);
            m.Translate(0,-16+bobY);
            dragonXform.Matrix=m;
            c.PushTransform(dragonXform);
            Point tail=starTailPts[index],wing=starWingPts[index];
            double gather=PearlDragon.Step(t,phase.End,total-.31);
            double trail=spread*(1-gather);
            // Paint behind the dragon. Shorten the trails as the dust returns
            // to the visible tail star, before the arrival flare reaches its peak.
            if (trail>.01)
            {
                Point p=tail,q=wing;
                for(int s=1;s<=4;s++)
                {
                    double u=s*.25*trail;
                    Point next=new Point(tail.X-u*78,tail.Y+Math.Sin(t*7.5-s*1.1)*6*u);
                    Point tip=new Point(wing.X-u*54,wing.Y+Math.Cos(t*6.5-s*1.2)*4*u);
                    c.DrawLine(starTrailMint,p,next);
                    c.DrawLine(starTrailLilac,q,tip);
                    p=next; q=tip;
                }
                glintCount=0;
                for(int k=0;k<8;k++)
                {
                    double u=(t*2.6+k*.125)%1;
                    // Keep a particle at its emission cel instead of teleporting
                    // an entire cloud whenever the tail or wing changes direction.
                    int born=phase.Cel(t-u/2.6);
                    Point emit=(k%2==0 ? starTailPts : starWingPts)[born];
                    double x=emit.X-5-68*u;
                    double y=emit.Y+Math.Sin(k*2.7+u*5)*13;
                    double r=(3.4+k%3*1.6)*Math.Sin(Math.PI*u)*(1-gather);
                    if (r>1)
                        Twinkle(c,new Point(x+(tail.X-x)*gather,y+(tail.Y-y)*gather),
                            r,k%3==0 ? tide : k%3==1 ? dusk : gold);
                }
            }

            Rect canvas=new Rect(-198,-160,396,320);
            c.DrawImage(frame,canvas);
            if (index<5 && phase.Blink(t)) c.DrawImage(starBlinkEye,canvas);
            double pulse=8+3*Math.Sin(t*6.4);
            c.DrawEllipse(mintCoreGlow,null,tail,pulse,pulse);

            if (charge>.035)
            {
                int tick=(int)(t*14);
                c.PushOpacity(.78*charge);
                DrawBolt(c,StarPoint(553,235),StarPoint(599,262),tick+7,3);
                DrawBolt(c,StarPoint(391,191),StarPoint(228,121),tick+23,5);
                DrawBolt(c,StarPoint(508,209),StarPoint(625,204),tick+41,4);
                c.DrawEllipse(eyeFlashGlow,null,StarPoint(653,281),9*charge,4*charge);
                c.Pop();
            }
            c.Pop();
        }
    }
}
