using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace HakimiDesktopPet
{
    public sealed partial class PetWindow
    {
        // The long-lived mood always comes from telemetry. A short pose never edits it.
        private sealed class Performance
        {
            public string Mood="", Mode="", Pose="", Sprite="";
            public double Since, Start, End, NextRest, Touch=-100, Look, LookEnd, NoticeAt;
            public int LookTarget=-1, Direction, Facing;
            public bool Quiet;
            public readonly Dictionary<string,int> Line = new Dictionary<string,int>();
            public readonly RotateTransform Lean = new RotateTransform(0,92,109);
            public readonly Accent[] Accents = new Accent[10];
            public PoseTransition Transition;

            public void StopLooking()
            {
                LookTarget=-1;
                Facing=Direction=0;
            }

            public void Play(string pose, double now, double seconds, bool quiet)
            {
                Pose = pose;
                Quiet = quiet;
                Start = now;
                End = now+seconds;
            }
        }
        private readonly Performance[] _acts = {new Performance(), new Performance(), new Performance()};
        private static readonly string[] PetFiles = {"hakimi_", "astra_", "qwen_"};
        private bool _showcase;
        private double _showStart, _oldLeft, _oldTop;
        private int _demoFocus;
        private bool DisplayPair { get { return _showcase || _settings.Pair; } }
        private Dictionary<string,string[]> ScriptFor(int i)
        {
            return i==0 ? Quips : i==1 ? DragonLines : QwenLines;
        }

        private void NextLine(int i, string key)
        {
            var cursor=_acts[i].Line;
            int last;
            cursor[key]=cursor.TryGetValue(key,out last) ? (last+1)%ScriptFor(i)[key].Length : 0;
        }

        private void SelectMode(string mode)
        {
            bool start = mode == "show";
            bool resize = start != _showcase;
            if (start && !_showcase) { _oldLeft=Left; _oldTop=Top; }
            _showcase = start;
            if (start)
            {
                _showStart=_animClock.Elapsed.TotalSeconds;
                _demoFocus=0;
                mode="fond";
            }
            _mode=mode;
            _bubbleAutoHideAt=DateTime.UtcNow.AddSeconds(8);
            if(resize || start) ArrangePets();
            RefreshUiFromState();
            if (!resize || !IsLoaded) return;
            UpdateLayout();
            if (!start) { Left=_oldLeft; Top=_oldTop; }
            ClampToDesktop();
        }

        private void TickShow(double now)
        {
            double age=now-_showStart;
            if(age>=18) { SelectMode("live"); return; }
            string scene=age<3?"fond":age<8?"working":age<12?"cheer":age<15?"low":"empty";
            if (_mode==scene) return;
            _mode=scene;
            _demoFocus=scene=="working"?1:scene=="cheer"?2:scene=="low"?0:1;
            ArrangePets();
            RefreshUiFromState(now);
        }

        private static bool Free(string mood) { return mood=="happy" || mood=="hungry"; }
        private void Observe(int i,string mood,double now)
        {
            var a=_acts[i];
            if (a.Mood==mood && a.Mode==_mode) return;
            bool stopped=a.Mood=="working" && now-a.Since>=2 && a.Mode=="live"
                         && _mode=="live" && Free(mood) && _slots[i].Visibility==Visibility.Visible;
            if (a.Mode!=_mode) a.StopLooking();
            a.Mood=mood;
            a.Since=now;
            a.Mode=_mode;
            a.NextRest=now+23+9*i;
            a.Touch=-100;
            a.Pose="";
            if (_showcase && (_mode=="fond" || _mode=="cheer"))
                a.Play(_mode,now,double.PositiveInfinity,false);
            else if (stopped)
            {
                NextLine(i,"cheer");
                a.Play("cheer",now+(i==0 && _airborne ? .60 : 0),2.35,false);
            }
            ApplyPose(i,now);
        }

        private void ApplyPose(int i, double now, bool landing=false)
        {
            var a=_acts[i];
            string action=a.Pose=="" ? a.Mood : a.Pose;
            // A glance changes the art, never the source mood, quota or dialogue.
            if (a.Facing!=0 && Free(a.Mood) && a.Pose=="")
                action=a.Facing<0 ? "look_left" : "look_right";
            string key=i==0 && _airborne ? "antigravity" : CloudArt(action);
            Image picture=i==0?_hakimiImage:i==1?_dragon:_qwenImage;
            var previous=picture.Source;
            if (a.Sprite!=key)
            {
                string file=PetFiles[i]+key+".png";
                LoadArt(picture,file);
                if(!_art.ContainsKey(file)) LoadArt(picture,PetFiles[i]+CloudArt(a.Mood)+".png");
                a.Sprite=key;
            }
            a.Transition.Begin(now,previous,key,action,_slots[i].Visibility==Visibility.Visible,landing);
        }

        private void ReactToTouch(int i, double now)
        {
            var a=_acts[i];
            bool interrupted=now-a.Touch<.55 || a.Facing!=0;
            a.Touch=now;
            a.StopLooking();
            if (Free(a.Mood) && (!_showcase || _mode=="fond") && !(i==0 && _airborne))
            {
                NextLine(i,"fond");
                a.Play("fond",now,2.5,false);
                a.NextRest=now+29+i*7;
                ApplyPose(i,now);
                _spokenMood="";
                SyncLine();
            }
            else
            {
                if (interrupted) a.Transition.InterruptGesture(now);
                CycleQuip(true);
            }

            // One pending target per visible neighbour. Repeated taps extend the
            // same glance instead of sending the observer back to the first frame.
            for(int j=0;j<3;j++)
            {
                if(i==j || _slots[j].Visibility!=Visibility.Visible) continue;
                var other=_acts[j];
                int direction=Math.Sign(i-j);
                if (other.Direction!=direction || now>=other.LookEnd)
                {
                    other.Direction=direction;
                    other.NoticeAt=other.Look=now+(other.Facing==0 ? .09*Math.Abs(i-j) : 0);
                }
                else
                {
                    if (now>other.LookEnd-.38) other.Transition.InterruptGesture(now);
                    if (now-other.NoticeAt>.6) other.NoticeAt=now;
                }
                other.LookTarget=i;
                other.LookEnd=now+2.25;
                other.NextRest=Math.Max(other.NextRest,other.LookEnd+4);
            }
        }

        private void TickLook(int i, double t, bool visible)
        {
            var a=_acts[i];
            if(a.LookTarget<0) return;
            if(!visible || _slots[a.LookTarget].Visibility!=Visibility.Visible || t>=a.LookEnd)
            {
                bool turned=a.Facing!=0;
                a.StopLooking();
                if(turned) ApplyPose(i,t);
                return;
            }
            if(t<a.Look || a.Facing==a.Direction) return;
            a.Facing=a.Direction;
            a.Touch=-100;
            // Retire a prior cuddle but let a fresh work-complete action play out.
            if(a.Pose=="fond")
            {
                a.Pose="";
                if (i==FocusedIndex) SyncLine();
            }
            ApplyPose(i,t);
        }

        private string DialogueKey
        {
            get
            {
                int i=FocusedIndex;
                var a=_acts[i];
                if(a.Pose!="" && !a.Quiet && !(i==0 && _airborne)) return a.Pose;
                return a.Mood==""?"happy":a.Mood;
            }
        }

        private void SyncLine()
        {
            int i=FocusedIndex;
            string mood=DialogueKey;
            string who=i.ToString()+"/"+mood;
            if(_spokenMood==who) return;
            _spokenMood=who;
            int k;
            _acts[i].Line.TryGetValue(mood,out k);
            string[] list=Lines[mood];
            _speechText.Text=list[k%list.Length];
            _bubbleAutoHideAt=DateTime.UtcNow.AddSeconds(8);
            UpdateBubbleVisibility();
        }

        private static double Bell(double p)
        {
            return p<=0 || p>=1 ? 0 : .5-.5*Math.Cos(2*Math.PI*p);
        }

        // Bounded, wall-clock based timing. No dispatcher timers or new UI elements per tap.
        private void TickPerformances(double t)
        {
            if (_showcase) TickShow(t);
            for(int i=0;i<3;i++)
            {
                var a=_acts[i];
                if (a.Mood=="") continue;
                bool visible=_slots[i].Visibility==Visibility.Visible;
                TickLook(i,t,visible);
                if (a.Pose!="" && t>=a.End)
                {
                    a.Pose="";
                    ApplyPose(i,t);
                    if(i==FocusedIndex) SyncLine();
                }
                if(!visible)
                {
                    a.Transition.Hide();
                    if(i==0 && _airborne && _currentMood!="working") LandHakimi(t);
                    continue;
                }
                if (_mode=="live" && a.Mood=="happy" && a.Pose=="" && t>=a.NextRest)
                {
                    a.Play("fond",t,1.9+.16*i,true);
                    a.NextRest=t+39+7*i;
                    ApplyPose(i,t);
                }
                if(i==0 && _airborne) TickFlight(t);
                MoveActor(i,t);
                DrawAccents(i,t);
            }
        }

        private void MoveActor(int i,double t)
        {
            var a=_acts[i];
            double age=t-a.Since, pose=t-a.Start;
            double time=t+2.1*i;
            double touch=t-a.Touch;
            double ping=touch>=0 && touch<.55 ? Math.Sin(touch*17)*Math.Exp(-touch*6.3) : 0;
            double x=0, y=0, angle=0, spring=0;
            bool flying=i==0 && _airborne;
            bool asleep=(i==1 && a.Mood=="lowIdle") || (a.Mood=="empty" && i>0);
            bool writing=a.Mood=="working";
            if(i==0) _bowlRotate.Angle=0;
            if (flying)
            {
                // The body tucks in slightly as the roll passes horizontal.
                spring = .015 * Math.Sin(Math.PI * _turnPhase);
            }
            else if (a.Pose=="cheer")
            {
                double jump=Bell(pose/.57)+.40*Bell((pose-.57)/.43);
                y=3-(i==1?15:12)*jump-3*Math.Sin(pose*3.4);
                angle=(i==2?-6:5)*Math.Sin(4.8*pose)*Math.Exp(-.7*pose);
                spring=.045*Bell((pose-.40)/.28);
            }
            else if (a.Pose=="fond")
            {
                double lean=Bell(pose/2.55);
                angle=(i==0?-6:i==1?5:2.5)*lean + 1.3*Math.Sin(pose*4);
                y=2+3*Math.Sin(3.2*pose)+(i==2?2.6*Math.Sin(pose*10)*lean:0);
                spring=.022*Math.Sin(pose*(i==0?10:5))*lean;
            }
            else if (a.Mood=="aba")
            {
                // A slow nod with a little catch, out of phase for the two characters.
                double nod=Bell((time%4.9)/3.9);
                y=3+4.6*nod; angle=(i==0?-1:1)*(1+5*nod);
                spring=.024*nod;
            }
            else if (asleep)
            {
                double breath=Math.Sin(time*1.62);
                y=4+2*breath; angle=1.8*Math.Sin(time*.81);
                spring=.014*breath;
            }
            else if (i==0 && a.Mood=="empty")
            {
                double shake=2.4*Math.Sin(t*58)*Bell(((t%2.6)-1.9)/.45);
                x=shake; y=2*Math.Sin(t*1.8); angle=.8*shake;
                _bowlRotate.Angle=1.1*shake;
                _angerBadge.Opacity=.78+.22*Math.Abs(Math.Sin(t*4.2));
            }
            else if (i==0 && a.Mood=="lowIdle")
            {
                double sniff=Bell((t%3.7)/.25)+.65*Bell(((t%3.7)-.32)/.2);
                y=4-2.4*sniff+2*Math.Sin(1.8*t);
                angle=-3+1.5*Math.Sin(1.8*t); spring=-.018*sniff;
            }
            else if (writing)
            {
                // A light double keystroke for Astra, a longer brush stroke for Qwen.
                double keys=Bell((age%1.45)/.23)+.8*Bell(((age%1.45)-.29)/.2);
                double stroke=Bell((age%2.8)/2.35);
                x=i==1?2*Math.Sin(t*1.45):4*stroke-2;
                y=2+3*Math.Sin(time*2.5)+(i==1?2.4*keys:2*stroke);
                angle=i==1?1.8*Math.Sin(t*2.5):5*stroke-2;
                spring=i==1?.014*keys:.012*stroke;
            }
            else
            {
                bool hungry=a.Mood=="hungry";
                double beat=Bell((time%(hungry?6.1:12.3))/1.9);
                // Cat leans toward her bowl, Astra circles gently, Qwen bows over her fan.
                x=i==0?-3*beat:i==1?2.1*Math.Cos(time*1.34):1.6*beat;
                y=1+(hungry?2.4:4.0)*Math.Sin(time*(i==0?2.1:i==1?1.74:1.45));
                angle=(i==0?-5.2:i==1?2.4:-3.1)*beat+1.1*Math.Sin(time*1.7);
                if(i==2) spring=.022*beat;
            }
            if(a.Facing!=0)
            {
                double weight=Ease((t-a.Look)/.24)*Ease((a.LookEnd-t)/.38);
                double turn=a.Facing*weight;
                // The inverted cat's head is below the pivot. Keep her roll intact.
                x=x*(1-.65*weight)+turn*(flying?10:7);
                angle=angle*(1-.8*weight)+turn*(flying?9*Math.Cos(Math.PI*_turnPhase):9);
                y-=weight*(2+2.5*Bell((t-a.Look)/.52));
            }
            var body=a.Transition.Sample(t,new Posture(x,y+2*ping,angle,
                                                       spring+ping*(flying?.060:.102)));
            var drift=i==0?_petFloatTransform:i==1?_drift:_qwenDrift;
            var tilt=i==0?_petTiltTransform:a.Lean;
            drift.X=(flying?drift.X:0)+body.X;
            drift.Y=(flying?drift.Y:0)+body.Y;
            tilt.Angle=(flying?tilt.Angle:0)+body.Angle;
            var scale=i==0?_petSquishTransform:i==1?_bounce:_qwenBounce;
            scale.ScaleX=1+body.Squish;
            scale.ScaleY=1-body.Squish;
            double reveal=a.Transition.AccentStrength(t);
            (i==0?_fxCanvas:i==1?_dragonFx:_qwenFx).Opacity=reveal;
            if(i>0)
            {
                var mark=i==1?_dragonMark:_qwenMark;
                mark.Opacity=reveal*(asleep?.65+.35*Math.Sin(time*1.62):.75+.25*Math.Sin(time*3.5));
            }
            else if(flying) _sparkBadge.Opacity*=reveal;
            else if(a.Mood=="empty") _angerBadge.Opacity*=reveal;
        }
        // Vector details are drawn once and reused. The pool bounds rapid-click cost.
        private sealed class Accent
        {
            public readonly Image Tile = new Image { Width=20, Height=20, Stretch=Stretch.Uniform,
                IsHitTestVisible=false, Opacity=0 };
            public readonly MatrixTransform Motion = new MatrixTransform();
            public Accent(Canvas layer)
            {
                Tile.RenderTransform=Motion;
                layer.Children.Add(Tile);
            }
        }
        private static DrawingImage DrawBadge(string path,string color,string edge)
        {
            var shape = new GeometryDrawing(BrushOf(color),new Pen(BrushOf(edge),1.5) {
                LineJoin=PenLineJoin.Round, StartLineCap=PenLineCap.Round, EndLineCap=PenLineCap.Round
            }, Geometry.Parse(path));
            var pic=new DrawingImage(shape);
            pic.Freeze();
            return pic;
        }

        private const string DiamondPath="M 10,0 Q 11,8 19,10 Q 11,12 10,20 Q 8,12 1,10 Q 8,8 10,0 Z";
        private static readonly DrawingImage Star=DrawBadge(DiamondPath,"#FFF2A8","#BC793A");
        private static readonly DrawingImage Ice=DrawBadge(DiamondPath,"#C5FFF9","#249BAE");
        private static readonly DrawingImage Heart=DrawBadge("M10,18 C-10,6 5,-3 10,5 C15,-3 30,6 10,18Z","#FFA6CB","#AE4880");
        private static readonly DrawingImage Petal=DrawBadge("M1,16 Q1,4 12,1 L13,5 L18,3 Q16,17 1,16Z","#FFDBEA","#BD7494");
        private static readonly DrawingImage Plum=DrawBadge("M10,6 C4,-3 16,-3 12,6 C21,0 24,12 14,10 C24,15 13,23 11,14 C11,24 -1,17 7,12 C-3,15 -2,3 7,8 Z","#FFFAE6","#DE9664");
        private static readonly DrawingImage Tear=DrawBadge("M8,0 Q21,19 8,19 Q-5,19 8,0Z","#C9F3FF","#6496CB");
        private static readonly DrawingImage Pearl=DrawBadge("M1,7 A6,6 0 1 1 13,7 A6,6 0 1 1 1,7Z","#FFF3BB","#C88853");
        private static readonly DrawingImage Zap=DrawBadge("M12,0 L3,11 9,11 7,19 17,7 11,7Z","#91F5FF","#2682BC");
        private static readonly DrawingImage SleepZ=DrawBadge("M1,2 L15,2 4,16 17,16 17,20 0,20 0,16 10,6 1,6Z","#E9DEFF","#8564BA");
        private static readonly DrawingImage Ring=DrawBadge("M1,8 A7,7 0 1 1 15,8 A7,7 0 1 1 1,8Z","#00FFFFFF","#68C8D0");
        private static readonly DrawingImage Notice=DrawBadge(
            "M1,8 L9,0 12,4 Z M4,11 L18,8 18,13 Z M1,14 L12,18 9,22 Z","#FFE894","#AE6739");

        private void InitAccents()
        {
            for (int i=0;i<3;i++)
            {
                _acts[i].Transition=new PoseTransition(i,i==0?_hakimiImage:i==1?_dragon:_qwenImage);
                var items=_acts[i].Accents;
                Canvas layer=i==0?_fxCanvas:i==1?_dragonFx:_qwenFx;
                for(int k=0;k<items.Length;k++) items[k]=new Accent(layer);
            }
        }
        private static void Stamp(Accent item, DrawingImage art,double x,double y,double size,double opacity,double degrees)
        {
            double scale=size/20;
            var m=new Matrix(scale,0,0,scale,-size/2,-size/2);
            if(degrees!=0) m.Rotate(degrees);
            m.Translate(x,y);
            item.Motion.Matrix=m;
            if(item.Tile.Source!=art) item.Tile.Source=art;
            item.Tile.Opacity=Math.Min(1,Math.Max(0,opacity));
        }
        private void DrawAccents(int i,double t)
        {
            var a=_acts[i];
            Accent[] pool=a.Accents;
            int n=0;
            double age=t-a.Since, time=t+i*1.1;
            double elapsed=t-a.Start;
            bool flying=i==0 && _airborne;
            bool busy=a.Mood=="working";
            var sigil=i==0?Zap:i==1?Ice:Plum;
            var offset=i==0?_petFloatTransform:i==1?_drift:_qwenDrift;
            if(flying && _turnPhase<1)
            {
                // The turn sheds a short arc of sparks, not a full-screen trail.
                for(int k=0;k<5;k++) {
                    double r=Math.PI*(_turnPhase-.065*k);
                    if(r<0) continue;
                    Stamp(pool[n++],k%2==0?Ice:Star,93+80*Math.Sin(r),91-80*Math.Cos(r),
                        13-k*1.8,Math.Sin(_turnPhase*Math.PI),k*13);
                }
            }
            else if(a.Pose=="cheer" && elapsed>=0)
            {
                for(int k=0;k<6;k++)
                {
                    double p=(elapsed-k*.052)/1.52;
                    if(p<0 || p>=1) continue;
                    int side=k%2==0?-1:1;
                    Stamp(pool[n++],k%3==0?Star:sigil,93+side*(59+17*p+2.4*k),
                        83-4*p*(1-p)*(78-k*5)+12*p,15-k,1-p*p,side*160*p);
                }
            }
            else if(a.Pose=="fond" && !a.Quiet)
            {
                for(int k=0;k<3;k++)
                {
                    double p=(elapsed-.27*k)/1.65;
                    if(p<0||p>=1) continue;
                    double x=k==1?24:154;
                    Stamp(pool[n++],k==2?Star:Heart,x+8*Math.Sin(p*4+k),58-53*p,16+3*k,Math.Sin(Math.PI*p),k==1?-19:15);
                }
            }
            else if(a.Mood=="aba")
            {
                // A single drop lets go of the lower lip every few seconds.
                double p=(time%4.2)/1.12;
                if(p<1)
                {
                    var image=i==0?_hakimiImage:_dragon;
                    Point mouth=image.RenderTransform.Transform(new Point(i==0?99:97,i==0?101:99));
                    Stamp(pool[n++],Tear,mouth.X+2,mouth.Y+67*p*p,8+4*p,Math.Sin(Math.PI*p),0);
                }
            }
            else if(i>0 && (a.Mood=="empty" || a.Mood=="lowIdle"))
            {
                double p=(time%2.85)/2.85;
                Stamp(pool[n++],SleepZ,150+18*p,47-39*p,8+7*p,Bell(p),-15+24*p);
            }
            else if (i==0 && a.Mood=="lowIdle")
            {
                double p=(t%3.7)/.9;
                if(p<1) Stamp(pool[n++],Tear,67-6*p,102+offset.Y+48*p*p,10,Math.Sin(Math.PI*p),9);
            }
            else if(busy && i==1)
            {
                // Inclined near-side orbit; keep the back of the orbit behind her wings.
                for(int k=0;k<6;k++)
                {
                    double u=age*2.22-.112*k;
                    double depth=Math.Sin(u);
                    if(depth<0) continue;
                    double x=85*Math.Cos(u);
                    Stamp(pool[n++],k==0?Star:Ice,93+x+offset.X,124+offset.Y+depth*46-.23*x,
                        k==0?19:10-k,Math.Min(1,depth*4)*(1-.11*k),u*58);
                }
                double flash=Bell((age%1.45)/.7);
                Stamp(pool[n++],Ice,80+offset.X,131+offset.Y,11+11*flash,flash,age*80);
            }
            else if (busy && i==2)
            {
                // The nib follows two rows on the scroll, then scatters plum petals.
                double p=(age%2.8)/2.8;
                double sweep=Math.Min(1,(p%0.5)*2.4);
                Point nib=_qwenImage.RenderTransform.Transform(new Point(64+46*sweep,(p<.5?123:128)+1.2*Math.Sin(sweep*11)));
                Stamp(pool[n++],Star,nib.X+1,nib.Y,12,1-sweep*.5,-19);
                for(int k=0;k<3;k++)
                {
                    double f=(p+k/3.0)%1;
                    Stamp(pool[n++],k==0?Plum:Petal,153+18*Math.Sin(f*3+k),137-110*f,
                        k==0?16:12,Bell(f),k*55+245*f);
                }
            }
            else if(busy && i==0)
            {
                double p=(age%1.7)/1.7;
                Point tip=_hakimiImage.RenderTransform.Transform(new Point(85+9*p,115));
                Stamp(pool[n++],Ice,tip.X+2,tip.Y,10+6*Bell(p),Bell(p),160*p);
            }
            else if(a.Mood=="hungry" && a.Pose=="" && a.Facing==0)
            {
                double p=(time%6.1)/1.9;
                if(p<1)
                {
                    // A little amber double-take, separate from the 5h low-idle illustration.
                    double x=i==0?16:166;
                    Stamp(pool[n++],Pearl,x,54-21*p,9,Bell(p),0);
                    Stamp(pool[n++],Star,x+(i==0?13:-13),41-21*p,15,Bell(p),35*p);
                }
            }
            else if(a.Mood=="happy" && a.Pose=="" && a.Facing==0)
            {
                double p=(time%7.8)/1.5;
                if(p<1)
                {
                    double x=i==0?144:i==1?93:135;
                    double y=i==0?51:i==1?111:124;
                    Stamp(pool[n++],i==2?Ring:i==0?Star:Ice,x+offset.X,y+offset.Y-(i==2?28*p:0),9+8*Bell(p),Bell(p),110*p);
                }
            }
            double touch=t-a.Touch;
            if(touch<1.2 && a.Pose!="fond")
            {
                for(int k=0;k<3;k++)
                {
                    double p=(touch-k*.07)/.86;
                    if(p<0 || p>=1) continue;
                    double side=k==1?1:-1;
                    Stamp(pool[n++],k==1?Heart:sigil,93+side*(48+24*p+5*k),
                        53+(flying?61:0)-p*42+6*k,14+4*k,1-p,side*55*p);
                }
            }
            if(a.Facing!=0 && n<pool.Length)
            {
                double ageLook=t-a.NoticeAt;
                double pop=Bell(ageLook/.48);
                double strength=Ease(ageLook/.18)*Ease((1.32-ageLook)/.5);
                double height=flying?48+89*_turnPhase:48;
                if(strength>0) Stamp(pool[n++],Notice,93+a.Facing*(87+3*pop),height+offset.Y,
                    20+6*pop,strength,a.Facing>0?-12:192);
            }
            for(;n<pool.Length;n++) if(pool[n].Tile.Opacity!=0) pool[n].Tile.Opacity=0;
        }
    }
}
