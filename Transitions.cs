using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HakimiDesktopPet
{
    public sealed partial class PetWindow
    {
        // Coordinates relative to the flight path. Keeping the turn separate prevents
        // a change in expression from interpolating the cat through 170 degrees.
        private struct Posture
        {
            public double X, Y, Angle, Squish;
            public Posture(double x, double y, double angle, double squish)
            {
                X = x; Y = y; Angle = angle; Squish = squish;
            }
        }

        private static double Ease(double p)
        {
            if (p <= 0) return 0;
            if (p >= 1) return 1;
            return p*p*(3-2*p);
        }

        private sealed class PoseTransition
        {
            private readonly int index;
            private readonly Image front, back;
            private readonly TranslateTransform anchor = new TranslateTransform();
            private readonly TranslateTransform difference = new TranslateTransform();
            private readonly LinearGradientBrush reveal = new LinearGradientBrush(Colors.White,Colors.Transparent,90);
            private readonly LinearGradientBrush retire = new LinearGradientBrush(Colors.Transparent,Colors.White,90);
            private Point eyes;
            private Vector origin;
            private Posture last, speed, from, tangent;
            private double lastTime, start, duration, dip, fadeStart, fadeLength, travel, midEnd;
            private ImageSource midFrame, finalFrame;
            private bool ready;

            public bool IsTransitioning(double now)
            {
                return midFrame != null || back.Source != null;
            }

            public void SwapFrame(ImageSource frame)
            {
                if (frame == null || midFrame != null || back.Source != null) return;
                if (front.Source != frame) front.Source = frame;
            }

            // Eye midpoints in the original 182/184-unit artwork boxes. For instance,
            // Qwen's head moves up and to the right as she unfurls her fan.
            internal Point Eyes(string pose)
            {
                if (index==0)
                {
                    if (pose=="cheer") return new Point(92,79);
                    if (pose=="antigravity") return new Point(94,82);
                    if (pose=="aba") return new Point(92,82);
                    if (pose=="hiss") return new Point(73,94);
                    return new Point(92,85);
                }
                if (index==1)
                {
                    if (pose=="cheer") return new Point(93,73);
                    if (pose=="shy") return new Point(92,90);
                    if (pose=="working") return new Point(91,89);
                    if (pose=="empty") return new Point(90,87);
                    if (pose=="aba") return new Point(90,79);
                    return new Point(92,84);
                }
                if (pose=="cheer") return new Point(106,71);
                if (pose=="huff") return new Point(90,82);
                if (pose=="fond") return new Point(93,75);
                if (pose=="working") return new Point(91,89);
                if (pose=="empty") return new Point(92,87);
                return new Point(93,83);
            }

            public PoseTransition(int i,Image actor)
            {
                index = i;
                front = actor;
                ((TransformGroup)front.RenderTransform).Children.Insert(0,anchor);
                // Both layers follow the same rig. Only the foreground receives input.
                var follow = new TransformGroup();
                follow.Children.Add(difference);
                follow.Children.Add(actor.RenderTransform);
                back = new Image {
                    Width=actor.Width, Height=actor.Height, Stretch=actor.Stretch,
                    HorizontalAlignment=actor.HorizontalAlignment, VerticalAlignment=actor.VerticalAlignment,
                    RenderTransform=follow,
                    IsHitTestVisible=false, Visibility=Visibility.Collapsed
                };
                RenderOptions.SetBitmapScalingMode(back, BitmapScalingMode.HighQuality);
                var parent = (Grid)actor.Parent;
                // A single shadow belongs to the silhouette, not to each half of the change.
                var layers = new Grid { Effect=actor.Effect };
                actor.Effect = null;
                int position = parent.Children.IndexOf(actor);
                parent.Children.RemoveAt(position);
                layers.Children.Add(back);
                layers.Children.Add(actor);
                parent.Children.Insert(position,layers);
            }

            public void Hide()
            {
                if (!ready) return;
                ready = false;
                duration = 0;
                travel = 0;
                midFrame = null;
                finalFrame = null;
                anchor.X = anchor.Y = 0;
                FinishFade();
            }

            private void FinishFade()
            {
                if (back.Source == null) return;
                front.OpacityMask = back.OpacityMask = null;
                back.Visibility = Visibility.Collapsed;
                back.Source = null;
            }

            public void InterruptGesture(double now)
            {
                if (!ready || Config.TransitionMs==0) return;
                from = last;
                tangent = speed;
                start = now;
                duration = Math.Min(.075,Config.TransitionMs*.0005);
                dip = 0;
            }

            public void Begin(double now, ImageSource previous, string key, string action, bool visible, bool landing, ImageSource mid=null, double midDuration=0)
            {
                midFrame = null;
                finalFrame = null;
                Point next = Eyes(key);
                Vector delta = next - eyes;
                eyes = next;
                if (!ready || !visible || Config.TransitionMs == 0 || now - lastTime > .35)
                {
                    Hide();
                    return;
                }

                // Retarget from the last displayed frame, even for a second tap midway.
                from = last;
                tangent = speed;
                start = now;
                bool soft = action == "lowIdle" || action == "empty" || action == "aba";
                bool snap = action == "hiss" || action == "shy" || action == "huff";
                bool quick = action == "fond" || action == "cheer" || action == "look_left" || action == "look_right";
                duration = Config.TransitionMs * .001 * (soft ? 1.35 : snap ? .65 : quick ? .72 : 1);
                dip = landing ? 2.6 : action == "hiss" ? 3.8 : action == "shy" ? 2.4 : action == "huff" ? -1.8 : soft ? 1.9 : action == "working" ? 2.1 : quick ? .8 : -1.2;

                if (previous == front.Source || previous == null) return;
                // Move the two images as a unit. At t=0 the new eyes coincide with the
                // old ones; at t=travel the foreground is at its natural position.
                origin = new Vector(anchor.X,anchor.Y) - delta;
                anchor.X = origin.X;
                anchor.Y = origin.Y;
                bool retain = back.Source!=null && now-fadeStart < fadeLength*.48;
                difference.X = delta.X + (retain ? difference.X : 0);
                difference.Y = delta.Y + (retain ? difference.Y : 0);
                if (!retain) back.Source = previous;

                if (mid != null && midDuration > 0 && front.Source != null && mid != front.Source)
                {
                    finalFrame = front.Source;
                    midFrame = mid;
                    midEnd = now + midDuration;
                    front.Source = mid;
                    fadeLength = Math.Min(.045, midDuration * .5);
                    fadeStart = now;
                    travel = Math.Min(.25, Math.Max(duration, midDuration + .08));
                    back.Visibility = Visibility.Visible;
                    front.OpacityMask = reveal;
                    back.OpacityMask = retire;
                    Fade(now);
                    return;
                }

                fadeLength = Math.Min(.18, duration * .70);
                fadeStart = now;
                travel = Math.Min(.25,duration);
                if (back.Source == front.Source) { FinishFade(); return; }
                back.Visibility = Visibility.Visible;
                front.OpacityMask = reveal;
                back.OpacityMask = retire;
                Fade(now);
            }

            private void Fade(double now)
            {
                if (travel>0)
                {
                    double pos = 1-Ease((now-start)/travel);
                    anchor.X = origin.X*pos;
                    anchor.Y = origin.Y*pos;
                    if (pos==0) travel=0;
                }
                if (midFrame != null && now >= midEnd)
                {
                    var prevMid = midFrame;
                    var dest = finalFrame;
                    midFrame = null;
                    finalFrame = null;
                    if (dest != null)
                    {
                        back.Source = prevMid;
                        front.Source = dest;
                        difference.X = difference.Y = 0;
                        fadeStart = now;
                        fadeLength = .075;
                        back.Visibility = Visibility.Visible;
                        front.OpacityMask = reveal;
                        back.OpacityMask = retire;
                    }
                }
                if (back.Source == null) return;
                double p = (now - fadeStart) / fadeLength;
                if (p >= 1) { FinishFade(); return; }
                // A soft edge travels from expression to hands to feet. It crosses
                // the eyes rapidly and the props follow just behind the expression.
                double y = Ease(p)*1.87-.55;
                reveal.StartPoint = new Point(.5,y);
                reveal.EndPoint = new Point(.5,y+.55);
                retire.StartPoint = new Point(.5,y-.32);
                retire.EndPoint = new Point(.5,y+.23);
            }

            private static double Rate(double delta, double dt, double max)
            {
                return Math.Max(-max, Math.Min(max, delta/dt));
            }

            public Posture Sample(double t, Posture goal)
            {
                Fade(t);
                double age = Math.Max(0, t-start);
                if (age < duration)
                {
                    // Hermite hand-off. The moving destination keeps its own velocity.
                    double p = age/duration, w = 1-Ease(p), v = age*(1-p)*(1-p);
                    double settle = dip * (Bell(p/.64) - .33*Bell((p-.45)/.55));
                    goal.X += (from.X-goal.X)*w + tangent.X*v;
                    goal.Y += (from.Y-goal.Y)*w + tangent.Y*v + settle;
                    goal.Angle += (from.Angle-goal.Angle)*w + tangent.Angle*v;
                    goal.Squish += (from.Squish-goal.Squish)*w + tangent.Squish*v + settle*.005;
                }
                double dt = t-lastTime;
                speed = ready && dt > .001 && dt < .10
                    ? new Posture(Rate(goal.X-last.X,dt,40), Rate(goal.Y-last.Y,dt,65),
                                  Rate(goal.Angle-last.Angle,dt,45), Rate(goal.Squish-last.Squish,dt,.5))
                    : new Posture();
                lastTime = t;
                ready = true;
                last = goal;
                return goal;
            }

            public double AccentStrength(double now)
            {
                return duration <= 0 || dip==0 ? 1 : Ease((now-start)/(duration*.68));
            }
        }
    }
}
